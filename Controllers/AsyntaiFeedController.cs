using System.Reflection;
using Asyntai.Umbraco.Chatbot.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Asyntai.Umbraco.Chatbot.Controllers;

/// <summary>
/// The public, signed page feed. It answers only requests signed with the
/// site's feed token, and only while sharing is switched on.
/// </summary>
[ApiController]
[AllowAnonymous]
public class AsyntaiFeedController : ControllerBase
{
    private readonly AsyntaiFeedService _feed;
    private readonly AsyntaiPageSource _pages;
    private readonly AsyntaiSettingsService _settings;

    public AsyntaiFeedController(AsyntaiFeedService feed, AsyntaiPageSource pages, AsyntaiSettingsService settings)
    {
        _feed = feed;
        _pages = pages;
        _settings = settings;
    }

    [HttpGet(AsyntaiFeedService.FeedPath)]
    public IActionResult Products()
    {
        var refused = Check();
        if (refused != null)
        {
            return refused;
        }

        var site = SiteUrl();
        NoStore();
        return new JsonResult(new
        {
            ok = true,
            store = new
            {
                name = new Uri(site).Host,
                url = site,
                currency = string.Empty,
                version = UmbracoVersion(),
                pages_url = site + AsyntaiFeedService.PagesPath,
            },
            page = 1,
            pages = 0,
            total = 0,
            categories = Array.Empty<object>(),
            products = Array.Empty<object>(),
        });
    }

    [HttpGet(AsyntaiFeedService.PagesPath)]
    public async Task<IActionResult> Pages(CancellationToken cancel)
    {
        var refused = Check();
        if (refused != null)
        {
            return refused;
        }

        var page = 1;
        if (int.TryParse(Request.Query["page"].ToString(), out var asked) && asked > 1)
        {
            page = asked;
        }

        // The page size is ours, whatever was asked for: every item is a
        // render, and a large page would run into the reader's timeout.
        var addresses = _pages.Addresses();
        var slice = addresses.Skip((page - 1) * AsyntaiFeedService.PageSize).Take(AsyntaiFeedService.PageSize).ToList();
        var items = await _feed.RenderAsync(slice, cancel);

        NoStore();
        return new JsonResult(new
        {
            ok = true,
            page,
            pages = (addresses.Count + AsyntaiFeedService.PageSize - 1) / AsyntaiFeedService.PageSize,
            total = addresses.Count,
            items,
        });
    }

    private IActionResult? Check()
    {
        var q = Request.Query;
        var error = _feed.Refuse(
            q.ContainsKey("page") ? q["page"].ToString() : null,
            q.ContainsKey("limit") ? q["limit"].ToString() : null,
            q.ContainsKey("ids") ? q["ids"].ToString() : null,
            q.ContainsKey("ts") ? q["ts"].ToString() : null,
            q.ContainsKey("sig") ? q["sig"].ToString() : null);
        if (error == null)
        {
            return null;
        }
        NoStore();
        return new JsonResult(new { ok = false, error }) { StatusCode = 403 };
    }

    private void NoStore()
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex";
    }

    /// <summary>
    /// The site address that was registered at connect, else the address
    /// this request came in on.
    /// </summary>
    private string SiteUrl()
    {
        var stored = _settings.GetSettings().SiteUrl;
        if (!string.IsNullOrEmpty(stored))
        {
            return stored;
        }
        return Request.Scheme + "://" + Request.Host.Value;
    }

    private static string UmbracoVersion()
    {
        var version = typeof(global::Umbraco.Cms.Core.Constants).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
        var plus = version.IndexOf('+');
        return plus > 0 ? version[..plus] : version;
    }
}
