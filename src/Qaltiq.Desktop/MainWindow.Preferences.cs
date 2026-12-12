using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Win32;
using Qaltiq.Core;

namespace Qaltiq.Desktop;

public partial class MainWindow
{
    private static readonly string[] Themes = ["system", "light", "dark", "graphite", "midnight", "ocean", "glass", "custom"];
    private static readonly string[] Typefaces = ["system", "serif", "mono"];
    private static readonly string[] BrushKeys = ["Canvas", "Shell", "Surface", "Key", "Hover", "Line", "Ink", "Muted", "Accent", "AccentFill", "OnAccent", "Error"];

    private void ApplyTheme(Preferences preferences)
    {
        var resources = Application.Current.Resources;
        var theme = preferences.Theme;
        if (theme == "system")
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            theme = key?.GetValue("AppsUseLightTheme") is 0 ? "glass-dark" : "glass";
        }
        var glass = theme is "glass" or "glass-dark";

        string[] palette = theme switch
        {
            "light" => ["F5F5F7", "FFFFFF", "FFFFFF", "E7EAF0", "D6E4F6", "B4BDC9", "101114", "525866", "005CB9", "006ADD", "FFFFFF", "A52A1F"],
            "graphite" => ["1C1C1E", "232325", "26282C", "303238", "3B3E45", "44474F", "F5F5F7", "BEC2CA", "80BBFF", "007AFF", "101114", "FFA99E"],
            "midnight" => ["101F30", "132335", "172B42", "213851", "304C69", "48617B", "F5F5F7", "B7C8D9", "86BEFF", "007AFF", "101114", "FFA99E"],
            "ocean" => ["10222B", "132A34", "17313C", "20404D", "2B5362", "3D5D6A", "F5F5F7", "B4CAD1", "5FE4F1", "22D3EE", "101114", "FFA99E"],
            "glass" => ["DCE4EE", "C4F6F9FD", "EFF4FA", "F7FAFF", "D7E5F5", "96A9BC", "101725", "43546A", "0057A8", "0068D9", "FFFFFF", "9C291E"],
            "glass-dark" => ["182330", "B52B3746", "263447", "354456", "40566D", "60768C", "F5F5F7", "C7D3E1", "9ACBFF", "1671D5", "FFFFFF", "FFA99E"],
            _ => ["101114", "17191E", "1C1C1E", "26282C", "353942", "353942", "F5F5F7", "A8ADB8", "66B0FF", "007AFF", "101114", "FFA99E"]
        };
        for (var i = 0; i < BrushKeys.Length; i++)
            resources[BrushKeys[i]] = MakeBrush("#" + palette[i]);

        if (theme == "custom" && preferences.CanvasColor.Length > 0)
        {
            var canvas = MakeBrush(preferences.CanvasColor);
            var ink = Luminance(canvas.Color) > .27 ? Colors.Black : Colors.White;
            resources["Canvas"] = canvas;
            resources["Shell"] = Tint(canvas.Color, ink, .04);
            resources["Surface"] = Tint(canvas.Color, ink, .06);
            resources["Key"] = Tint(canvas.Color, ink, .105);
            resources["Hover"] = Tint(canvas.Color, ink, .18);
            resources["Line"] = Tint(canvas.Color, ink, .29);
            resources["Ink"] = new SolidColorBrush(ink);
            resources["Muted"] = resources["Accent"] = resources["Error"] = resources["Ink"];
        }
        if (theme == "custom" && preferences.Accent.Length > 0)
        {
            var accent = MakeBrush(preferences.Accent);
            resources["AccentFill"] = accent;
            resources["OnAccent"] = Luminance(accent.Color) > .179 ? Brushes.Black : Brushes.White;
            var canvas = ((SolidColorBrush)resources["Canvas"]).Color;
            var luminance = Luminance(accent.Color);
            var baseLuminance = Luminance(canvas);
            if ((Math.Max(luminance, baseLuminance) + .05) / (Math.Min(luminance, baseLuminance) + .05) >= 4.5)
                resources["Accent"] = accent;
        }
        var highContrast = SystemParameters.HighContrast;
        if (highContrast)
        {
            Brush[] high = [SystemColors.WindowBrush, SystemColors.WindowBrush, SystemColors.WindowBrush,
                SystemColors.ControlBrush, SystemColors.ControlBrush, SystemColors.WindowTextBrush,
                SystemColors.WindowTextBrush, SystemColors.WindowTextBrush, SystemColors.WindowTextBrush,
                SystemColors.HighlightBrush, SystemColors.HighlightTextBrush, SystemColors.WindowTextBrush];
            for (var i = 0; i < BrushKeys.Length; i++) resources[BrushKeys[i]] = high[i];
        }
        glass &= !highContrast;
        ApplyMaterials(resources, glass, theme == "glass-dark", preferences);
        resources["KeyRadius"] = new CornerRadius(glass ? Math.Min(28, 12 + preferences.Radius) : preferences.Radius);
        var keyInset = (glass ? 3 : 5) + preferences.Density * 2;
        resources["KeyPadding"] = new Thickness(9, keyInset, 9, keyInset);
        resources["KeyMargin"] = new Thickness(3 + preferences.Density);
        resources["UiFont"] = new FontFamily(preferences.Typeface switch
        {
            "mono" => "Consolas", "serif" => "Georgia", _ => "Segoe UI Variable, Segoe UI"
        });
        var blur = preferences.Blur && preferences.CanvasOpacity < 100 && !highContrast && (glass || theme == "custom");
        ApplyBackdrop(resources, blur, preferences.CanvasOpacity);
    }

    private void ApplyMaterials(ResourceDictionary resources, bool glass, bool dark, Preferences preferences)
    {
        resources["WindowSheen"] = glass
            ? Fade(dark ? "#263F6080" : "#B8FFFFFF", dark ? "#00131D28" : "#10A8BBD3") : Brushes.Transparent;
        resources["Key"] = glass
            ? Fade(dark ? "#EE47586D" : "#FAFFFFFF", dark ? "#BA293647" : "#BFE8F0FB") : resources["Key"];
        resources["KeyRim"] = glass
            ? Fade(dark ? "#6ED1E0F2" : "#FFFFFFFF", dark ? "#4073869C" : "#7896ABC2") : Brushes.Transparent;
        resources["OperatorFill"] = glass
            ? Fade(dark ? "#EB385B7A" : "#F2F1F8FF", dark ? "#CF263E57" : "#DBCEE0F6") : resources["Key"];
        resources["UtilityFill"] = glass
            ? Fade(dark ? "#D2324051" : "#CBF4F8FD", dark ? "#93243645" : "#A5CCD9E9") : resources["Key"];
        resources["ReadoutFill"] = glass
            ? Fade(dark ? "#DE1A2633" : "#F4FFFFFF", dark ? "#E22E3F52" : "#DBEDF4FD") : resources["Surface"];
        resources["ReadoutRim"] = glass ? resources["KeyRim"] : resources["Line"];
        resources["ToolbarFill"] = glass ? resources["UtilityFill"] : Brushes.Transparent;
        resources["ToolbarRim"] = glass ? resources["KeyRim"] : Brushes.Transparent;
        if (glass) resources["AccentFill"] = Fade("#1371DD", "#0055BC");

        resources["PickerRadius"] = new CornerRadius(glass ? 16 : 7);
        resources["FieldRadius"] = new CornerRadius(glass ? 10 : 4);
        resources["PanelRadius"] = new CornerRadius(glass ? 20 : 12);
        resources["ReadoutRadius"] = new CornerRadius(glass ? 24 : 14);
        resources["ReadoutPadding"] = glass ? new Thickness(15, 7, 15, 9) : new Thickness(12, 6, 12, 6);
        resources["ReadoutMargin"] = glass ? new Thickness(3, 0, 3, 9) : new Thickness(3, 0, 3, 7);
        resources["ContentMargin"] = glass ? new Thickness(16, 8, 16, 15) : new Thickness(12, 5, 12, 12);
        resources["NavigationMargin"] = glass ? new Thickness(16, 9, 16, 0) : new Thickness(12, 7, 12, 0);
        resources["NumberKeySize"] = glass ? Math.Clamp(preferences.FontSize + 8d, 20, 27) : Math.Min(18d, preferences.FontSize + 1);
        resources["OperatorKeySize"] = glass ? Math.Clamp(preferences.FontSize + 7d, 19, 26) : Math.Min(18d, preferences.FontSize + 1);
        Result.FontSize = glass ? preferences.Compact ? 47 : 56 : 42;
    }

    private static LinearGradientBrush Fade(string top, string bottom)
    {
        var brush = new LinearGradientBrush(MakeBrush(top).Color, MakeBrush(bottom).Color, 90);
        brush.Freeze();
        return brush;
    }

    private void ApplyBackdrop(ResourceDictionary resources, bool requested, int opacity)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) || PresentationSource.FromVisual(this) is not HwndSource source
            || source.CompositionTarget is null) return;
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        var enabled = requested && key?.GetValue("EnableTransparency") is not 0;
        var canvas = ((SolidColorBrush)resources["Canvas"]).Color;
        var dark = Luminance(canvas) < .27 ? 1 : 0;
        _ = DwmSetWindowAttribute(source.Handle, 20, ref dark, sizeof(int));
        var roundCorners = 2;
        _ = DwmSetWindowAttribute(source.Handle, 33, ref roundCorners, sizeof(int));
        var backdrop = enabled ? 3 : 1;
        var applied = DwmSetWindowAttribute(source.Handle, 38, ref backdrop, sizeof(int)) == 0;
        enabled &= applied;
        if (WindowChrome.GetWindowChrome(this) is { } chrome)
            chrome.GlassFrameThickness = new Thickness(enabled ? -1 : 0);
        source.CompositionTarget.BackgroundColor = enabled ? Colors.Transparent : canvas;
        if (enabled)
        {
            var tint = new SolidColorBrush(canvas) { Opacity = opacity / 100d };
            tint.Freeze();
            resources["Canvas"] = tint;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private static SolidColorBrush Tint(Color source, Color destination, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return new SolidColorBrush(Color.FromRgb(Channel(source.R, destination.R),
            Channel(source.G, destination.G), Channel(source.B, destination.B)));
    }

    private static SolidColorBrush MakeBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value)
        {
            var x = value / 255d;
            return x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
        }
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }

    private void SystemPreferencesChanged(object sender, UserPreferenceChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => ApplyTheme(session.Settings));

    private void AccessibilityChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast))
            Dispatcher.BeginInvoke(() => ApplyTheme(session.Settings));
    }

    private Window CreateDialog(string title, double width)
    {
        var dialog = new Window
        {
            Owner = this, Title = title + " — Qaltiq", Width = width, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            FontFamily = FontFamily, FontSize = FontSize
        };
        dialog.SetResourceReference(BackgroundProperty, "Surface");
        dialog.SetResourceReference(ForegroundProperty, "Ink");
        return dialog;
    }

    private void OpenSettings(object sender, RoutedEventArgs e) => ShowSettings();

    private void ShowSettings()
    {
        var dialog = CreateDialog(L("settings"), 515);
        dialog.Height = Math.Min(565, SystemParameters.WorkArea.Height);
        var root = new DockPanel { Margin = new Thickness(14) };
        dialog.Content = root;
        var footer = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var tabs = new TabControl();
        tabs.SetResourceReference(BackgroundProperty, "Surface");
        tabs.SetResourceReference(BorderBrushProperty, "Line");
        root.Children.Add(tabs);

        StackPanel Tab(string name)
        {
            var panel = new StackPanel { Margin = new Thickness(12) };
            tabs.Items.Add(new TabItem { Header = L(name), Content = new ScrollViewer
            {
                Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            } });
            return panel;
        }

        void Label(Panel target, FrameworkElement control, string key)
        {
            target.Children.Add(new Label { Content = L(key) });
            target.Children.Add(control);
            AutomationProperties.SetName(control, L(key));
        }

        ComboBox Pick(Panel target, string key, IEnumerable<string> values)
        {
            var box = new ComboBox { ItemsSource = values, MinHeight = 29, Margin = new Thickness(0, 0, 0, 7) };
            Label(target, box, key);
            return box;
        }

        CheckBox Check(Panel target, string key)
        {
            var check = new CheckBox { Content = L(key) };
            target.Children.Add(check);
            return check;
        }

        TextBox Input(Panel target, string key, int length)
        {
            var field = new TextBox { MinHeight = 28, MaxLength = length, Margin = new Thickness(0, 0, 0, 7) };
            Label(target, field, key);
            return field;
        }

        var general = Tab("general");
        var languages = new[] { "fr", "en" };
        var language = Pick(general, "language", languages.Select(L));
        var topmost = Check(general, "topmost");
        var compact = Check(general, "compact");
        var appearance = Tab("appearance");
        var theme = Pick(appearance, "theme", Themes.Select(L));
        var accent = Input(appearance, "accent", 7);
        var canvas = Input(appearance, "canvasColor", 7);
        var density = Pick(appearance, "density", new[] { L("tight"), L("normal"), L("spacious") });
        var radius = Pick(appearance, "radius", Enumerable.Range(0, 29).Select(n => n.ToString()));
        var font = Pick(appearance, "font", Enumerable.Range(12, 11).Select(n => n.ToString()));
        var typeface = Pick(appearance, "typeface", new[] { L("systemFont"), "Georgia", "Consolas" });
        var blur = Check(appearance, "blur");
        var opacity = Pick(appearance, "canvasOpacity", Enumerable.Range(70, 31).Select(n => n + "%"));
        var reduceMotion = Check(appearance, "reduceMotion");
        var calculation = Tab("calculation");
        var angle = Pick(calculation, "angles", Enum.GetNames<AngleUnit>());
        var precision = Pick(calculation, "precision", Enumerable.Range(1, 17).Select(n => n.ToString()));
        var data = Tab("privacy");
        var history = Check(data, "saveHistory");
        var memory = Check(data, "saveMemory");
        var shortcuts = Tab("shortcuts");
        shortcuts.Children.Add(new TextBlock { Text = L("keys"), TextWrapping = TextWrapping.Wrap, LineHeight = 22 });
        string[] actions = ["history", "memory", "settings", "theme", "standard", "scientific", "combined", "programmer", "graph", "converter", "dates"];
        var shortcutFields = actions.Select(action => Input(shortcuts, action, 18)).ToArray();
        var about = Tab("about");
        var assembly = typeof(App).Assembly;
        var version = assembly.GetName().Version?.ToString(3);
        about.Children.Add(new TextBlock { Text = $"Qaltiq {version}\nPrecision. Speed. Simplicity.", LineHeight = 26 });
        var notices = assembly.GetManifestResourceNames().Where(name => name.StartsWith("Qaltiq.Notices.", StringComparison.Ordinal)).ToArray();
        if (notices.Length > 0)
        {
            Action(about, L("notices"), "notices", () =>
            {
                var viewer = CreateDialog(L("notices"), 650);
                viewer.Owner = dialog;
                viewer.Height = 520;
                viewer.Content = new TextBox
                {
                    Margin = new Thickness(12), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Text = string.Join(Environment.NewLine + Environment.NewLine, notices.Select(name =>
                    {
                        using var stream = assembly.GetManifestResourceStream(name)!;
                        using var reader = new StreamReader(stream);
                        return reader.ReadToEnd();
                    }))
                };
                viewer.ShowDialog();
            });
        }

        var populating = false;
        var validation = "validAppearance";
        Preferences? Read()
        {
            if (language.SelectedIndex < 0 || theme.SelectedIndex < 0 || radius.SelectedIndex < 0
                || font.SelectedIndex < 0 || angle.SelectedIndex < 0 || precision.SelectedIndex < 0) return null;
            if (!Shortcuts.TryCreate(shortcutFields.Select(field => field.Text).ToArray(), out var bindings))
            {
                validation = "shortcutConflict";
                return null;
            }
            validation = "validAppearance";
            var p = session.Settings with
            {
                Language = languages[language.SelectedIndex], Theme = Themes[theme.SelectedIndex], Accent = accent.Text.Trim(),
                Density = density.SelectedIndex - 1, Radius = radius.SelectedIndex, FontSize = font.SelectedIndex + 12,
                Angle = (AngleUnit)angle.SelectedIndex, Precision = precision.SelectedIndex + 1,
                SaveHistory = history.IsChecked == true, SaveMemory = memory.IsChecked == true,
                Topmost = topmost.IsChecked == true, Compact = compact.IsChecked == true, ReduceMotion = reduceMotion.IsChecked == true,
                ShortcutKeys = bindings == DefaultShortcuts ? null : bindings,
                CanvasColor = canvas.Text.Trim(), Typeface = Typefaces[typeface.SelectedIndex],
                CanvasOpacity = 70 + opacity.SelectedIndex, Blur = blur.IsChecked == true
            };
            return Preferences.Valid(p) ? p : null;
        }

        void Populate(Preferences p)
        {
            populating = true;
            language.SelectedIndex = Array.IndexOf(languages, p.Language);
            theme.SelectedIndex = Array.IndexOf(Themes, p.Theme);
            accent.Text = p.Accent;
            canvas.Text = p.CanvasColor;
            density.SelectedIndex = p.Density + 1;
            radius.SelectedIndex = p.Radius;
            font.SelectedIndex = p.FontSize - 12;
            typeface.SelectedIndex = Array.IndexOf(Typefaces, p.Typeface);
            blur.IsChecked = p.Blur;
            opacity.SelectedIndex = p.CanvasOpacity - 70;
            angle.SelectedIndex = (int)p.Angle;
            precision.SelectedIndex = p.Precision - 1;
            history.IsChecked = p.SaveHistory;
            memory.IsChecked = p.SaveMemory;
            topmost.IsChecked = p.Topmost;
            compact.IsChecked = p.Compact;
            reduceMotion.IsChecked = p.ReduceMotion;
            var gestures = (p.ShortcutKeys ?? DefaultShortcuts).Values();
            for (var i = 0; i < shortcutFields.Length; i++) shortcutFields[i].Text = gestures[i];
            populating = false;
            ApplyTheme(p);
        }

        void Preview()
        {
            if (populating || Read() is not { } p) return;
            ApplyTheme(p);
            dialog.FontSize = p.FontSize;
        }
        foreach (var picker in new[] { theme, density, radius, font, typeface, opacity })
            picker.SelectionChanged += (_, _) => Preview();
        accent.TextChanged += (_, _) => Preview();
        canvas.TextChanged += (_, _) => Preview();
        blur.Checked += (_, _) => Preview();
        blur.Unchecked += (_, _) => Preview();
        Populate(session.Settings);

        Action(footer, L("import"), "import", () =>
            OpenJson(path => Populate(WorkspaceFiles.ImportPreferences(path)), dialog));
        Action(footer, L("export"), "export", () =>
        {
            if (Read() is { } p) SaveDialog("JSON|*.json", "qaltiq-settings", path =>
                WorkspaceFiles.ExportPreferences(path, p), dialog);
            else MessageBox.Show(dialog, L(validation), L("settings"));
        });
        Action(footer, L("reset"), "reset", () => Populate(new Preferences()));
        Action(footer, L("cancel"), "cancel", () => dialog.DialogResult = false).IsCancel = true;
        Action(footer, L("ok"), "ok", () =>
        {
            if (Read() is not { } p)
            {
                MessageBox.Show(dialog, L(validation), L("settings"));
                return;
            }
            if (!p.SaveHistory && session.Settings.SaveHistory && (session.History.Count != 0 || session.ConversionHistory.Count != 0)
                && MessageBox.Show(dialog, L("confirmDisable"), L("history"), MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            ApplyPreferences(p);
            dialog.DialogResult = true;
        }, false).IsDefault = true;

        if (dialog.ShowDialog() != true) ApplyTheme(session.Settings);
    }

    internal void ApplyPreferences(Preferences next)
    {
        var old = session.Settings;
        if (old.SaveHistory && !next.SaveHistory)
        {
            session.ForgetHistory();
            editing = null;
            editingSeed = null;
        }
        session.Settings = next;
        RefreshPreferences();
        if (old.Compact != next.Compact && WindowState == WindowState.Normal)
        {
            Width = Math.Min(next.Compact ? 365 : 650, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
            Height = Math.Min(next.Compact ? 505 : 666, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
        }
        if (old.Precision != next.Precision || old.Angle != next.Angle)
        {
            committed = false;
            PreviewCalculation();
        }
        ScheduleSave();
    }
}
