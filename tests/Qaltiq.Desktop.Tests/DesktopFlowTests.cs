using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Qaltiq.Core;

namespace Qaltiq.Desktop.Tests;

public sealed class DesktopFlowTests
{
    [Fact]
    public void OpensWindowAndExercisesCalculatorControlsAndModes()
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { Exercise(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(45)), "The WPF test did not finish.");
        failure?.Throw();
    }

    private static void Exercise()
    {
        var path = Directory.CreateTempSubdirectory("qaltiq-wpf-").FullName;
        var workspace = Path.Combine(path, "workspace.json");
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var window = new MainWindow(workspace) { ShowActivated = false };
        try
        {
            window.Show();
            Pump(window);
            var minimize = Find<Button>(window, "MinButton");
            var maximize = Find<Button>(window, "MaxButton");
            var close = Find<Button>(window, "CloseButton");
            var left = minimize.TranslatePoint(new Point(), window).X;
            Assert.True(left > window.ActualWidth / 2);
            Assert.True(maximize.TranslatePoint(new Point(), window).X > left);
            Assert.True(close.TranslatePoint(new Point(), window).X > maximize.TranslatePoint(new Point(), window).X);
            Click(maximize);
            Assert.Equal(WindowState.Maximized, window.WindowState);
            Click(maximize);
            Assert.Equal(WindowState.Normal, window.WindowState);
            Click(minimize);
            Assert.Equal(WindowState.Minimized, window.WindowState);
            window.WindowState = WindowState.Normal;
            Pump(window);
            var expression = Find<TextBox>(window, "Expression");
            var result = Find<TextBox>(window, "Result");
            var mode = Find<ComboBox>(window, "ModePicker");
            var equals = Find<UniformGrid>(window, "StandardKeys").Children.OfType<Button>()
                .Single(b => Equals(b.Content, "="));
            expression.Text = "200+10%";
            Click(equals);
            Assert.Equal("220", result.Text);
            Click(equals);
            Assert.Equal("240", result.Text);
            Click(Find<Button>(window, "HistoryButton"));
            var history = Find<ListBox>(window, "HistoryList");
            Assert.Equal(2, history.Items.Count);
            history.SelectedIndex = 0;
            Click((Button)Find<WrapPanel>(window, "HistoryActions").Children[1]);
            expression.Text = "7×8";
            Click(equals);
            Assert.Equal("56", result.Text);
            Assert.Equal(2, history.Items.Count);
            Click(Find<Button>(window, "HistoryButton"));

            Click(Find<StackPanel>(window, "MemoryBar").Children.OfType<Button>().Single(b => Equals(b.Content, "MS")));
            Click(Find<Button>(window, "MemoryButton"));
            Assert.Single(Find<ListBox>(window, "MemoryList").Items);
            Click(Find<Button>(window, "MemoryButton"));

            window.ApplyPreferences(new Preferences(Theme: "dark", Language: "en", Mode: CalculatorMode.Standard, ReduceMotion: true));
            window.Width = 430;
            window.Height = 640;
            Pump(window);
            Capture(window, "standard-en-dark", 96);
            window.ApplyPreferences(new Preferences(Theme: "glass", Language: "en", Mode: CalculatorMode.Standard, ReduceMotion: true));
            Pump(window);
            Assert.Equal("56", result.Text);
            Assert.True(result.FontSize >= 50);
            Capture(window, "standard-en-glass", 96);
            window.ApplyPreferences(new Preferences(Theme: "glass", Language: "en", Mode: CalculatorMode.Standard, ReduceMotion: true, Blur: false));
            window.Width = window.MinWidth;
            Pump(window);
            Capture(window, "standard-en-glass-opaque-compact", 144);
            window.Width = 770;
            window.Height = 660;
            mode.SelectedIndex = (int)CalculatorMode.Combined;
            Pump(window);
            Assert.Equal("7×8", expression.Text);
            Assert.Equal("56", result.Text);
            Assert.True(Find<ColumnDefinition>(window, "ScienceColumn").ActualWidth > 200);
            Capture(window, "combined-en-glass", 96);

            mode.SelectedIndex = (int)CalculatorMode.Programmer;
            Pump(window);
            var toolHost = Find<ContentControl>(window, "ToolsHost");
            Assert.True(toolHost.IsVisible);
            var value = Visuals<TextBox>(toolHost).Single(t => AutomationProperties.GetName(t) == "Value");
            value.Text = "255";
            Assert.Equal("FF", Visuals<TextBox>(toolHost).Single(t => AutomationProperties.GetName(t) == "HEX").Text);
            Pump(window);
            Capture(window, "programmer", 96);

            mode.SelectedIndex = (int)CalculatorMode.Graph;
            Pump(window);
            var graphSource = Visuals<TextBox>(toolHost).Single(t => !t.IsReadOnly);
            graphSource.Text = "x^2-2\nsin(x)";
            Pump(window, TimeSpan.FromMilliseconds(500));
            Capture(window, "graph", 96);

            mode.SelectedIndex = (int)CalculatorMode.Converter;
            Pump(window);
            Assert.Contains("cm", Visuals<TextBox>(toolHost).Single(t => AutomationProperties.GetName(t) == "Result").Text);
            Capture(window, "converter", 96);

            mode.SelectedIndex = (int)CalculatorMode.Dates;
            Pump(window);
            Assert.Contains("0 total days", Visuals<TextBox>(toolHost).Single(t => AutomationProperties.GetName(t) == "Result").Text);
            Capture(window, "dates", 96);

            foreach (var theme in new[] { "system", "light", "dark", "graphite", "midnight", "ocean", "glass", "custom" })
            {
                window.ApplyPreferences(new Preferences(Theme: theme, Language: "fr", Mode: CalculatorMode.Scientific, ReduceMotion: true));
                Pump(window);
                Assert.Equal("Scientifique", mode.SelectedItem);
                Assert.True(Find<DockPanel>(window, "Science").IsVisible);
                Assert.Equal("56", result.Text);
                Capture(window, "scientific-fr-" + theme, theme is "light" or "custom" ? 192 : 96);
            }
            Click(close);
            Assert.False(window.IsVisible);
            var restored = WorkspaceFiles.Load(workspace, out var warning);
            Assert.Null(warning);
            Assert.Single(restored.Memory);
            Assert.Contains(restored.History, entry => entry.Expression == "7×8" && entry.Result == "56");
            var pendingReset = Path.Combine(path, "reset-preferences");
            File.WriteAllText(pendingReset, "reset");
            var afterUpdate = new MainWindow(workspace);
            try
            {
                var reset = WorkspaceFiles.Load(workspace, out warning);
                Assert.Null(warning);
                Assert.Equal(new Preferences(), reset.Settings);
                Assert.Equal(restored.History.ToArray(), reset.History.ToArray());
                Assert.Equal(restored.Memory.ToArray(), reset.Memory.ToArray());
                Assert.False(File.Exists(pendingReset));
            }
            finally { afterUpdate.Close(); }
        }
        finally
        {
            if (window.IsVisible) window.Close();
            app.Shutdown();
            Directory.Delete(path, true);
        }
    }

    private static void Click(Button button)
    {
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static T Find<T>(MainWindow window, string name) where T : class => Assert.IsType<T>(window.FindName(name));

    private static IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            foreach (var descendant in Visuals<T>(VisualTreeHelper.GetChild(root, index))) yield return descendant;
        }
    }

    private static void Pump(Window window, TimeSpan? wait = null)
    {
        var turn = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = wait ?? TimeSpan.FromMilliseconds(15) };
        timer.Tick += (_, _) => { timer.Stop(); turn.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(turn);
        window.UpdateLayout();
    }

    private static void Capture(MainWindow window, string name, int dpi)
    {
        var directory = Environment.GetEnvironmentVariable("QALTIQ_TEST_SCREENSHOTS");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * dpi / 96),
            (int)Math.Ceiling(window.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        image.Render((Visual)window.Content);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(Path.Combine(directory, name + ".png"));
        png.Save(output);
    }
}
