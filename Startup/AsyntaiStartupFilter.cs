using Asyntai.Umbraco.Chatbot.Middleware;
using Microsoft.AspNetCore.Builder;
using Umbraco.Cms.Web.Common.ApplicationBuilder;

namespace Asyntai.Umbraco.Chatbot.Startup;

/// <summary>
/// Pipeline filter that adds the Asyntai widget middleware to the Umbraco pipeline.
/// Built on Umbraco's own filter class, so new pipeline stages in later
/// Umbraco versions need no change here.
/// </summary>
public static class AsyntaiPipelineFilter
{
    public static UmbracoPipelineFilter Create()
    {
        return new UmbracoPipelineFilter("Asyntai")
        {
            PostPipeline = app => app.UseMiddleware<AsyntaiWidgetMiddleware>(),
        };
    }
}
