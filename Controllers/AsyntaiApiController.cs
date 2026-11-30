using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Asp.Versioning;
using Asyntai.Umbraco.Chatbot.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Cms.Api.Management.Routing;
using Umbraco.Cms.Web.Common.Authorization;

namespace Asyntai.Umbraco.Chatbot.Controllers;

/// <summary>
/// The settings screen and the connect handshake behind it. Backoffice
/// users with access to the Settings section only.
/// Route: /umbraco/management/api/v1/asyntai/...
/// </summary>
[ApiVersion("1.0")]
[VersionedApiBackOfficeRoute("asyntai")]
[ApiExplorerSettings(GroupName = "Asyntai")]
[Authorize(Policy = AuthorizationPolicies.SectionAccessSettings)]
public class AsyntaiApiController : ManagementApiControllerBase
{
    /// <summary>How long a handshake stays valid, in seconds.</summary>
    private const int StateTtl = 900;

    private static readonly Regex SiteIdPattern = new("^[A-Za-z0-9_-]{6,64}$");

    private readonly AsyntaiSettingsService _settings;
    private readonly AsyntaiRemote _remote;
    private readonly AsyntaiPageSource _pages;
    private readonly AsyntaiChanges _changes;

    public AsyntaiApiController(AsyntaiSettingsService settings, AsyntaiRemote remote, AsyntaiPageSource pages, AsyntaiChanges changes)
    {
        _settings = settings;
        _remote = remote;
        _pages = pages;
        _changes = changes;
    }

    [HttpGet("settings")]
    public IActionResult GetSettings()
    {
        var s = _settings.GetSettings();
        return Ok(new AsyntaiSettingsAnswer
        {
            Connected = !string.IsNullOrWhiteSpace(s.SiteId),
            AccountEmail = s.AccountEmail,
            Sharing = s.FeedEnabled && !string.IsNullOrEmpty(s.FeedToken),
            HasToken = !string.IsNullOrEmpty(s.FeedToken),
            DashboardUrl = _remote.Origin + "/dashboard",
        });
    }

    /// <summary>
    /// Start a connect. With sharing ticked, a fresh feed token is parked at
    /// Asyntai first. Without it, connecting works exactly as in 1.0.
    /// </summary>
    [HttpPost("prepare")]
    public async Task<IActionResult> Prepare([FromBody] AsyntaiPrepareRequest? request, CancellationToken cancel)
    {
        var share = request?.Share == true;
        var state = "umbraco_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        var siteUrl = SiteUrl(request?.Origin);

        string pending = string.Empty;
        if (share)
        {
            pending = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var staged = await _remote.PostJsonAsync("/api/v1/wp-search/stage/", new Dictionary<string, string>
            {
                ["state"] = state,
                ["platform"] = "umbraco",
                ["feed_protocol"] = "store_feed_v1",
                // A chatbot install never unlocks the paid AI Search bar.
                ["product"] = "chat",
                ["site_url"] = siteUrl,
                ["feed_url"] = siteUrl + AsyntaiFeedService.FeedPath,
                ["feed_token"] = pending,
            }, cancel);
            if (staged == null)
            {
                return BadRequest(new AsyntaiError { Error = "Could not reach Asyntai. Check that this site can make outgoing HTTPS requests." });
            }
        }

        // The pending token is accepted by the feed until the sign-in ends,
        // because Asyntai starts reading at sign-in.
        _settings.Change(s =>
        {
            s.PendingToken = pending;
            s.State = state;
            s.StateAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (share)
            {
                s.SiteUrl = siteUrl;
            }
        });

        var query = new Dictionary<string, string>
        {
            ["state"] = state,
            ["platform"] = "umbraco",
            ["product"] = "chat",
            ["site_url"] = siteUrl,
            ["wp_email"] = request?.Email ?? string.Empty,
        };
        var url = _remote.Origin + "/wp-auth?" + string.Join("&", query.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));

        return Ok(new AsyntaiPrepareAnswer { State = state, Url = url });
    }

    /// <summary>Has the owner finished signing in?</summary>
    [HttpPost("poll")]
    public async Task<IActionResult> Poll([FromBody] AsyntaiStateRequest? request, CancellationToken cancel)
    {
        var state = request?.State?.Trim() ?? string.Empty;
        var s = _settings.GetSettings();

        // Only the handshake this site just started is ever polled.
        if (state.Length == 0 || state != s.State)
        {
            return BadRequest(new AsyntaiError { Error = "Unknown handshake." });
        }
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - s.StateAt > StateTtl)
        {
            return BadRequest(new AsyntaiError { Error = "This connection attempt has expired. Please press Get started again." });
        }

        var body = await _remote.GetJsonAsync("/api/v1/wp-search/connect-status/?state=" + Uri.EscapeDataString(state), cancel);
        if (body is not { ValueKind: JsonValueKind.Object } root
            || !root.TryGetProperty("ready", out var ready) || ready.ValueKind != JsonValueKind.True
            || !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            return Ok(new AsyntaiPollAnswer { Ready = false });
        }

        var siteId = Str(data, "site_id");
        if (!SiteIdPattern.IsMatch(siteId))
        {
            return Ok(new AsyntaiPollAnswer { Ready = false });
        }

        // The sign-in result is stored here on the server, so nothing the
        // browser sends can set the site id.
        var scriptUrl = Str(data, "script_url");
        var email = Str(data, "account_email");
        _settings.Change(x =>
        {
            x.SiteId = siteId;
            if (scriptUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                x.ScriptUrl = scriptUrl;
            }
            if (email.Length > 0)
            {
                x.AccountEmail = email.Length > 255 ? email[..255] : email;
            }
            if (!string.IsNullOrEmpty(x.PendingToken))
            {
                x.FeedToken = x.PendingToken;
                x.FeedEnabled = true;
                x.PendingToken = string.Empty;
            }
            else
            {
                // Connected without sharing: no earlier token stays valid.
                x.FeedToken = string.Empty;
                x.FeedEnabled = false;
            }
            x.State = string.Empty;
            x.StateAt = 0;
        });

        return Ok(new AsyntaiPollAnswer { Ready = true, AccountEmail = email });
    }

    /// <summary>Switch page sharing on or off.</summary>
    [HttpPost("share")]
    public IActionResult Share([FromBody] AsyntaiShareRequest? request)
    {
        var on = request?.Enabled == true;
        if (on && string.IsNullOrEmpty(_settings.GetSettings().FeedToken))
        {
            // Connected before sharing existed, or after a reset: Asyntai has
            // no token for this site yet, so the owner signs in once more.
            return Ok(new AsyntaiShareAnswer { Ok = false, NeedsConnect = true });
        }
        var wasOn = _settings.GetSettings().FeedEnabled;
        _settings.Change(s => s.FeedEnabled = on);
        if (on && !wasOn)
        {
            // Read the pages now, not at the next daily read.
            _changes.Mark();
        }
        return Ok(new AsyntaiShareAnswer { Ok = true, Enabled = on });
    }

    /// <summary>What Asyntai says about the last read of the shared pages.</summary>
    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken cancel)
    {
        var siteId = _settings.GetSettings().SiteId;
        if (string.IsNullOrWhiteSpace(siteId))
        {
            return Ok(new AsyntaiStatusAnswer());
        }

        var body = await _remote.GetJsonAsync("/api/v1/search-widget/status/?widget_id=" + Uri.EscapeDataString(siteId), cancel);
        if (body is not { ValueKind: JsonValueKind.Object } root
            || !root.TryGetProperty("sync", out var sync) || sync.ValueKind != JsonValueKind.Object)
        {
            return Ok(new AsyntaiStatusAnswer());
        }

        var count = sync.TryGetProperty("count", out var c) && c.TryGetInt32(out var n) ? n : 0;
        return Ok(new AsyntaiStatusAnswer
        {
            HasSync = true,
            SyncStatus = Str(sync, "status"),
            SyncCount = count,
            SyncError = Str(sync, "error"),
        });
    }

    /// <summary>Forget the connection. The feed token goes with it.</summary>
    [HttpPost("disconnect")]
    public IActionResult Disconnect()
    {
        _settings.ResetSettings();
        return Ok(new AsyntaiShareAnswer { Ok = true });
    }

    /// <summary>
    /// The public site address: the first root item's address when it has
    /// one, else the address the backoffice runs on.
    /// </summary>
    private string SiteUrl(string? browserOrigin)
    {
        var root = _pages.SiteRootUrl();
        if (root != null && Uri.TryCreate(root, UriKind.Absolute, out var parsed))
        {
            return parsed.GetLeftPart(UriPartial.Authority);
        }
        if (!string.IsNullOrWhiteSpace(browserOrigin)
            && Uri.TryCreate(browserOrigin, UriKind.Absolute, out var origin)
            && (origin.Scheme == Uri.UriSchemeHttps || origin.Scheme == Uri.UriSchemeHttp))
        {
            return origin.GetLeftPart(UriPartial.Authority);
        }
        return Request.Scheme + "://" + Request.Host.Value;
    }

    private static string Str(JsonElement obj, string name)
    {
        return obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? (value.GetString() ?? string.Empty).Trim()
            : string.Empty;
    }
}

public class AsyntaiPrepareRequest
{
    public bool Share { get; set; }
    public string? Origin { get; set; }
    public string? Email { get; set; }
}

public class AsyntaiStateRequest
{
    public string? State { get; set; }
}

public class AsyntaiShareRequest
{
    public bool Enabled { get; set; }
}

public class AsyntaiError
{
    public string Error { get; set; } = string.Empty;
}

public class AsyntaiSettingsAnswer
{
    public bool Connected { get; set; }
    public string AccountEmail { get; set; } = string.Empty;
    public bool Sharing { get; set; }
    public bool HasToken { get; set; }
    public string DashboardUrl { get; set; } = string.Empty;
}

public class AsyntaiPrepareAnswer
{
    public string State { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}

public class AsyntaiPollAnswer
{
    public bool Ready { get; set; }
    public string AccountEmail { get; set; } = string.Empty;
}

public class AsyntaiShareAnswer
{
    public bool Ok { get; set; }
    public bool Enabled { get; set; }
    public bool NeedsConnect { get; set; }
}

public class AsyntaiStatusAnswer
{
    public bool HasSync { get; set; }
    public string SyncStatus { get; set; } = string.Empty;
    public int SyncCount { get; set; }
    public string SyncError { get; set; } = string.Empty;
}
