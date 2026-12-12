using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Qaltiq.Core;

namespace Qaltiq.Desktop;

public partial class MainWindow
{
    private FrameworkElement CreateGraph()
    {
        var body = ToolBody(out var view);
        var source = Field(body, L("graphFunctions"), new TextBox
        {
            AcceptsReturn = true, Text = "", MaxLength = 1536, MinHeight = 51,
            MaxHeight = 110, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        var graph = Field(body, L("plot"), new PlotSurface());
        var coordinate = ToolStatus(body);
        var status = ToolStatus(body);
        var actions = new WrapPanel();
        body.Children.Add(actions);
        var detail = ToolResult(body, L("graphDetail"), 13);
        detail.TextWrapping = TextWrapping.NoWrap;
        detail.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        detail.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        detail.MaxHeight = 180;

        string[] colors = ["#4C9AFF", "#E27839", "#18A881", "#D79B30", "#DC6A65", "#159BB5"];
        var colorKeys = colors.Select((_, index) => $"{L("function")} {index + 1}").ToArray();
        Action(actions, "+", "zoomIn", () => graph.Zoom(.8));
        Action(actions, "−", "zoomOut", () => graph.Zoom(1.25));
        Action(actions, L("resetView"), "resetView", graph.Reset);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(125) };
        CancellationTokenSource? active = null;
        string[] expressions = [];
        var brushCache = colors.Select(MakeBrush).ToArray();

        Action(actions, L("graphColors"), "graphColors", () =>
        {
            var values = Ask("graphColors", colors.Select((color, i) => (colorKeys[i], color, 7, false)).ToArray());
            if (values is null) return;
            if (values.Any(v => v.Length != 7 || v[0] != '#' || v.AsSpan(1).IndexOfAnyExcept("0123456789ABCDEFabcdef") >= 0))
            {
                status.Text = L("validAppearance");
                return;
            }
            colors = values;
            brushCache = colors.Select(MakeBrush).ToArray();
            Schedule();
        });
        Action(actions, "PNG", "savePlot", () => SaveDialog("PNG|*.png", "qaltiq-graph", path =>
        {
            var dpi = VisualTreeHelper.GetDpi(graph);
            var image = new RenderTargetBitmap((int)Math.Ceiling(graph.ActualWidth * dpi.DpiScaleX),
                (int)Math.Ceiling(graph.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            image.Render(graph);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(path);
            encoder.Save(stream);
        }));
        Action(actions, L("valueTable"), "valueTable", () =>
        {
            var x = 0d;
            var count = 11;
            var step = 1d;
            var input = Ask("valueTable", ("x₀", "0", 25, false), ("Δx", "1", 25, false), (L("rows"), "11", 2, false));
            if (input is null) return;
            if (!TryDouble(input[0], out x) || !TryDouble(input[1], out step) || step == 0
                || !int.TryParse(input[2], out count) || count is < 1 or > 50 || !double.IsFinite(x + step * count))
            {
                status.Text = L("syntax");
                return;
            }
            var output = new StringBuilder("x");
            for (var i = 0; i < expressions.Length; i++) output.Append($"\tf{i + 1}(x)");
            for (var i = 0; i < count; i++)
            {
                var sample = x + i * step;
                output.AppendLine().Append(Format(sample));
                foreach (var function in expressions) output.Append('\t').Append(Format(GraphMath.At(function, sample)));
            }
            detail.Text = output.ToString();
        });

        Action(actions, L("points"), "points", async () =>
        {
            if (expressions.Length == 0) return;
            var input = expressions;
            var left = graph.Left;
            var right = graph.Right;
            using var cancellation = new CancellationTokenSource();
            RoutedEventHandler unloaded = (_, _) => cancellation.Cancel();
            view.Unloaded += unloaded;
            status.Text = L("calculating");
            try
            {
                var roots = await Task.Run(() => GraphMath.Find(input, left, right, cancellationToken: cancellation.Token), cancellation.Token);
                if (cancellation.IsCancellationRequested || !ReferenceEquals(input, expressions)) return;
                detail.Text = roots.Count == 0 ? L("noPoints") : string.Join(Environment.NewLine, roots.Take(100).Select(p =>
                    $"f{p.First + 1} ∩ {(p.Second is { } second ? "f" + (second + 1) : "y=0")}   ({Format(p.X)}; {Format(p.Y)})"));
                status.Text = L("numerical");
            }
            catch (OperationCanceledException) { }
            finally { view.Unloaded -= unloaded; }
        });

        string Format(double value) => double.IsFinite(value) ? value.ToString("G8", DisplayCulture) : "—";

        static bool TryDouble(string text, out double value) =>
            double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && double.IsFinite(value);

        void Schedule()
        {
            active?.Cancel();
            timer.Stop();
            if (view.IsLoaded) timer.Start();
        }

        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            var lines = source.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lines.Length > 6 || lines.Any(s => s.Length > 256))
            {
                expressions = [];
                graph.Update([]);
                status.Text = L("limit");
                return;
            }
            var invalid = lines.Select((formula, index) => (Result: Calculator.Evaluate(formula, new(AngleUnit.Rad), variable: 1), index))
                .FirstOrDefault(row => row.Result.Error is "syntax" or "name" or "arguments" or "parenthesis" or "limit");
            if (invalid.Result is { } bad)
            {
                expressions = [];
                graph.Update([]);
                status.Text = $"{L("function")} {invalid.index + 1} · {L(bad.Error!)}";
                return;
            }
            if (!expressions.SequenceEqual(lines)) detail.Clear();
            expressions = lines;
            if (lines.Length == 0) { graph.Update([]); status.Text = ""; return; }
            var left = graph.Left;
            var right = graph.Right;
            var height = graph.HeightInUnits;
            var brushes = brushCache;
            var sampling = new CancellationTokenSource();
            active = sampling;
            try
            {
                var series = await Task.Run(() => lines.Select((formula, index) => new PlotSurface.Curve(brushes[index],
                    GraphMath.Sample(formula, left, right, height, cancellationToken: sampling.Token).Points)).ToArray(), sampling.Token);
                if (sampling.IsCancellationRequested) return;
                graph.Update(series);
                status.Text = "RAD";
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(active, sampling)) active = null;
                sampling.Dispose();
            }
        };
        graph.ViewChanged += Schedule;
        graph.CoordinateChanged += (x, y) => coordinate.Text = $"x {Format(x)}    y {Format(y)}";
        source.TextChanged += (_, _) => Schedule();
        view.Loaded += (_, _) => Schedule();
        view.Unloaded += (_, _) => { timer.Stop(); active?.Cancel(); };
        return view;
    }
}
