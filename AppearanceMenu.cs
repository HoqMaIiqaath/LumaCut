using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LumaCut
{
    internal sealed class AppearanceMenu
    {
        readonly Appearance theme;
        readonly ContextMenu menu;
        readonly Dictionary<DisplayMode, MenuItem> modes = new Dictionary<DisplayMode, MenuItem>();
        readonly Dictionary<MonetPreset, MenuItem> accents = new Dictionary<MonetPreset, MenuItem>();
        readonly Action<string> report;

        public AppearanceMenu(Button anchor, Appearance appearance, Action<string> reportError)
        {
            theme = appearance;
            report = reportError;
            menu = CreateMenu(theme);
            menu.MinWidth = 182;
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;
            AutomationProperties.SetName(menu, "外观");
            AddMode("跟随 Windows", DisplayMode.System);
            AddMode("浅色", DisplayMode.Light);
            AddMode("深色", DisplayMode.Dark);
            var separator = new Separator();
#if !NET10_0_OR_GREATER
            separator.SetResourceReference(FrameworkElement.StyleProperty, typeof(Separator));
#endif
            menu.Items.Add(separator);
            Section("强调色");
            foreach (var preset in MonetColors.Presets)
            {
                var item = Choice(preset.Name, "Accent-" + preset.Id);
                item.Icon = new Ellipse { Width = 12, Height = 12, Margin = new Thickness(0, 0, 9, 0) };
                accents.Add(preset, item);
                var selected = preset;
                item.Click += delegate { Apply(theme.Mode, selected); };
            }
            menu.Opened += delegate
            {
                UpdateChecks();
                theme.Changed += UpdateChecks;
            };
            menu.Closed += delegate { theme.Changed -= UpdateChecks; };
            anchor.ContextMenu = menu;
            anchor.Click += delegate { menu.IsOpen = true; };
        }

        public static ContextMenu CreateMenu(Appearance theme)
        {
            var control = new ContextMenu();
            theme.AddResources(control);
#if !NET10_0_OR_GREATER
            control.Resources.MergedDictionaries.Add(App.ReadDictionary("ThemeMenu.xaml"));
#endif
            control.SetResourceReference(FrameworkElement.StyleProperty, typeof(ContextMenu));
            return control;
        }

        void Section(string text)
        {
            var header = new MenuItem { Header = text };
            header.SetResourceReference(FrameworkElement.StyleProperty, "MenuSection");
            menu.Items.Add(header);
        }

        MenuItem Choice(string label, string id)
        {
            var item = new MenuItem { Header = label, IsCheckable = true, StaysOpenOnClick = true };
            AutomationProperties.SetAutomationId(item, id);
            menu.Items.Add(item);
            return item;
        }

        void AddMode(string label, DisplayMode mode)
        {
            var item = Choice(label, "Mode-" + mode.ToString().ToLowerInvariant());
            modes.Add(mode, item);
            item.Click += delegate { Apply(mode, theme.Accent); };
        }

        void Apply(DisplayMode mode, MonetPreset accent)
        {
            try { theme.Select(mode, accent); }
            catch (IOException ex) { report("本次外观已应用，但设置未能保存：" + ex.Message); }
            catch (UnauthorizedAccessException ex) { report("本次外观已应用，但设置未能保存：" + ex.Message); }
            UpdateChecks();
        }

        void UpdateChecks()
        {
            foreach (var pair in modes) pair.Value.IsChecked = pair.Key == theme.Mode;
            foreach (var pair in accents)
            {
                pair.Value.IsChecked = pair.Key.Id == theme.Accent.Id;
                var swatch = (Ellipse)pair.Value.Icon;
                var color = Appearance.ParseColor(pair.Key.Roles(theme.IsDark)["primary"]);
                swatch.Fill = new SolidColorBrush(color);
            }
        }
    }
}
