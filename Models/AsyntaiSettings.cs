namespace Asyntai.Umbraco.Chatbot.Models;

/// <summary>
/// Settings model for Asyntai chatbot configuration.
/// Stored in App_Data, which the site never serves.
/// </summary>
public class AsyntaiSettings
{
    /// <summary>
    /// The site ID provided by Asyntai after connection.
    /// </summary>
    public string SiteId { get; set; } = string.Empty;

    /// <summary>
    /// The URL of the chat widget script.
    /// </summary>
    public string ScriptUrl { get; set; } = "https://asyntai.com/static/js/chat-widget.js";

    /// <summary>
    /// The email associated with the Asyntai account.
    /// </summary>
    public string AccountEmail { get; set; } = string.Empty;

    /// <summary>
    /// Signing secret of the page feed. Never sent to a browser.
    /// </summary>
    public string FeedToken { get; set; } = string.Empty;

    /// <summary>
    /// Whether the chatbot may read the published pages.
    /// </summary>
    public bool FeedEnabled { get; set; }

    /// <summary>
    /// The public site address registered with the feed.
    /// </summary>
    public string SiteUrl { get; set; } = string.Empty;

    /// <summary>
    /// A new feed token, accepted while the owner signs in.
    /// </summary>
    public string PendingToken { get; set; } = string.Empty;

    /// <summary>
    /// The connect handshake this site started, and when.
    /// </summary>
    public string State { get; set; } = string.Empty;

    public long StateAt { get; set; }

    public AsyntaiSettings Copy() => (AsyntaiSettings)MemberwiseClone();
}
