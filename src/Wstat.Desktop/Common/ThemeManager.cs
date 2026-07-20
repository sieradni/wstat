using System.Windows;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;

namespace Wstat.Desktop.Common;

internal static class ThemeManager
{
    public static bool IsDarkMode { get; private set; }

    public static event Action? ThemeChanged;

    public static void SetTheme(bool isDark)
    {
        if (IsDarkMode == isDark) return;
        IsDarkMode = isDark;

        var app = System.Windows.Application.Current;
        if (app == null) return;

        var themeUri = isDark
            ? new Uri("pack://application:,,,/Wstat.Desktop;component/Themes/DarkTheme.xaml")
            : new Uri("pack://application:,,,/Wstat.Desktop;component/Themes/LightTheme.xaml");

        // Replace the entire Resources object so DynamicResource bindings at ALL levels
        // (application, theme, system) are forced to re-evaluate.
        var newResources = new ResourceDictionary();
        newResources.MergedDictionaries.Add(new ResourceDictionary { Source = themeUri });
        app.Resources = newResources;

        ThemeChanged?.Invoke();
    }

    public static MediaBrush GetBrush(string key)
    {
        var app = System.Windows.Application.Current;
        if (app != null)
        {
            var res = app.TryFindResource(key);
            if (res is MediaBrush brush) return brush;
            if (res is MediaColor color) return BrushCache.Get(color);
        }
        return System.Windows.Media.Brushes.Transparent;
    }

    public static MediaColor GetColor(string key)
    {
        var app = System.Windows.Application.Current;
        if (app != null && app.TryFindResource(key) is MediaColor color)
            return color;
        return System.Windows.Media.Colors.Transparent;
    }
}
