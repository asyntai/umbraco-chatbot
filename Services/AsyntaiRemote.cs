using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace Asyntai.Umbraco.Chatbot.Services;

/// <summary>
/// Server-side calls to Asyntai: stage a feed token, poll a sign-in, read
/// the sync status. The browser never talks to Asyntai for these.
/// </summary>
public class AsyntaiRemote
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly IConfiguration _configuration;

    public AsyntaiRemote(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>
    /// The Asyntai address. "Asyntai:Origin" in appsettings or the
    /// ASYNTAI_CHATBOT_ORIGIN variable can point it at a test server.
    /// </summary>
    public string Origin
    {
        get
        {
            var value = _configuration["Asyntai:Origin"];
            if (string.IsNullOrWhiteSpace(value))
            {
                value = Environment.GetEnvironmentVariable("ASYNTAI_CHATBOT_ORIGIN");
            }
            if (string.IsNullOrWhiteSpace(value)
                || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var parsed)
                || (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp))
            {
                return "https://asyntai.com";
            }
            return value.Trim().TrimEnd('/');
        }
    }

    public async Task<JsonElement?> PostJsonAsync(string path, object body, CancellationToken cancel)
    {
        try
        {
            // A plain body with a length: some servers refuse a chunked one.
            using var content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
            using var response = await Client.PostAsync(Origin + path, content, cancel);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }
            return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    public async Task<JsonElement?> GetJsonAsync(string pathAndQuery, CancellationToken cancel)
    {
        try
        {
            using var response = await Client.GetAsync(Origin + pathAndQuery, cancel);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }
            return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }
}
