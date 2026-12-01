using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace LumaCut
{
    internal enum DisplayMode { System, Light, Dark }

    // All windows share the same dictionary. Replacing its brushes updates DynamicResource
    // bindings without rebuilding the visual tree or touching the mpv surface.
    internal sealed class Appearance : IDisposable
    {
        static readonly Dictionary<string, string> RoleNames = new Dictionary<string, string>
        {
            { "Surface", "surface" }, { "SurfaceLow", "surfaceContainerLow" },
            { "SurfaceHigh", "surfaceContainerHigh" }, { "SurfaceHighest", "surfaceContainerHighest" },
            { "OnSurface", "onSurface" }, { "OnSurfaceVariant", "onSurfaceVariant" },
            { "Outline", "outline" }, { "OutlineVariant", "outlineVariant" },
            { "Primary", "primary" }, { "OnPrimary", "onPrimary" },
            { "PrimaryContainer", "primaryContainer" }, { "OnPrimaryContainer", "onPrimaryContainer" },
            { "Error", "error" }, { "Scrim", "scrim" }
        };

        readonly string settingsFile;
        readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        readonly ResourceDictionary brushes = new ResourceDictionary();
#if NET10_0_OR_GREATER
        ResourceDictionary editorStyles;
        string fluentVariant;
#endif
        bool highContrast;
        public DisplayMode Mode { get; private set; }
        public MonetPreset Accent { get; private set; }
        public bool IsDark { get; private set; }
        public event Action Changed;

        public static string DefaultSettingsFile
        {
            get { return AppPaths.DataFile("appearance.ini"); }
        }

        public Appearance(string path)
        {
            settingsFile = Path.GetFullPath(path);
#if NET10_0_OR_GREATER
            brushes["EditorFont"] = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
            brushes["TimecodeFont"] = new FontFamily("Segoe UI Variable Text, Segoe UI");
#else
            brushes["EditorFont"] = new FontFamily("Microsoft YaHei UI, Segoe UI");
            brushes["TimecodeFont"] = new FontFamily("Consolas");
#endif
            Accent = MonetColors.Find(null);
            ReadPreferences();
            Refresh(true);
            SystemEvents.UserPreferenceChanged += WindowsPreferenceChanged;
            SystemParameters.StaticPropertyChanged += SystemParameterChanged;
        }

        public void Dispose()
        {
            SystemEvents.UserPreferenceChanged -= WindowsPreferenceChanged;
            SystemParameters.StaticPropertyChanged -= SystemParameterChanged;
        }

        void ReadPreferences()
        {
            if (!File.Exists(settingsFile)) return;
            string[] lines;
            try { lines = File.ReadAllLines(settingsFile); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            foreach (string line in lines)
            {
                if (line == "mode=light") Mode = DisplayMode.Light;
                else if (line == "mode=dark") Mode = DisplayMode.Dark;
                else if (line.StartsWith("accent=", StringComparison.Ordinal))
                    Accent = MonetColors.Find(line.Substring("accent=".Length));
            }
        }

        public void Select(DisplayMode mode, MonetPreset accent)
        {
            Mode = mode;
            Accent = accent;
            Refresh(true);
            Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
            string modeId = mode.ToString().ToLowerInvariant();
            File.WriteAllText(settingsFile, "mode=" + modeId + Environment.NewLine +
                "accent=" + accent.Id + Environment.NewLine, new UTF8Encoding(false));
        }

        public void AddResources(FrameworkElement target)
        {
            target.Resources.MergedDictionaries.Add(brushes);
        }

        public void AttachWindow(Window window)
        {
            AddResources(window);
#if NET10_0_OR_GREATER
            // Pin the window's presenter: changing the theme must not reparent the native video surface.
            window.Style = (Style)window.FindResource(typeof(Window));
#endif
            Action updateTitle = delegate
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                int value = !highContrast && IsDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int));
            };
            window.SourceInitialized += delegate { updateTitle(); };
            Changed += updateTitle;
            window.Closed += delegate { Changed -= updateTitle; };
        }

        void WindowsPreferenceChanged(object sender, UserPreferenceChangedEventArgs args)
        {
            if (!dispatcher.HasShutdownStarted)
                dispatcher.BeginInvoke(new Action(() => Refresh(false)));
        }

        void SystemParameterChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "HighContrast")
                WindowsPreferenceChanged(sender, null);
        }

        static bool UsesDarkApps()
        {
            const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            object flag = Registry.GetValue(key, "AppsUseLightTheme", 1);
            return flag is int && (int)flag == 0;
        }

        void Refresh(bool force)
        {
            bool dark = Mode == DisplayMode.Dark || (Mode == DisplayMode.System && UsesDarkApps());
            bool contrast = SystemParameters.HighContrast;
            if (!force && IsDark == dark && highContrast == contrast && !contrast) return;
            IsDark = dark;
            highContrast = contrast;
            var roles = Accent.Roles(dark);
            foreach (var role in RoleNames)
            {
                var color = contrast ? ContrastColor(role.Key) : ParseColor(roles[role.Value]);
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                brushes[role.Key] = brush;
            }
#if NET10_0_OR_GREATER
            ApplyFluent(contrast ? "HC" : (dark ? "Dark" : "Light"));
#endif
            var changed = Changed;
            if (changed != null) changed();
        }

#if NET10_0_OR_GREATER
        void ApplyFluent(string variant)
        {
            var dictionaries = Application.Current.Resources.MergedDictionaries;
            if (fluentVariant != variant)
            {
                // Let WPF own its theme dictionary; the runtime may replace it on a system change.
#pragma warning disable WPF0001 // ThemeMode is supported in WPF 10, but the code API is still marked experimental.
                Application.Current.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
                if (editorStyles == null) dictionaries.Add(brushes);
                var styles = App.ReadDictionary("FluentEditor.xaml");
                if (editorStyles == null) dictionaries.Add(styles);
                else dictionaries[dictionaries.IndexOf(editorStyles)] = styles;
                editorStyles = styles;
                fluentVariant = variant;
            }

            // Fluent templates consume these brush keys dynamically. The light/dark
            // dictionaries themselves bake the system accent into their default brushes.
            var primary = (SolidColorBrush)brushes["Primary"];
            var onPrimary = (SolidColorBrush)brushes["OnPrimary"];
            var hover = WithOpacity(primary, highContrast ? 1 : .90);
            var pressed = WithOpacity(primary, highContrast ? 1 : .80);
            brushes["AccentButtonBackground"] = primary;
            brushes["AccentButtonBackgroundPointerOver"] = hover;
            brushes["AccentButtonBackgroundPressed"] = pressed;
            brushes["AccentButtonForeground"] = onPrimary;
            brushes["AccentButtonForegroundPointerOver"] = onPrimary;
            brushes["AccentButtonForegroundPressed"] = onPrimary;
            brushes["RadioButtonOuterEllipseCheckedFill"] = primary;
            brushes["RadioButtonOuterEllipseCheckedStroke"] = primary;
            brushes["RadioButtonOuterEllipseCheckedStrokePointerOver"] = hover;
            brushes["RadioButtonCheckOuterEllipseCheckedFillPointerOver"] = hover;
            brushes["RadioButtonCheckOuterEllipseCheckedStrokePressed"] = pressed;
            brushes["RadioButtonCheckOuterEllipseCheckedFillPressed"] = pressed;
            brushes["RadioButtonCheckGlyphFill"] = onPrimary;
        }

        static SolidColorBrush WithOpacity(SolidColorBrush source, double opacity)
        {
            if (opacity == 1) return source;
            var brush = new SolidColorBrush(source.Color) { Opacity = opacity };
            brush.Freeze();
            return brush;
        }
#endif

        public static Color ParseColor(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        static Color ContrastColor(string role)
        {
            switch (role)
            {
                case "Primary": case "PrimaryContainer": return SystemColors.HighlightColor;
                case "OnPrimary": case "OnPrimaryContainer": return SystemColors.HighlightTextColor;
                case "OnSurface": case "OnSurfaceVariant": case "Error":
                case "Outline": case "OutlineVariant": return SystemColors.WindowTextColor;
                case "Scrim": return System.Windows.Media.Colors.Black;
                default: return SystemColors.WindowColor;
            }
        }

        [DllImport("dwmapi")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
