using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace ScrollX;

internal sealed class CapturePicker : Window
{
    internal readonly record struct Selection(nint Window, Rectangle Bounds, Point Cursor);

    private readonly TaskCompletionSource<Selection?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Rectangle _desktop = NativeCapture.DesktopBounds;
    private readonly List<(nint Handle, Rectangle Bounds)> _windows = NativeCapture.GetWindows();
    private readonly SelectionSurface _surface = new();
    private readonly CapturePickerHud _hud;
    private Point? _start;
    private Selection? _selection;

    private CapturePicker()
    {
        Title = Localization.Strings.ScrollingCaptureWindow_Title;
        WindowDecorations = WindowDecorations.None;
        ShowInTaskbar = false;
        CanResize = false;
        Topmost = true;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Cursor = new Cursor(StandardCursorType.Cross);
        Position = new PixelPoint(_desktop.X, _desktop.Y);
        Width = _desktop.Width;
        Height = _desktop.Height;
        _hud = new CapturePickerHud(_desktop, NativeCapture.Capture(_desktop));
        Content = new Grid { Children = { _surface, _hud } };

        Opened += (_, _) =>
        {
            if (TryGetPlatformHandle() is { } handle)
            {
                NativeCapture.PositionWindow(handle.Handle, _desktop);
            }

            if (NativeCapture.TryGetCursor(out Point cursor))
            {
                UpdateSelectionVisuals(cursor);
            }
        };

        Closed += (_, _) => _completion.TrySetResult(_selection);
    }

    internal static async Task<Selection?> SelectAsync(CancellationToken cancellationToken)
    {
        CapturePicker picker = new();
        using CapturePickerHud hud = picker._hud;
        picker.Show();
        using CancellationTokenRegistration registration = cancellationToken.Register(picker.Close);
        return await picker._completion.Task;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }

        base.OnKeyDown(e);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        PointerPoint pointer = e.GetCurrentPoint(_surface);

        if (pointer.Properties.IsRightButtonPressed)
        {
            Close();
        }
        else if (pointer.Properties.IsLeftButtonPressed)
        {
            _start = ScreenPoint(pointer.Position);
            e.Pointer.Capture(_surface);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _start = null;
        base.OnPointerCaptureLost(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        UpdateSelectionVisuals(ScreenPoint(e.GetPosition(_surface)));
    }

    private void UpdateSelectionVisuals(Point point)
    {
        Rectangle bounds = DragBounds(point);
        bool dragging = !bounds.IsEmpty;
        if (!dragging)
        {
            bounds = FindWindow(point).Bounds;
        }

        _surface.Highlight = bounds.IsEmpty
            ? default
            : new Rect(this.PointToClient(new PixelPoint(bounds.Left, bounds.Top)),
                this.PointToClient(new PixelPoint(bounds.Right, bounds.Bottom)));
        _surface.ShowCenterCrosshair = dragging;
        _surface.InvalidateVisual();
        _hud.Update(this, point, bounds);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_start is not Point start || e.InitialPressMouseButton != MouseButton.Left)
        {
            return;
        }

        Point point = ScreenPoint(e.GetPosition(_surface));
        (nint handle, Rectangle windowBounds) = FindWindow(start);
        Rectangle bounds = DragBounds(point);

        if (handle != 0)
        {
            // Use the center of a drag for window-message targeting. Mouse-wheel capture follows the real pointer.
            bool isDrag = !bounds.IsEmpty;
            bounds = isDrag ? Rectangle.Intersect(bounds, windowBounds) : windowBounds;
            if (bounds.Width > 0 && bounds.Height > 0)
            {
                Point cursor = isDrag ? new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2) : start;
                _selection = new Selection(handle, bounds, cursor);
                NativeCapture.Activate(handle);
            }
        }

        _start = null;
        e.Pointer.Capture(null);
        Close();
    }

    private Point ScreenPoint(Avalonia.Point point)
    {
        PixelPoint screen = _surface.PointToScreen(point);
        return new Point(screen.X, screen.Y);
    }

    private (nint Handle, Rectangle Bounds) FindWindow(Point point) =>
        _windows.Find(window => window.Bounds.Contains(point));

    private Rectangle DragBounds(Point point)
    {
        if (_start is not Point start || Math.Abs(start.X - point.X) < 5 || Math.Abs(start.Y - point.Y) < 5)
        {
            return Rectangle.Empty;
        }

        return Rectangle.FromLTRB(Math.Min(start.X, point.X), Math.Min(start.Y, point.Y),
            Math.Max(start.X, point.X), Math.Max(start.Y, point.Y));
    }

    private sealed class SelectionSurface : Control
    {
        private static readonly IBrush Scrim = new SolidColorBrush(Color.FromArgb(51, 0, 0, 0));
        private static readonly IBrush Selected = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#09AAFF"));
        private static readonly IBrush DashHalo = new SolidColorBrush(Color.FromArgb(230, 0, 0, 0));
        private static readonly DashStyle Dashes = new([5, 5], 0);

        internal Rect Highlight { get; set; }
        internal bool ShowCenterCrosshair { get; set; }

        public override void Render(DrawingContext context)
        {
            Rect area = new(Bounds.Size);
            Rect bounds = Highlight.Intersect(area);
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                context.FillRectangle(Scrim, area);
                return;
            }

            context.FillRectangle(Scrim, new Rect(0, 0, area.Width, bounds.Top));
            context.FillRectangle(Scrim, new Rect(0, bounds.Bottom, area.Width, area.Height - bounds.Bottom));
            context.FillRectangle(Scrim, new Rect(0, bounds.Top, bounds.Left, bounds.Height));
            context.FillRectangle(Scrim, new Rect(bounds.Right, bounds.Top, area.Width - bounds.Right, bounds.Height));
            context.FillRectangle(Selected, bounds);

            // ShareX's marching-ants treatment: one accent pixel under a dark 5/5 dash.
            double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            double pixel = 1 / scale;
            Rect outline = new(bounds.X + pixel / 2, bounds.Y + pixel / 2,
                Math.Max(0, bounds.Width - pixel), Math.Max(0, bounds.Height - pixel));
            context.DrawRectangle(null, new Pen(Accent, pixel), outline);
            Pen halo = new(DashHalo, pixel, Dashes);
            context.DrawLine(halo, outline.TopLeft, outline.TopRight);
            context.DrawLine(halo, outline.TopLeft, outline.BottomLeft);
            context.DrawLine(halo, outline.TopRight, outline.BottomRight);
            context.DrawLine(halo, outline.BottomLeft, outline.BottomRight);

            if (ShowCenterCrosshair)
            {
                double x = Math.Floor(bounds.Center.X * scale) / scale;
                double y = Math.Floor(bounds.Center.Y * scale) / scale;
                DrawCenterCross(context, Brushes.Black, x - pixel, y - pixel, pixel);
                DrawCenterCross(context, Accent, x, y, pixel);
            }
        }

        private static void DrawCenterCross(DrawingContext context, IBrush brush, double x, double y, double pixel)
        {
            context.FillRectangle(brush, new Rect(x - 10 * pixel, y, 21 * pixel, pixel));
            context.FillRectangle(brush, new Rect(x, y - 10 * pixel, pixel, 21 * pixel));
        }
    }
}
