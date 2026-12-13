using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using Qaltiq.Core;

namespace Qaltiq.Desktop;

public partial class MainWindow : Window
{
    private readonly string workspace;
    private readonly CalculatorSession session;
    private readonly DispatcherTimer preview = new() { Interval = TimeSpan.FromMilliseconds(110) };
    private readonly DispatcherTimer autosave = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private static readonly Regex RandomCall = new(@"\brand\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LastEntry = new(@"(?:[0-9]+(?:[.,][0-9]*)?|[.,][0-9]+)(?:[Ee][+-]?[0-9]+)?$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Shortcuts DefaultShortcuts = new();
    private bool ready;
    private bool updating;
    private bool backupSafe;
    private bool dirty;
    private bool showSecondary;
    private bool committed;
    private bool suppressExpressionChange;
    private HistoryEntry? editing;
    private uint? editingSeed;
    private string? lastValue;
    private string? repeat;
    private Guid? memoryId;
    private string? panel;
    private Button? storeButton;
    private Button? clearMemoryButton;
    private Button? recallMemoryButton;

    public MainWindow() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Qaltiq", "workspace.json"))
    {
    }

    internal MainWindow(string workspace)
    {
        this.workspace = workspace;
        session = new(LoadWorkspace(workspace, out var recovery));
        backupSafe = recovery is null;
        InitializeComponent();
        Loaded += (_, _) => { if (recovery is not null) Notify(recovery); };
        preview.Tick += (_, _) => { preview.Stop(); PreviewCalculation(); };
        autosave.Tick += (_, _) => { autosave.Stop(); Save(); };
        SystemEvents.UserPreferenceChanged += SystemPreferencesChanged;
        SystemParameters.StaticPropertyChanged += AccessibilityChanged;
    }

    private static WorkspaceData LoadWorkspace(string workspace, out string? recovery)
    {
        var data = WorkspaceFiles.Load(workspace, out recovery);
        var pendingReset = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(workspace))!, "reset-preferences");
        if (!File.Exists(pendingReset) || recovery == "recoveryFailed") return data;

        try
        {
            var reset = data with { Settings = new Preferences() };
            WorkspaceFiles.Save(workspace, reset, refreshBackup: false);
            WorkspaceFiles.Save(workspace + ".bak", reset, refreshBackup: false);
            File.Delete(pendingReset);
            return reset;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            recovery = "settingsResetFailed";
            return WorkspaceFiles.Load(workspace, out _);
        }
    }

    private string L(string key) => Strings.Get(session.Settings.Language, key);
    private void WindowLoaded(object sender, RoutedEventArgs e)
    {
        if (ready) return;
        ready = true;
        AnglePicker.ItemsSource = Enum.GetNames<AngleUnit>().Select(a => a.ToUpperInvariant()).ToArray();
        HistoryList.ItemTemplate = HistoryTemplate();
        RestoreGeometry();
        RefreshPreferences();
        Expression.Focus();
    }

    private void RefreshPreferences()
    {
        updating = true;
        try
        {
            var p = session.Settings;
            Topmost = p.Topmost;
            FontSize = p.FontSize;
            ApplyTheme(p);
            Language = XmlLanguage.GetLanguage(p.Language == "fr" ? "fr-FR" : "en-US");
            ModePicker.ItemsSource = Enum.GetNames<CalculatorMode>().Select(m => L(m.ToLowerInvariant())).ToArray();
            ModePicker.SelectedIndex = (int)p.Mode;
            AnglePicker.SelectedIndex = (int)p.Angle;
            FilterPicker.ItemsSource = new[] { L("all"), L("favorites"), L("pinned"), L("standard"), L("scientific"), L("combined") };
            FilterPicker.SelectedIndex = 0;
            SortPicker.ItemsSource = new[] { L("newest"), L("oldest") };
            SortPicker.SelectedIndex = 0;
            NameControl(CloseButton, "close"); NameControl(MinButton, "min"); NameControl(MaxButton, "max");
            NameControl(SettingsButton, "settings"); NameControl(MemoryButton, "memory"); NameControl(HistoryButton, "history");
            NameControl(Expression, "expression"); NameControl(Result, "result"); NameControl(Search, "search");
            NameControl(AnglePicker, "angles"); NameControl(Secondary, "second");
            NameControl(ModePicker, "mode"); NameControl(FilterPicker, "filter"); NameControl(SortPicker, "sort");
            NameControl(HistoryList, "history"); NameControl(MemoryList, "memory");
            HistoryHeading.Text = L("history");
            MemoryHeading.Text = L("memory");
            BuildKeys();
            BuildPanelActions();
        }
        finally { updating = false; }
        LayoutPanels();
        RefreshHistory();
        RefreshMemory();
        if (ToolsHost.Visibility == Visibility.Visible) ShowTool(reset: true);
    }

    private void NameControl(FrameworkElement element, string key)
    {
        var name = L(key);
        AutomationProperties.SetName(element, name);
        element.ToolTip = name;
    }

    private void BuildKeys()
    {
        StandardKeys.Children.Clear();
        var keys = new (string Label, string Action)[]
        {
            ("AC", "clear"), ("CE", "entryClear"), ("⌫", "backspace"), ("÷", "÷"),
            ("(", "("), (")", ")"), ("%", "%"), ("×", "×"),
            ("7", "7"), ("8", "8"), ("9", "9"), ("−", "−"),
            ("4", "4"), ("5", "5"), ("6", "6"), ("+", "+"),
            ("1", "1"), ("2", "2"), ("3", "3"), ("±", "sign"),
            ("0", "0"), (session.Settings.Language == "fr" ? "," : ".", session.Settings.Language == "fr" ? "," : "."),
            ("x²", "square"), ("=", "equals"),
            ("√", "sqrt"), ("1/x", "inverse"), ("|x|", "abs"), ("^", "^")
        };
        foreach (var (label, action) in keys)
        {
            var button = Key(label, action);
            if (action == "equals")
            {
                button.SetResourceReference(BackgroundProperty, "AccentFill");
                button.SetResourceReference(ForegroundProperty, "OnAccent");
                button.SetResourceReference(FontSizeProperty, "OperatorKeySize");
                button.FontWeight = FontWeights.SemiBold;
            }
            else if (action is "÷" or "×" or "−" or "+" or "^")
            {
                button.SetResourceReference(ForegroundProperty, "Accent");
                button.SetResourceReference(BackgroundProperty, "OperatorFill");
                button.SetResourceReference(FontSizeProperty, "OperatorKeySize");
            }
            else if (action.Length == 1 && (char.IsAsciiDigit(action[0]) || action is "." or ","))
                button.SetResourceReference(FontSizeProperty, "NumberKeySize");
            else
                button.SetResourceReference(BackgroundProperty, "UtilityFill");
            StandardKeys.Children.Add(button);
        }

        ScienceKeys.Children.Clear();
        Secondary.Content = showSecondary ? "2nd  •" : "2nd";
        var science = showSecondary
            ? new (string, string)[] { ("sinh", "sinh("), ("cosh", "cosh("), ("tanh", "tanh("), ("exp", "exp("),
                ("asinh", "asinh("), ("acosh", "acosh("), ("atanh", "atanh("), ("∛", "cbrt("),
                ("floor", "floor("), ("ceil", "ceil("), ("round", "round("), ("trunc", "trunc("),
                ("c₀", "c0"), ("g₀", "g0"), ("°", "°"), ("E", "E") }
            : new (string, string)[] { ("sin", "sin("), ("cos", "cos("), ("tan", "tan("), ("x!", "!"),
                ("asin", "asin("), ("acos", "acos("), ("atan", "atan("), ("xʸ", "pow("),
                ("ln", "ln("), ("log₁₀", "log10("), ("log", "log("), ("ʸ√x", "root("),
                ("π", "π"), ("e", "e"), ("mod", " mod "), ("a/b", "frac("),
                ("nPr", "npr("), ("nCr", "ncr("), ("rand", "rand()"), (";", ";") };
        foreach (var (label, action) in science) ScienceKeys.Children.Add(Key(label, action));
    }

    private Button Key(string label, string action)
    {
        var key = new Button { Content = label, MinHeight = 29, FontSize = Math.Min(18, FontSize + 1) };
        var name = L(action);
        AutomationProperties.SetName(key, name == action ? label : name);
        if (name != action) key.ToolTip = name;
        key.Click += (_, _) => ProcessKey(action);
        return key;
    }

    private Button Action(Panel target, string label, string key, Action callback, bool plain = true)
    {
        var button = new Button { Content = label };
        if (plain) button.Style = (Style)FindResource("PlainButton");
        NameControl(button, key);
        button.Click += (_, _) => callback();
        target.Children.Add(button);
        return button;
    }

    private void ProcessKey(string action)
    {
        switch (action)
        {
            case "equals": Calculate(); break;
            case "clear": Clear(); break;
            case "backspace": Backspace(); break;
            case "entryClear": ClearEntry(); break;
            case "sign": Wrap("−(", ")"); break;
            case "square": Wrap("(", ")²"); break;
            case "sqrt": Wrap("sqrt(", ")"); break;
            case "inverse": Wrap("inv(", ")"); break;
            case "abs": Wrap("abs(", ")"); break;
            case "÷" or "×" or "−" or "+" or "^" or "%" or "!" or " mod ":
                if (committed && lastValue is not null) SetExpression("(" + lastValue + ")");
                Insert(action);
                break;
            default:
                if (committed) SetExpression("");
                Insert(action);
                break;
        }
        Expression.Focus();
    }

    private void Wrap(string prefix, string suffix)
    {
        if (committed && lastValue is not null) SetExpression(lastValue);
        var selected = Expression.SelectedText;
        if (selected.Length > 0) Insert(prefix + selected + suffix);
        else if (Expression.Text.Trim().Length > 0) SetExpression(prefix + Expression.Text + suffix, resetUndo: false);
        else Insert(prefix);
    }

    private void Insert(string value)
    {
        if (Expression.Text.Length - Expression.SelectionLength + value.Length > Calculator.MaxExpressionLength)
        {
            Notify("limit", true);
            return;
        }
        var caret = Expression.SelectionStart + value.Length;
        Expression.SelectedText = value;
        Expression.Select(caret, 0);
        Expression.Focus();
    }

    private void Backspace()
    {
        if (Expression.SelectionLength == 0 && Expression.CaretIndex > 0)
            Expression.Select(Expression.CaretIndex - 1, 1);
        if (Expression.SelectionLength > 0) Insert("");
    }

    private void ClearEntry()
    {
        if (Expression.SelectionLength == 0)
        {
            var cursor = Expression.CaretIndex;
            var match = LastEntry.Match(Expression.Text[..cursor]);
            if (match.Success) Expression.Select(match.Index, match.Length);
        }
        if (Expression.SelectionLength > 0) Insert("");
        else Backspace();
    }

    private void Clear()
    {
        editing = null;
        editingSeed = null;
        SetExpression("");
        Result.Text = "0";
        lastValue = null;
        Status.Text = "";
    }

    private void SetExpression(string text, bool resetUndo = true)
    {
        if (text.Length > Calculator.MaxExpressionLength) { Notify("limit", true); return; }
        Expression.SelectAll();
        Insert(text);
        if (resetUndo)
        {
            Expression.IsUndoEnabled = false;
            Expression.IsUndoEnabled = true;
        }
    }

    private CalculationSettings Options(uint? seed = null) => new(session.Settings.Angle, session.Settings.Precision, seed);

    private void ExpressionChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready || suppressExpressionChange) return;
        committed = false;
        repeat = null;
        lastValue = null;
        preview.Stop();
        preview.Start();
    }

    private void ExpressionTextInput(object sender, TextCompositionEventArgs e)
    {
        if (!committed || Expression.SelectionLength != 0 || Expression.CaretIndex != Expression.Text.Length
            || e.Text.Length != 1 || lastValue is not { } value) return;
        var token = e.Text[0];
        if (token is '+' or '-' or '−' or '*' or '×' or '/' or '÷' or '^' or '%' or '!')
            SetExpression("(" + value + ")", resetUndo: false);
        else if (char.IsAsciiLetterOrDigit(token) || token is '.' or ',' or '(' or 'π' or '√')
            SetExpression("", resetUndo: false);
    }

    private void PreviewCalculation()
    {
        if (committed) return;
        if (Expression.Text.Trim().Length == 0)
        {
            Result.Text = "0";
            Status.Text = "";
            return;
        }
        if (RandomCall.IsMatch(Expression.Text))
        {
            Result.Text = "—";
            Notify("randPreview");
            return;
        }
        var outcome = Calculator.Evaluate(Expression.Text, Options());
        Result.Text = outcome.Value ?? "—";
        if (outcome.Success) Notify("preview");
        else
        {
            Status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            Status.Text = L(outcome.Error ?? "syntax");
        }
    }

    private void Calculate()
    {
        preview.Stop();
        var previousRepeat = committed ? repeat : null;
        if (committed && previousRepeat is null) return;
        var expression = previousRepeat is not null && lastValue is not null
            ? "(" + lastValue + ")" + previousRepeat : Expression.Text.Trim();
        if (expression.Length == 0) return;
        var seed = RandomCall.IsMatch(expression)
            ? editingSeed ?? unchecked((uint)Random.Shared.NextInt64(1, 1L << 32)) : (uint?)null;
        var options = Options(seed);
        var outcome = Calculator.Evaluate(expression, options);
        if (!outcome.Success)
        {
            Result.Text = "—";
            Notify(outcome.Error ?? "syntax", true, $" · {L("position")} {outcome.ErrorPosition + 1}");
            return;
        }
        suppressExpressionChange = true;
        try { if (Expression.Text != expression) SetExpression(expression); }
        finally { suppressExpressionChange = false; }
        committed = true;
        repeat = previousRepeat ?? outcome.RepeatSuffix;
        lastValue = outcome.RawValue;
        Result.Text = outcome.Value!;
        Status.Text = "";
        if (session.Record(expression, outcome, options, editing) is null && session.Settings.SaveHistory)
            Notify("historyFull", true);
        editing = null;
        editingSeed = null;
        RefreshHistory();
        ScheduleSave();
    }

    private void Notify(string key, bool error = false, string suffix = "")
    {
        Status.SetResourceReference(TextBlock.ForegroundProperty, error ? "Error" : "Muted");
        Status.Text = L(key) + suffix;
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.None)
        {
            if (e.Key == System.Windows.Input.Key.Escape && session.Settings.Mode <= CalculatorMode.Combined)
            {
                if (panel is { } currentPanel && Side.IsKeyboardFocusWithin) TogglePanel(currentPanel);
                else { Clear(); Expression.Focus(); }
            }
            else if ((Expression.IsKeyboardFocusWithin || Result.IsKeyboardFocusWithin)
                     && e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Return) Calculate();
            else return;
        }
        else if (modifiers is ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))
        {
            var virtualKey = KeyInterop.VirtualKeyFromKey(e.Key);
            var key = virtualKey switch
            {
                >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)virtualKey).ToString(),
                >= 0x71 and <= 0x7B => "F" + (virtualKey - 0x6F),
                0xBC => ",",
                _ => ""
            };
            if (key.Length == 0) return;
            var chord = (modifiers.HasFlag(ModifierKeys.Shift) ? "Ctrl+Shift+" : "Ctrl+") + key;
            var action = Array.IndexOf((session.Settings.ShortcutKeys ?? DefaultShortcuts).Values(), chord);
            switch (action)
            {
                case 0: TogglePanel("history"); break;
                case 1: TogglePanel("memory"); break;
                case 2: ShowSettings(); break;
                case 3:
                    var theme = Array.IndexOf(Themes, session.Settings.Theme);
                    ApplyPreferences(session.Settings with { Theme = Themes[(theme + 1) % Themes.Length] });
                    break;
                case >= 4 and < Shortcuts.Count: ChangeMode((CalculatorMode)(action - 4), true); break;
                default: return;
            }
        }
        else return;
        e.Handled = true;
    }

    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready && !updating && ModePicker.SelectedIndex >= 0)
            ChangeMode((CalculatorMode)ModePicker.SelectedIndex, true);
    }

    private void ChangeMode(CalculatorMode mode, bool fit)
    {
        session.Settings = session.Settings with { Mode = mode };
        updating = true;
        ModePicker.SelectedIndex = (int)mode;
        updating = false;
        if (fit && WindowState == WindowState.Normal && !session.Settings.Compact)
        {
            var minimum = mode == CalculatorMode.Combined ? 650 : mode == CalculatorMode.Scientific ? 540 : MinWidth;
            if (Width < minimum) Width = Math.Min(minimum, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
        }
        LayoutPanels();
        ShowTool();
        if (mode <= CalculatorMode.Combined) Expression.Focus();
        ScheduleSave();
    }

    private void AngleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || updating || AnglePicker.SelectedIndex < 0) return;
        var angle = (AngleUnit)AnglePicker.SelectedIndex;
        session.Settings = session.Settings with { Angle = angle };
        committed = false;
        PreviewCalculation();
        ScheduleSave();
    }

    private void ToggleSecondary(object sender, RoutedEventArgs e)
    {
        showSecondary = !showSecondary;
        BuildKeys();
        Secondary.Focus();
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeWindow(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void WindowResized(object sender, SizeChangedEventArgs e) { if (ready) LayoutPanels(); }
    private void ToggleMemory(object sender, RoutedEventArgs e) => TogglePanel("memory");
    private void ToggleHistory(object sender, RoutedEventArgs e) => TogglePanel("history");

    private void TogglePanel(string name)
    {
        if (session.Settings.Mode > CalculatorMode.Combined) return;
        panel = panel == name ? null : name;
        if (panel is not null && WindowState == WindowState.Normal && Width < 585 && SystemParameters.WorkArea.Width >= 585)
            Width = 585;
        LayoutPanels();
        if (panel is not null && !session.Settings.ReduceMotion && SystemParameters.ClientAreaAnimation)
            Side.BeginAnimation(OpacityProperty, new DoubleAnimation(.84, 1, TimeSpan.FromMilliseconds(100)) { FillBehavior = FillBehavior.Stop });
        if (panel == "history") Search.Focus();
        else if (panel == "memory") MemoryList.Focus();
        else Expression.Focus();
    }

    private void LayoutPanels()
    {
        if (!ready) return;
        var tool = session.Settings.Mode > CalculatorMode.Combined;
        CalculatorBody.Visibility = CalculatorToolbar.Visibility = tool ? Visibility.Collapsed : Visibility.Visible;
        ToolsHost.Visibility = tool ? Visibility.Visible : Visibility.Collapsed;
        var hasPanel = !tool && panel is not null;
        var canDock = ActualWidth >= 555;
        var width = hasPanel && canDock
            ? Math.Clamp(session.Settings.HistoryWidth ?? 250, 220, Math.Max(220, ActualWidth - 345)) : 0;
        SideColumn.Width = new GridLength(width);
        SplitterColumn.Width = new GridLength(width > 0 ? 8 : 0);
        HistorySplitter.Visibility = width > 0 ? Visibility.Visible : Visibility.Collapsed;
        Side.Visibility = hasPanel ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetColumn(Side, canDock ? 2 : 0);
        System.Windows.Controls.Panel.SetZIndex(Side, 2);
        HistoryPanel.Visibility = panel == "history" ? Visibility.Visible : Visibility.Collapsed;
        MemoryPanel.Visibility = panel == "memory" ? Visibility.Visible : Visibility.Collapsed;
        var science = session.Settings.Mode != CalculatorMode.Standard;
        var combined = session.Settings.Mode == CalculatorMode.Combined;
        var horizontal = science && ActualWidth - width >= (combined ? 585 : 510);
        Science.Visibility = science ? Visibility.Visible : Visibility.Collapsed;
        ScienceKeys.Columns = horizontal || ActualWidth - width < 400 ? 4 : 5;
        ScienceColumn.Width = horizontal ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (Pads.RowDefinitions.Count == 0)
        {
            Pads.RowDefinitions.Add(new RowDefinition());
            Pads.RowDefinitions.Add(new RowDefinition());
        }
        Pads.RowDefinitions[0].Height = science && !horizontal ? GridLength.Auto : new GridLength(0);
        Pads.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(Science, horizontal && combined ? 0 : 1);
        Grid.SetColumn(StandardKeys, horizontal && !combined ? 0 : 1);
        Grid.SetRow(Science, horizontal ? 1 : 0);
        Grid.SetRow(StandardKeys, 1);
        AnglePicker.Visibility = science ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PanelResized(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        session.Settings = session.Settings with { HistoryWidth = Math.Clamp(Side.ActualWidth, 220, 800) };
        LayoutPanels();
        ScheduleSave();
    }

    private void RestoreGeometry()
    {
        var p = session.Settings;
        Width = Math.Clamp(p.Width ?? (p.Compact ? 350 : 440), MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
        Height = Math.Clamp(p.Height ?? (p.Compact ? 510 : 640), MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
        if (p.Left is not { } x || p.Top is not { } y) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var point = new MonitorPoint((int)Math.Round((x + 45) * dpi.DpiScaleX), (int)Math.Round((y + 22) * dpi.DpiScaleY));
        if (MonitorFromPoint(point, 0) == IntPtr.Zero) return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = x;
        Top = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct MonitorPoint(int x, int y)
    {
        public readonly int X = x;
        public readonly int Y = y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(MonitorPoint point, uint flags);

    private void ScheduleSave()
    {
        dirty = true;
        autosave.Stop();
        autosave.Start();
    }

    private bool Save()
    {
        if (!dirty) return true;
        try
        {
            WorkspaceFiles.Save(workspace, session.Snapshot(), backupSafe);
            backupSafe = true;
            dirty = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Notify("saveError", true);
            return false;
        }
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (!ready) return;
        var bounds = RestoreBounds;
        var geometry = session.Settings with
        {
            Left = Math.Clamp(bounds.Left, -32000, 32000), Top = Math.Clamp(bounds.Top, -32000, 32000),
            Width = Math.Clamp(bounds.Width, MinWidth, 8000), Height = Math.Clamp(bounds.Height, MinHeight, 8000)
        };
        if (backupSafe || dirty)
        {
            if (geometry != session.Settings) { session.Settings = geometry; dirty = true; }
            if (!Save()) { e.Cancel = true; return; }
        }
        preview.Stop();
        autosave.Stop();
        SystemEvents.UserPreferenceChanged -= SystemPreferencesChanged;
        SystemParameters.StaticPropertyChanged -= AccessibilityChanged;
    }
}
