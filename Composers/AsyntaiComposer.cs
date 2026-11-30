using Asyntai.Umbraco.Chatbot.Notifications;
using Asyntai.Umbraco.Chatbot.Services;
using Asyntai.Umbraco.Chatbot.Startup;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Web.Common.ApplicationBuilder;

namespace Asyntai.Umbraco.Chatbot.Composers;

/// <summary>
/// Umbraco composer for registering Asyntai services.
/// This is automatically discovered and executed by Umbraco.
/// </summary>
public class AsyntaiComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<AsyntaiSettingsService>();
        builder.Services.AddSingleton<AsyntaiRemote>();
        builder.Services.AddSingleton<AsyntaiFeedService>();
        builder.Services.AddTransient<AsyntaiPageSource>();
        builder.Services.AddSingleton<AsyntaiChanges>();

        // Published changes reach the chatbot without waiting for the daily read.
        builder
            .AddNotificationHandler<ContentPublishedNotification, AsyntaiContentChangedHandler>()
            .AddNotificationHandler<ContentUnpublishedNotification, AsyntaiContentChangedHandler>()
            .AddNotificationHandler<ContentMovedNotification, AsyntaiContentChangedHandler>()
            .AddNotificationHandler<ContentMovedToRecycleBinNotification, AsyntaiContentChangedHandler>()
            .AddNotificationHandler<PublicAccessEntrySavedNotification, AsyntaiContentChangedHandler>()
            .AddNotificationHandler<PublicAccessEntryDeletedNotification, AsyntaiContentChangedHandler>();

        // Register the pipeline filter to auto-inject middleware
        builder.Services.Configure<UmbracoPipelineOptions>(options =>
        {
            options.AddFilter(AsyntaiPipelineFilter.Create());
        });
    }
}
