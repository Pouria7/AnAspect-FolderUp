namespace FolderUp.Core.Models;

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

public enum PopupIconSize
{
    Small,
    Medium,
    Large
}

/// <summary>
/// User-configurable settings persisted in <c>config.json</c>.
/// </summary>
public sealed class AppSettings
{
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public PopupIconSize PopupIconSize { get; set; } = PopupIconSize.Medium;
    public int MaxVisibleItems { get; set; } = 12;
    public bool StartWithWindows { get; set; }
    public string IconLayoutRendererId { get; set; } = "default-adaptive";
    public string IconContainerThemeId { get; set; } = "default-frosted";
    public string ThemeProviderId { get; set; } = "default-fluent";
    public List<string> EnabledPluginIds { get; set; } = [];
    public List<string> DisabledPluginIds { get; set; } = [];

    public bool IsPluginEnabled(string pluginId, bool enabledByDefault)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return enabledByDefault;
        }

        if (DisabledPluginIds is not null &&
            DisabledPluginIds.Contains(pluginId, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        if (EnabledPluginIds is not null &&
            EnabledPluginIds.Contains(pluginId, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return enabledByDefault;
    }
}
