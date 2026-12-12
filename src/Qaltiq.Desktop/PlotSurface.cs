using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Qaltiq.Desktop;

internal sealed class PlotSurface : FrameworkElement
{
    internal sealed record Curve(Brush Brush, IReadOnlyList<Core.PlotPoint?> Points);
    private IReadOnlyList<Curve> curves = [];
    private Point? drag;
    private double centerX;
    private double centerY;
    private double span = 20;
    private double VerticalSpan => span * Math.Max(1, ActualHeight) / Math.Max(1, ActualWidth);
    internal double Left => centerX - span / 2;
    internal double Right => centerX + span / 2;
    internal double HeightInUnits => VerticalSpan;
    internal event Action? ViewChanged;
    internal event Action<double, double>? CoordinateChanged;

    internal PlotSurface()
    {
        Focusable = true;
        MinHeight = 235;
        Height = 315;
        SizeChanged += (_, _) => { InvalidateVisual(); ViewChanged?.Invoke(); };
    }

    internal void Update(IReadOnlyList<Curve> plots)
    {
        curves = plots;
        InvalidateVisual();
    }

    internal void Reset()
    {
        centerX = centerY = 0;
        span = 20;
        Changed();
    }

    internal void Zoom(double factor, Point? at = null)
    {
        var anchor = at ?? new Point(ActualWidth / 2, ActualHeight / 2);
        var before = FromPixel(anchor);
        span = Math.Clamp(span * factor, 1e-5, 1e6);
        var after = FromPixel(anchor);
        centerX += before.X - after.X;
        centerY += before.Y - after.Y;
        Changed();
    }

    private Point FromPixel(Point p) => new(Left + p.X / Math.Max(1, ActualWidth) * span,
        centerY + VerticalSpan / 2 - p.Y / Math.Max(1, ActualHeight) * VerticalSpan);

    private Point ToPixel(double x, double y) => new((x - Left) * ActualWidth / span,
        Math.Clamp((centerY + VerticalSpan / 2 - y) * ActualHeight / VerticalSpan, -4 * ActualHeight, 5 * ActualHeight));

    private void Changed()
    {
        InvalidateVisual();
        ViewChanged?.Invoke();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var bounds = new Rect(RenderSize);
        dc.DrawRectangle((Brush)FindResource("Surface"), null, bounds);
        dc.PushClip(new RectangleGeometry(bounds));
        var grid = new Pen((Brush)FindResource("Line"), 1);
        var axis = new Pen((Brush)FindResource("Muted"), 1);
        var labels = (Brush)FindResource("Muted");
        var target = span / Math.Max(2, ActualWidth / 77);
        var scale = Math.Pow(10, Math.Floor(Math.Log10(target)));
        var step = (target / scale < 2 ? 2 : target / scale < 5 ? 5 : 10) * scale;
        var top = centerY + VerticalSpan / 2;
        var bottom = centerY - VerticalSpan / 2;

        for (var x = Math.Ceiling(Left / step) * step; x <= Right; x += step)
        {
            var px = ToPixel(x, 0).X;
            dc.DrawLine(grid, new Point(px, 0), new Point(px, ActualHeight));
            if (Math.Abs(x / step) > 1e-8) Label(dc, x, new Point(px + 3, ActualHeight - 17), labels);
        }
        for (var y = Math.Ceiling(bottom / step) * step; y <= top; y += step)
        {
            var py = ToPixel(0, y).Y;
            dc.DrawLine(grid, new Point(0, py), new Point(ActualWidth, py));
            if (Math.Abs(y / step) > 1e-8) Label(dc, y, new Point(4, py + 1), labels);
        }
        var zero = ToPixel(0, 0);
        if (zero.X >= 0 && zero.X <= ActualWidth) dc.DrawLine(axis, new Point(zero.X, 0), new Point(zero.X, ActualHeight));
        if (zero.Y >= 0 && zero.Y <= ActualHeight) dc.DrawLine(axis, new Point(0, zero.Y), new Point(ActualWidth, zero.Y));

        foreach (var curve in curves)
        {
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                var open = false;
                foreach (var sample in curve.Points)
                {
                    if (sample is not { } point) { open = false; continue; }
                    var pixel = ToPixel(point.X, point.Y);
                    if (open) context.LineTo(pixel, true, false);
                    else context.BeginFigure(pixel, false, false);
                    open = true;
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, new Pen(curve.Brush, 2), geometry);
        }
        if (IsKeyboardFocused) dc.DrawRectangle(null, new Pen((Brush)FindResource("Accent"), 2), bounds);
        dc.Pop();
    }

    private void Label(DrawingContext dc, double value, Point point, Brush brush)
    {
        var text = new FormattedText(value.ToString("G5", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, point);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Zoom(e.Delta > 0 ? .8 : 1.25, e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        if (CaptureMouse()) drag = e.GetPosition(this);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnLostMouseCapture(MouseEventArgs e) => drag = null;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var point = e.GetPosition(this);
        if (drag is { } previous)
        {
            var delta = point - previous;
            centerX = Math.Clamp(centerX - delta.X * span / Math.Max(1, ActualWidth), -1e8, 1e8);
            centerY = Math.Clamp(centerY + delta.Y * VerticalSpan / Math.Max(1, ActualHeight), -1e8, 1e8);
            drag = point;
            Changed();
        }
        var location = FromPixel(point);
        CoordinateChanged?.Invoke(location.X, location.Y);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left: centerX = Math.Max(-1e8, centerX - span / 12); Changed(); break;
            case Key.Right: centerX = Math.Min(1e8, centerX + span / 12); Changed(); break;
            case Key.Up: centerY = Math.Min(1e8, centerY + VerticalSpan / 12); Changed(); break;
            case Key.Down: centerY = Math.Max(-1e8, centerY - VerticalSpan / 12); Changed(); break;
            case Key.Add: case Key.OemPlus: Zoom(.8); break;
            case Key.Subtract: case Key.OemMinus: Zoom(1.25); break;
            case Key.Home: Reset(); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
}
