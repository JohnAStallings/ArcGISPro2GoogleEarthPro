using ArcGIS.Desktop.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;

namespace ArcGISPro2GoogleEarthPro
{
    public enum ToolThemeMode { FollowPro, Light, Dark }

    /// <summary>
    /// The tool's colors and shared styles. Merge it into the resources of each window, page or pane and use the A2E_* brushes
    /// with DynamicResource, so whatever is open recolors when the theme picker changes.
    /// </summary>
    public class ToolThemeDictionary : ResourceDictionary
    {
        public ToolThemeDictionary()
        {
            MergedDictionaries.Add(ToolTheme.Colors());
            MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(ToolTheme.Root + "A2EStyles.xaml") });
            ToolTheme.Track(this);
        }

        internal void SwapColors() => MergedDictionaries[0] = ToolTheme.Colors();
    }

    /// <summary>
    /// The light or dark choice from the theme picker. Remembered between sessions.
    /// </summary>
    internal static class ToolTheme
    {
        internal const string Root = "pack://application:,,,/ArcGISPro2GoogleEarthPro;component/Themes/";

        private static string SettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArcGISPro2GoogleEarthPro", "Theme.txt");

        private static readonly List<WeakReference<ToolThemeDictionary>> _open = new();
        private static ToolThemeMode? _mode;

        internal static ToolThemeMode Mode
        {
            get => _mode ??= Load();
            set
            {
                if (Mode == value) return;
                _mode = value;
                Save(value);
                foreach (WeakReference<ToolThemeDictionary> item in _open.ToArray())
                {
                    if (item.TryGetTarget(out ToolThemeDictionary theme)) theme.SwapColors();
                    else _open.Remove(item);
                }
            }
        }

        internal static bool IsDark => Mode switch
        {
            ToolThemeMode.Dark => true,
            ToolThemeMode.Light => false,
            _ => ProIsDark()
        };

        private static bool ProIsDark()
        {
            try { return FrameworkApplication.ApplicationTheme is ApplicationTheme.Dark or ApplicationTheme.HighContrast; }
            catch (Exception) { return false; } // The XAML designer has no Pro application.
        }

        internal static ResourceDictionary Colors() =>
            new ResourceDictionary { Source = new Uri(Root + (IsDark ? "A2EColorsDark.xaml" : "A2EColorsLight.xaml")) };

        internal static void Track(ToolThemeDictionary theme)
        {
            _open.RemoveAll(item => !item.TryGetTarget(out _));
            _open.Add(new WeakReference<ToolThemeDictionary>(theme));
        }

        private static ToolThemeMode Load()
        {
            try
            {
                if (File.Exists(SettingsPath) && Enum.TryParse(File.ReadAllText(SettingsPath).Trim(), out ToolThemeMode saved) && Enum.IsDefined(saved))
                    return saved;
            }
            catch (Exception)
            {
                // An unreadable setting just means the default.
            }
            return ToolThemeMode.FollowPro;
        }

        private static void Save(ToolThemeMode mode)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                File.WriteAllText(SettingsPath, mode.ToString());
            }
            catch (Exception)
            {
                // Not being able to save the choice shouldn't get in the way of using it.
            }
        }
    }
}
