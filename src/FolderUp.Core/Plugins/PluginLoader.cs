using System.Reflection;
using FolderUp.Abstractions.Icons;
using FolderUp.Abstractions.Plugins;
using FolderUp.Abstractions.Popup;
using FolderUp.Abstractions.Theming;

namespace FolderUp.Core.Plugins;

/// <summary>
/// Aggregated extension instances discovered from the plugins directory.
/// </summary>
public sealed record PluginRegistry(
    IReadOnlyList<IIconLayoutRenderer> IconRenderers,
    IReadOnlyList<IPopupItemAction> PopupActions,
    IReadOnlyList<IPopupThemeProvider> ThemeProviders,
    IReadOnlyList<IIconContainerThemeProvider> IconContainerThemes,
    IReadOnlyList<string> LoadErrors)
{
    public static PluginRegistry Empty { get; } = new([], [], [], [], []);

    public int TotalExtensionCount =>
        IconRenderers.Count + PopupActions.Count + ThemeProviders.Count + IconContainerThemes.Count;
}

/// <summary>
/// Minimal plugin loader scanning a directory for DLLs implementing FolderUp abstractions.
/// </summary>
public static class PluginLoader
{
    public static PluginRegistry LoadFromDirectory(string pluginsDirectory)
    {
        if (string.IsNullOrWhiteSpace(pluginsDirectory) || !Directory.Exists(pluginsDirectory))
        {
            return PluginRegistry.Empty;
        }

        List<IIconLayoutRenderer> iconRenderers = [];
        List<IPopupItemAction> popupActions = [];
        List<IPopupThemeProvider> themeProviders = [];
        List<IIconContainerThemeProvider> iconContainerThemes = [];
        List<string> errors = [];

        var seenRenderers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenContainerThemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string dllPath in Directory.EnumerateFiles(pluginsDirectory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var context = new PluginLoadContext(dllPath);
                Assembly assembly = context.LoadFromAssemblyPath(Path.GetFullPath(dllPath));

                foreach (Type type in GetLoadableTypes(assembly))
                {
                    if (type.IsAbstract || type.IsInterface || type.GetConstructor(Type.EmptyTypes) is null)
                    {
                        continue;
                    }

                    if (typeof(IIconPlugin).IsAssignableFrom(type) &&
                        Activator.CreateInstance(type) is IIconPlugin iconPlugin)
                    {
                        foreach (IIconLayoutRenderer renderer in iconPlugin.GetLayoutRenderers())
                        {
                            if (renderer is not null && seenRenderers.Add(renderer.Id))
                            {
                                iconRenderers.Add(renderer);
                            }
                        }

                        foreach (IIconContainerThemeProvider containerTheme in iconPlugin.GetContainerThemes())
                        {
                            if (containerTheme is not null && seenContainerThemes.Add(containerTheme.Id))
                            {
                                iconContainerThemes.Add(containerTheme);
                            }
                        }
                    }

                    if (typeof(IIconLayoutRenderer).IsAssignableFrom(type) &&
                        Activator.CreateInstance(type) is IIconLayoutRenderer standaloneRenderer &&
                        seenRenderers.Add(standaloneRenderer.Id))
                    {
                        iconRenderers.Add(standaloneRenderer);
                    }

                    if (typeof(IIconContainerThemeProvider).IsAssignableFrom(type) &&
                        Activator.CreateInstance(type) is IIconContainerThemeProvider standaloneContainerTheme &&
                        seenContainerThemes.Add(standaloneContainerTheme.Id))
                    {
                        iconContainerThemes.Add(standaloneContainerTheme);
                    }

                    if (typeof(IPopupItemAction).IsAssignableFrom(type) &&
                        Activator.CreateInstance(type) is IPopupItemAction action)
                    {
                        popupActions.Add(action);
                    }

                    if (typeof(IPopupThemeProvider).IsAssignableFrom(type) &&
                        Activator.CreateInstance(type) is IPopupThemeProvider theme)
                    {
                        themeProviders.Add(theme);
                    }
                }
            }
            catch (Exception ex)
            {
                errors.Add($"Failed to load plugin '{Path.GetFileName(dllPath)}': {ex.Message}");
            }
        }

        return new PluginRegistry(iconRenderers, popupActions, themeProviders, iconContainerThemes, errors);
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }
}
