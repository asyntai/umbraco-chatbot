using Asyntai.Umbraco.Chatbot.Services;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;

namespace Asyntai.Umbraco.Chatbot.Notifications;

/// <summary>
/// Content changes that alter what the page feed shares: a page is published
/// or unpublished, moves (its address changes), goes to the recycle bin, or
/// gets or loses member protection.
/// </summary>
public class AsyntaiContentChangedHandler :
    INotificationHandler<ContentPublishedNotification>,
    INotificationHandler<ContentUnpublishedNotification>,
    INotificationHandler<ContentMovedNotification>,
    INotificationHandler<ContentMovedToRecycleBinNotification>,
    INotificationHandler<PublicAccessEntrySavedNotification>,
    INotificationHandler<PublicAccessEntryDeletedNotification>
{
    private readonly AsyntaiChanges _changes;

    public AsyntaiContentChangedHandler(AsyntaiChanges changes)
    {
        _changes = changes;
    }

    public void Handle(ContentPublishedNotification notification) => _changes.Mark();

    public void Handle(ContentUnpublishedNotification notification) => _changes.Mark();

    public void Handle(ContentMovedNotification notification) => _changes.Mark();

    public void Handle(ContentMovedToRecycleBinNotification notification) => _changes.Mark();

    public void Handle(PublicAccessEntrySavedNotification notification) => _changes.Mark();

    public void Handle(PublicAccessEntryDeletedNotification notification) => _changes.Mark();
}
