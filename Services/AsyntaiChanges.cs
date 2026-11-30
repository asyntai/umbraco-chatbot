using System.Security.Cryptography;
using System.Text;
using Asyntai.Umbraco.Chatbot.Models;
using Microsoft.Extensions.Logging;

namespace Asyntai.Umbraco.Chatbot.Services;

/// <summary>
/// Asks Asyntai to read the shared pages again soon after an editor
/// publishes, unpublishes, moves or protects content, instead of waiting for
/// the daily read. Changes that arrive close together share one request,
/// sent in the background, so a save in the backoffice never waits for it.
/// </summary>
public class AsyntaiChanges
{
    /// <summary>
    /// Wait before asking, so a "publish with descendants" sends one request
    /// and the published cache already holds the change when Asyntai reads.
    /// </summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(10);

    private readonly AsyntaiSettingsService _settings;
    private readonly AsyntaiRemote _remote;
    private readonly ILogger<AsyntaiChanges> _logger;

    private int _pending;

    public AsyntaiChanges(AsyntaiSettingsService settings, AsyntaiRemote remote, ILogger<AsyntaiChanges> logger)
    {
        _settings = settings;
        _remote = remote;
        _logger = logger;
    }

    /// <summary>Is a request already waiting to go out?</summary>
    public bool Pending => Volatile.Read(ref _pending) == 1;

    /// <summary>
    /// Note a change. Does nothing while sharing is off or the site is not
    /// connected. Never throws, never blocks.
    /// </summary>
    public void Mark()
    {
        if (!Sharing(_settings.GetSettings()))
        {
            return;
        }
        if (Interlocked.Exchange(ref _pending, 1) == 1)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Delay);
            }
            finally
            {
                // Cleared before sending: a change made while the request is
                // on its way gets a request of its own.
                Interlocked.Exchange(ref _pending, 0);
            }
            await SendAsync();
        });
    }

    /// <summary>Ask Asyntai for an early read now. True when it accepted.</summary>
    public async Task<bool> SendAsync()
    {
        try
        {
            var s = _settings.GetSettings();
            if (!Sharing(s))
            {
                return false;
            }

            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var sig = Sign(s.FeedToken, s.SiteId, ts);

            using var cancel = new CancellationTokenSource(SendTimeout);
            var answer = await _remote.PostJsonAsync("/api/v1/store-feed/changed/", new Dictionary<string, string>
            {
                ["site_id"] = s.SiteId,
                ["ts"] = ts,
                ["sig"] = sig,
            }, cancel.Token);

            _logger.LogDebug("Asyntai: asked for an early read of the shared pages, {Result}.",
                answer == null ? "not accepted" : "accepted");
            return answer != null;
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Asyntai: could not ask for an early read of the shared pages.");
            return false;
        }
    }

    /// <summary>HMAC-SHA256(token, "changed:&lt;site id&gt;:&lt;ts&gt;") in lower-case hex.</summary>
    public static string Sign(string token, string siteId, string ts)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes("changed:" + siteId + ":" + ts))).ToLowerInvariant();
    }

    private static bool Sharing(AsyntaiSettings s) =>
        s.FeedEnabled && !string.IsNullOrEmpty(s.FeedToken) && !string.IsNullOrWhiteSpace(s.SiteId);
}
