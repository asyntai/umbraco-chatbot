using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Asyntai.Umbraco.Chatbot.Services;

/// <summary>
/// The signed, read-only feed Asyntai reads this site's pages from
/// (Asyntai store feed v1). The product feed is always empty and names the
/// pages feed in store.pages_url.
///
/// Every page is rendered exactly as a logged-out visitor gets it, through a
/// normal request to this site, and only a 200 answer is used. Unpublished
/// and members-only content is therefore never sent.
/// </summary>
public class AsyntaiFeedService
{
    /// <summary>How far a signed request's clock may drift, in seconds.</summary>
    public const int ClockSkew = 300;

    /// <summary>Pages rendered per feed page. Each one is a request to this site.</summary>
    public const int PageSize = 8;

    /// <summary>Header on our own render requests, so the widget is left out.</summary>
    public const string RenderHeader = "X-Asyntai-Feed";

    public const string FeedPath = "/asyntai-feed";
    public const string PagesPath = "/asyntai-feed/pages";

    private static readonly HttpClient RenderClient = CreateRenderClient();

    private readonly AsyntaiSettingsService _settings;
    private readonly ILogger<AsyntaiFeedService> _logger;

    public AsyntaiFeedService(AsyntaiSettingsService settings, ILogger<AsyntaiFeedService> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// An error text when the request is not a valid signed call, else null.
    /// Signed over the raw query values, in a fixed order, before clamping.
    /// </summary>
    public string? Refuse(string? page, string? limit, string? ids, string? ts, string? sig)
    {
        var tokens = _settings.AcceptedTokens();
        if (tokens.Count == 0)
        {
            return "Sharing is switched off on this site.";
        }

        ts ??= string.Empty;
        if (ts.Length == 0 || ts.Length > 12 || !ts.All(char.IsAsciiDigit))
        {
            return "Missing timestamp.";
        }
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (Math.Abs(now - long.Parse(ts)) > ClockSkew)
        {
            return "The request has expired.";
        }

        var signed = "page=" + (page ?? string.Empty)
            + "&limit=" + (limit ?? string.Empty)
            + "&ids=" + (ids ?? string.Empty)
            + "&ts=" + ts;
        var given = (sig ?? string.Empty).Trim().ToLowerInvariant();
        if (given.Length != 64)
        {
            return "Bad signature.";
        }
        var givenBytes = Encoding.ASCII.GetBytes(given);

        foreach (var token in tokens)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(token));
            var expected = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(signed))).ToLowerInvariant();
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), givenBytes))
            {
                return null;
            }
        }
        return "Bad signature.";
    }

    /// <summary>
    /// Render each address as an anonymous visitor, side by side, and keep
    /// the ones that answer 200 with words on them.
    /// </summary>
    public async Task<List<Dictionary<string, string>>> RenderAsync(IReadOnlyList<AsyntaiPageAddress> addresses, CancellationToken cancel)
    {
        var tasks = addresses.Select(address => RenderOneAsync(address, cancel)).ToArray();
        var results = await Task.WhenAll(tasks);
        return results.Where(item => item != null).Select(item => item!).ToList();
    }

    private async Task<Dictionary<string, string>?> RenderOneAsync(AsyntaiPageAddress address, CancellationToken cancel)
    {
        var answer = await FetchAsync(address.Url, cancel);
        // A page that failed for a moment would otherwise drop out until the
        // next read. One more try, for a network error or a server error.
        if (answer == null || (int)answer.Value.Status >= 500)
        {
            answer = await FetchAsync(address.Url, cancel);
        }
        if (answer == null)
        {
            _logger.LogDebug("Asyntai page share skipped {Url}: no answer", address.Url);
            return null;
        }

        var (status, contentType, landed, html) = answer.Value;
        if (status != HttpStatusCode.OK || html.Length == 0 || !contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogDebug("Asyntai page share skipped {Url}: status {Status}, type {Type}", address.Url, (int)status, contentType);
            return null;
        }
        // Only a redirect that lands on the same address (a trailing slash)
        // is accepted. Anything else is a login wall or a moved page.
        if (!string.Equals(landed.TrimEnd('/'), address.Url.TrimEnd('/'), StringComparison.Ordinal))
        {
            _logger.LogDebug("Asyntai page share skipped {Url}: redirected to {Landed}", address.Url, landed);
            return null;
        }

        var item = Extract(html, address.Url, address.Type);
        if (item == null)
        {
            _logger.LogDebug("Asyntai page share skipped {Url}: noindex or no text", address.Url);
        }
        // The page's own name in Umbraco is the best title: a template's
        // first heading is often a section name shared by many pages.
        if (item != null && !string.IsNullOrWhiteSpace(address.Title))
        {
            var title = address.Title.Trim();
            item["title"] = title.Length > 300 ? title[..300] : title;
        }
        return item;
    }

    private static async Task<(HttpStatusCode Status, string ContentType, string Landed, string Html)?> FetchAsync(string url, CancellationToken cancel)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.ParseAdd("text/html");
            request.Headers.Add(RenderHeader, "1");
            using var response = await RenderClient.SendAsync(request, cancel);
            var html = await response.Content.ReadAsStringAsync(cancel);
            var landed = response.RequestMessage?.RequestUri?.GetLeftPart(UriPartial.Query) ?? url;
            var type = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            return (response.StatusCode, type, landed, html);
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

    private static HttpClient CreateRenderClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 2,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("AsyntaiChatbotUmbraco/1.1 (page share)");
        return client;
    }

    // -----------------------------------------------------------------
    // Text

    private static readonly Regex NoIndex = new(@"<meta[^>]+name=[""']robots[""'][^>]+content=[""'][^""']*noindex", RegexOptions.IgnoreCase);
    private static readonly Regex H1 = new(@"<h1[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex Title = new(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex Chrome = new(@"<(script|style|noscript|svg|template|nav|header|footer|aside|form|iframe)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex Breaks = new(@"<br\s*/?>|</(p|div|li|h[1-6]|tr|section)>", RegexOptions.IgnoreCase);
    private static readonly Regex Tags = new(@"<[^>]+>", RegexOptions.Singleline);
    private static readonly Regex Comments = new(@"<!--.*?-->", RegexOptions.Singleline);
    private static readonly Regex Spaces = new(@"[ \t ]+");
    private static readonly Regex Lines = new(@"\s*\n\s*");

    /// <summary>Title and main text of one rendered page, or null when it has none.</summary>
    public static Dictionary<string, string>? Extract(string html, string url, string type)
    {
        if (NoIndex.IsMatch(html))
        {
            return null;
        }

        var title = string.Empty;
        var h1 = H1.Match(html);
        if (h1.Success)
        {
            title = Text(h1.Groups[1].Value);
        }
        if (title.Length == 0)
        {
            var t = Title.Match(html);
            if (t.Success)
            {
                title = Text(t.Groups[1].Value);
            }
        }

        // The main or article element when it really holds the page's words.
        // Some templates print an empty <main> and keep the text beside it,
        // so the whole body is used whenever those are thin.
        var text = string.Empty;
        foreach (var tag in new[] { "main", "article", "body" })
        {
            var m = Regex.Match(html, "<" + tag + @"\b[^>]*>(.*)</" + tag + ">", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!m.Success)
            {
                continue;
            }
            var candidate = Text(Chrome.Replace(m.Groups[1].Value, " "));
            if (candidate.Length > text.Length)
            {
                text = candidate;
            }
            if (candidate.Length >= 200)
            {
                break;
            }
        }
        if (text.Length == 0)
        {
            text = Text(Chrome.Replace(html, " "));
        }

        if (title.Length == 0 || text.Length < 40)
        {
            return null;
        }

        return new Dictionary<string, string>
        {
            ["type"] = type,
            ["title"] = title.Length > 300 ? title[..300] : title,
            ["url"] = url,
            ["content"] = text,
        };
    }

    private static string Text(string html)
    {
        html = Comments.Replace(html, " ");
        html = Breaks.Replace(html, "\n");
        var text = WebUtility.HtmlDecode(Tags.Replace(html, string.Empty));
        text = Spaces.Replace(text, " ");
        text = Lines.Replace(text, "\n");
        return text.Trim();
    }
}
