using System.Reflection;
using DesktopFolders.Abstractions.Icons;
using DesktopFolders.Abstractions.Popup;
using DesktopFolders.Abstractions.Theming;

namespace DesktopFolders.Core.Plugins;

/// <summary>
/// Aggregated extension instances discovered from the plugins directory.
/// </summary>
public sealed record PluginRegistry(
    IReadOnlyList<IIconLayoutRenderer> IconRenderers,
    IReadOnlyList<IPopupItemAction> PopupActions,
    IReadOnlyList<IPopupThemeProvider> ThemeProviders,
    IReadOnlyList<string> LoadErrors)
{
    public static PluginRegistry Empty { get; } = new([], [], [], []);

    public int TotalExtensionCount =>
        IconRenderers.Count + PopupActions.Count + ThemeProviders.Count;
}

/// <summary>
/// Minimal plugin loader skeleton scanning a directory for DLLs implementing FolderUp abstractions.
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
        List<string> errors = [];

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

                    if (typeof(IIconLayoutRenderer).IsAssignableFrom(type) &&
                        Activator.CreateInstance(type) is IIconLayoutRenderer renderer)
                    {
                        iconRenderers.Add(renderer);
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

        return new PluginRegistry(iconRenderers, popupActions, themeProviders, errors);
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
