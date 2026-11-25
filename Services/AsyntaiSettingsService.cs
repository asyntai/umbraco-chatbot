using System.Text.Json;
using Asyntai.Umbraco.Chatbot.Models;
using Microsoft.Extensions.Hosting;

namespace Asyntai.Umbraco.Chatbot.Services;

/// <summary>
/// Service for managing Asyntai settings persistence.
/// </summary>
public class AsyntaiSettingsService
{
    private readonly string _settingsFilePath;
    private readonly object _lock = new();
    private AsyntaiSettings? _cachedSettings;

    public AsyntaiSettingsService(IHostEnvironment hostEnvironment)
    {
        var appDataPath = Path.Combine(hostEnvironment.ContentRootPath, "App_Data", "Asyntai");
        Directory.CreateDirectory(appDataPath);
        _settingsFilePath = Path.Combine(appDataPath, "settings.json");
    }

    /// <summary>
    /// Gets the current settings. Treat the result as read-only; use Change to edit.
    /// </summary>
    public AsyntaiSettings GetSettings()
    {
        lock (_lock)
        {
            if (_cachedSettings != null)
            {
                return _cachedSettings;
            }

            if (!File.Exists(_settingsFilePath))
            {
                _cachedSettings = new AsyntaiSettings();
                return _cachedSettings;
            }

            try
            {
                var json = File.ReadAllText(_settingsFilePath);
                _cachedSettings = JsonSerializer.Deserialize<AsyntaiSettings>(json) ?? new AsyntaiSettings();
            }
            catch
            {
                _cachedSettings = new AsyntaiSettings();
            }

            return _cachedSettings;
        }
    }

    /// <summary>
    /// Saves the settings.
    /// </summary>
    public void SaveSettings(AsyntaiSettings settings)
    {
        lock (_lock)
        {
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            var temp = _settingsFilePath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, _settingsFilePath, true);
            _cachedSettings = settings;
        }
    }

    /// <summary>
    /// Applies a change to a copy of the settings and saves it.
    /// </summary>
    public AsyntaiSettings Change(Action<AsyntaiSettings> change)
    {
        lock (_lock)
        {
            var copy = GetSettings().Copy();
            change(copy);
            SaveSettings(copy);
            return copy;
        }
    }

    /// <summary>
    /// Updates specific settings fields.
    /// </summary>
    public void UpdateSettings(string siteId, string? scriptUrl = null, string? accountEmail = null)
    {
        Change(settings =>
        {
            settings.SiteId = siteId;

            if (!string.IsNullOrWhiteSpace(scriptUrl))
            {
                settings.ScriptUrl = scriptUrl;
            }

            if (!string.IsNullOrWhiteSpace(accountEmail))
            {
                settings.AccountEmail = accountEmail;
            }
        });
    }

    /// <summary>
    /// Resets all settings to defaults. The feed token goes with them.
    /// </summary>
    public void ResetSettings()
    {
        SaveSettings(new AsyntaiSettings());
    }

    /// <summary>
    /// Checks if the chatbot is connected (has a site ID).
    /// </summary>
    public bool IsConnected()
    {
        var settings = GetSettings();
        return !string.IsNullOrWhiteSpace(settings.SiteId);
    }

    /// <summary>
    /// The tokens the feed accepts now: the live one while sharing is on,
    /// and a pending one during a sign-in.
    /// </summary>
    public IReadOnlyList<string> AcceptedTokens()
    {
        var settings = GetSettings();
        var tokens = new List<string>();
        if (settings.FeedEnabled && !string.IsNullOrEmpty(settings.FeedToken))
        {
            tokens.Add(settings.FeedToken);
        }
        if (!string.IsNullOrEmpty(settings.PendingToken))
        {
            tokens.Add(settings.PendingToken);
        }
        return tokens;
    }
}
