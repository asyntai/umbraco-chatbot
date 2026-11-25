using System.Text;
using System.Text.Json;
using Asyntai.Umbraco.Chatbot.Services;
using Microsoft.AspNetCore.Http;

namespace Asyntai.Umbraco.Chatbot.Middleware;

/// <summary>
/// Middleware that automatically injects the Asyntai chat widget script into HTML responses.
/// </summary>
public class AsyntaiWidgetMiddleware
{
    private readonly RequestDelegate _next;

    public AsyntaiWidgetMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, AsyntaiSettingsService settingsService)
    {
        // Skip backoffice requests, the feed, and the feed's own page renders
        if (context.Request.Path.StartsWithSegments("/umbraco")
            || context.Request.Path.StartsWithSegments(AsyntaiFeedService.FeedPath)
            || context.Request.Headers[AsyntaiFeedService.RenderHeader] == "1")
        {
            await _next(context);
            return;
        }

        // Check if we have a site ID configured
        var settings = settingsService.GetSettings();
        if (string.IsNullOrWhiteSpace(settings.SiteId))
        {
            await _next(context);
            return;
        }

        // Capture the original response body
        var originalBodyStream = context.Response.Body;

        using var newBodyStream = new MemoryStream();
        context.Response.Body = newBodyStream;

        await _next(context);

        // Check if it's an HTML response
        var contentType = context.Response.ContentType?.ToLowerInvariant() ?? "";
        if (!contentType.Contains("text/html"))
        {
            newBodyStream.Seek(0, SeekOrigin.Begin);
            await newBodyStream.CopyToAsync(originalBodyStream);
            context.Response.Body = originalBodyStream;
            return;
        }

        // Read the response
        newBodyStream.Seek(0, SeekOrigin.Begin);
        var responseBody = await new StreamReader(newBodyStream).ReadToEndAsync();

        // Build the injection script
        var siteIdJson = JsonSerializer.Serialize(settings.SiteId);
        var scriptUrlJson = JsonSerializer.Serialize(settings.ScriptUrl);

        // Inject the widget script only after the page's load event: a script
        // started before load still holds the load event open until its fetch
        // times out, so an unreachable Asyntai server would delay the page.
        var injection = $@"<script type=""text/javascript"">(function(){{var l=function(){{var s=document.createElement(""script"");s.src={scriptUrlJson};s.async=true;s.setAttribute(""data-asyntai-id"",{siteIdJson});document.head.appendChild(s)}};if(document.readyState===""complete""){{l()}}else{{window.addEventListener(""load"",l)}}}})();</script>";

        // Inject before </body> or append at the end
        if (responseBody.Contains("</body>", StringComparison.OrdinalIgnoreCase))
        {
            responseBody = responseBody.Replace("</body>", injection + "</body>", StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            responseBody += injection;
        }

        // Write the modified response
        var modifiedBytes = Encoding.UTF8.GetBytes(responseBody);
        context.Response.ContentLength = modifiedBytes.Length;
        context.Response.Body = originalBodyStream;
        await context.Response.Body.WriteAsync(modifiedBytes);
    }
}
