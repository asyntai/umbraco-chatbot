using System.Text.Json;
using Asyntai.Umbraco.Chatbot.Services;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Asyntai.Umbraco.Chatbot.TagHelpers;

/// <summary>
/// Tag helper for manually adding the Asyntai widget.
/// Usage: <asyntai-widget />
/// </summary>
[HtmlTargetElement("asyntai-widget")]
public class AsyntaiWidgetTagHelper : TagHelper
{
    private readonly AsyntaiSettingsService _settingsService;

    public AsyntaiWidgetTagHelper(AsyntaiSettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var settings = _settingsService.GetSettings();

        if (string.IsNullOrWhiteSpace(settings.SiteId))
        {
            output.SuppressOutput();
            return;
        }

        var siteIdJson = JsonSerializer.Serialize(settings.SiteId);
        var scriptUrlJson = JsonSerializer.Serialize(settings.ScriptUrl);

        // Inject the widget script only after the page's load event: an async
        // script tag still holds the load event open until its fetch times out,
        // so an unreachable Asyntai server would delay the page.
        output.TagName = "script";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Content.SetHtmlContent(
            "(function(){var l=function(){var s=document.createElement(\"script\");s.src=" + scriptUrlJson
            + ";s.async=true;s.setAttribute(\"data-asyntai-id\"," + siteIdJson
            + ");document.head.appendChild(s)};if(document.readyState===\"complete\"){l()}else{window.addEventListener(\"load\",l)}})();");
    }
}
