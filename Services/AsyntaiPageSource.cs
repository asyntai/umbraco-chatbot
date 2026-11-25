using System.Text.RegularExpressions;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Web;
#if NET9_0_OR_GREATER
using Umbraco.Cms.Core.Services.Navigation;
#endif

namespace Asyntai.Umbraco.Chatbot.Services;

/// <summary>
/// One public address of the site and the kind of content behind it.
/// </summary>
public sealed record AsyntaiPageAddress(string Url, string Type, string Title);

/// <summary>
/// Lists the addresses of all published, public content items, in every
/// published language.
/// </summary>
public class AsyntaiPageSource
{
    /// <summary>A site with more addresses than this is answering wrongly.</summary>
    public const int MaxUrls = 3000;

    private static readonly Regex PostAlias = new("(post|article|news)", RegexOptions.IgnoreCase);

    private readonly IUmbracoContextFactory _contextFactory;
    private readonly IPublishedUrlProvider _urlProvider;
    private readonly IPublicAccessService _publicAccess;
#if NET9_0_OR_GREATER
    private readonly IDocumentNavigationQueryService _navigation;

    public AsyntaiPageSource(
        IUmbracoContextFactory contextFactory,
        IPublishedUrlProvider urlProvider,
        IPublicAccessService publicAccess,
        IDocumentNavigationQueryService navigation)
    {
        _contextFactory = contextFactory;
        _urlProvider = urlProvider;
        _publicAccess = publicAccess;
        _navigation = navigation;
    }
#else
    public AsyntaiPageSource(
        IUmbracoContextFactory contextFactory,
        IPublishedUrlProvider urlProvider,
        IPublicAccessService publicAccess)
    {
        _contextFactory = contextFactory;
        _urlProvider = urlProvider;
        _publicAccess = publicAccess;
    }
#endif

    /// <summary>
    /// Every public address, sorted so paging is stable between calls.
    /// </summary>
    public IReadOnlyList<AsyntaiPageAddress> Addresses()
    {
        var found = new Dictionary<string, (string Type, string Title)>(StringComparer.Ordinal);

        using (var reference = _contextFactory.EnsureUmbracoContext())
        {
            var cache = reference.UmbracoContext.Content;
            if (cache == null)
            {
                return Array.Empty<AsyntaiPageAddress>();
            }

            foreach (var content in AllContent(cache))
            {
                if (found.Count >= MaxUrls)
                {
                    break;
                }
                AddAddresses(content, found);
            }
        }

        return found
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new AsyntaiPageAddress(pair.Key, pair.Value.Type, pair.Value.Title))
            .ToList();
    }

    /// <summary>
    /// The absolute address of the first root item, used as the site address.
    /// </summary>
    public string? SiteRootUrl()
    {
        using var reference = _contextFactory.EnsureUmbracoContext();
        var cache = reference.UmbracoContext.Content;
        if (cache == null)
        {
            return null;
        }

        foreach (var content in RootContent(cache))
        {
            var url = SafeUrl(content, null);
            if (url != null)
            {
                return url;
            }
        }
        return null;
    }

    private void AddAddresses(IPublishedContent content, Dictionary<string, (string Type, string Title)> found)
    {
        // Members-only content stays out, whatever the template shows.
        try
        {
            if (_publicAccess.IsProtected(content.Path).Success)
            {
                return;
            }
        }
        catch
        {
            return;
        }

        var type = PostAlias.IsMatch(content.ContentType.Alias) ? "post" : "page";
        var cultureInfos = PublishedMembers.Cultures(content);
        var cultures = cultureInfos.Keys.Where(c => !string.IsNullOrEmpty(c)).ToList();

        if (cultures.Count == 0)
        {
            var url = SafeUrl(content, null);
            if (url != null)
            {
                found.TryAdd(url, (type, PublishedMembers.Name(content)));
            }
            return;
        }

        foreach (var culture in cultures)
        {
            if (!PublishedMembers.IsPublished(content, culture))
            {
                continue;
            }
            var url = SafeUrl(content, culture);
            if (url != null)
            {
                var name = cultureInfos.TryGetValue(culture, out var info) ? info.Name : PublishedMembers.Name(content);
                found.TryAdd(url, (type, name ?? string.Empty));
            }
        }
    }

    private string? SafeUrl(IPublishedContent content, string? culture)
    {
        string url;
        try
        {
            url = _urlProvider.GetUrl(content, UrlMode.Absolute, culture);
        }
        catch
        {
            return null;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }
        return parsed.GetLeftPart(UriPartial.Query);
    }

#if NET9_0_OR_GREATER
    private IEnumerable<IPublishedContent> RootContent(IPublishedContentCache cache)
    {
        if (!_navigation.TryGetRootKeys(out var roots))
        {
            yield break;
        }
        foreach (var key in roots)
        {
            var content = cache.GetById(key);
            if (content != null)
            {
                yield return content;
            }
        }
    }

    private IEnumerable<IPublishedContent> AllContent(IPublishedContentCache cache)
    {
        if (!_navigation.TryGetRootKeys(out var roots))
        {
            yield break;
        }
        foreach (var root in roots)
        {
            if (!_navigation.TryGetDescendantsKeysOrSelfKeys(root, out var keys))
            {
                continue;
            }
            foreach (var key in keys)
            {
                var content = cache.GetById(key);
                if (content != null)
                {
                    yield return content;
                }
            }
        }
    }
#else
    private static IEnumerable<IPublishedContent> RootContent(IPublishedContentCache cache)
    {
        return cache.GetAtRoot();
    }

    private static IEnumerable<IPublishedContent> AllContent(IPublishedContentCache cache)
    {
        var stack = new Stack<IPublishedContent>(cache.GetAtRoot().Reverse());
        while (stack.Count > 0)
        {
            var content = stack.Pop();
            yield return content;
            var children = content.Children;
            if (children == null)
            {
                continue;
            }
            foreach (var child in children.Reverse())
            {
                stack.Push(child);
            }
        }
    }
#endif
}
