using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Controls.Shapes;
using SkiaSharp;
using System;
using DrawingPoint = System.Drawing.Point;
using DrawingRectangle = System.Drawing.Rectangle;

namespace ScrollX;

internal sealed class CapturePickerHud : Canvas, IDisposable
{
    private const int PixelCount = 15;
    private const int MagnifierSize = 150;
    private const int Offset = 18;
    private static readonly SolidColorBrush Accent = new(Color.Parse("#09AAFF"));
    private static readonly Size Unconstrained = new(double.PositiveInfinity, double.PositiveInfinity);

    private readonly DrawingRectangle _desktop;
    private readonly SKBitmap _snapshot;
    private readonly WriteableBitmap _sample = new(new PixelSize(PixelCount, PixelCount),
        new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
    private readonly Image _magnifierImage;
    private readonly MagnifierPixelGrid _pixelGrid = new() { AccentBrush = Accent };
    private readonly TextBlock _pointerText = new();
    private readonly TextBlock _selectionText = new();
    private readonly StackPanel _magnifier;
    private readonly Border _selectionInfo;
    private readonly Border? _hint;

    internal CapturePickerHud(DrawingRectangle desktop, SKBitmap snapshot, string? hint = null)
    {
        _desktop = desktop;
        _snapshot = snapshot;
        IsHitTestVisible = false;

        _magnifierImage = new Image { Source = _sample, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapInterpolationMode(_magnifierImage, BitmapInterpolationMode.None);
        RenderOptions.SetEdgeMode(_pixelGrid, EdgeMode.Aliased);

        Grid lens = new()
        {
            Width = MagnifierSize,
            Height = MagnifierSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Clip = new EllipseGeometry(new Rect(0, 0, MagnifierSize, MagnifierSize)),
            Children = { _magnifierImage, _pixelGrid }
        };

        Grid view = new()
        {
            Width = MagnifierSize + 2,
            Height = MagnifierSize + 2,
            Children =
            {
                new Ellipse { Fill = Brushes.White },
                lens,
                new Ellipse
                {
                    Width = MagnifierSize,
                    Height = MagnifierSize,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Stroke = Brushes.Black,
                    StrokeThickness = 1
                }
            }
        };

        _magnifier = new StackPanel
        {
            Spacing = 10,
            IsVisible = false,
            RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative),
            Children = { view, CreateBadge(_pointerText, HorizontalAlignment.Center) }
        };
        _selectionInfo = CreateBadge(_selectionText, HorizontalAlignment.Left);
        _selectionInfo.IsVisible = false;
        _selectionInfo.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative);
        Children.Add(_magnifier);
        Children.Add(_selectionInfo);
        if (hint != null)
        {
            _hint = CreateBadge(new TextBlock { Text = hint }, HorizontalAlignment.Center);
            _hint.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative);
            Children.Add(_hint);
        }
    }

    internal void Update(Window window, DrawingPoint cursor, DrawingRectangle selection)
    {
        UpdateSample(cursor);
        _pointerText.Text = $"X: {cursor.X} Y: {cursor.Y}";
        _magnifier.IsVisible = true;

        Point pointer = ToClient(window, cursor.X, cursor.Y);
        (Rect area, double scale) = GetMonitor(window, cursor.X, cursor.Y);
        if (_hint is { } hint)
        {
            Size hintSize = PositionSize(hint, scale);
            Position(hint, area.Center.X - hintSize.Width / 2, area.Top + 12 * scale,
                area, hintSize, window.RenderScaling);
        }

        Size size = PositionSize(_magnifier, scale);
        double offset = Offset * scale;
        double x = pointer.X + offset;
        double y = pointer.Y + offset;
        if (x + size.Width > area.Right)
        {
            x = pointer.X - size.Width - offset;
        }
        if (y + size.Height > area.Bottom)
        {
            y = pointer.Y - size.Height - offset;
        }
        Position(_magnifier, x, y, area, size, window.RenderScaling);
        _pixelGrid.InvalidateVisual();

        _selectionInfo.IsVisible = selection.Width > 0 && selection.Height > 0;
        if (!_selectionInfo.IsVisible)
        {
            return;
        }

        _selectionText.Text = $"X: {selection.X} Y: {selection.Y} W: {selection.Width} H: {selection.Height}";
        (area, scale) = GetMonitor(window, selection.Left, selection.Bottom - 1);
        size = PositionSize(_selectionInfo, scale);
        Point anchor = ToClient(window, selection.Left, selection.Bottom);
        y = anchor.Y + 8 * scale;
        if (y + size.Height > area.Bottom)
        {
            (area, scale) = GetMonitor(window, selection.Left, selection.Top);
            size = PositionSize(_selectionInfo, scale);
            y = ToClient(window, selection.Left, selection.Top).Y - size.Height;
        }
        Position(_selectionInfo, anchor.X, y, area, size, window.RenderScaling);
    }

    private static Border CreateBadge(TextBlock text, HorizontalAlignment alignment)
    {
        text.FontFamily = new FontFamily("Segoe UI");
        text.FontSize = 12;
        text.FontWeight = FontWeight.SemiBold;
        text.Foreground = new SolidColorBrush(Color.Parse("#D8DADB"));
        text.TextAlignment = TextAlignment.Center;
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#272727")),
            BorderBrush = new SolidColorBrush(Color.Parse("#1F1F1F")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            HorizontalAlignment = alignment,
            Padding = new Thickness(7, 4),
            Child = text
        };
    }

    private unsafe void UpdateSample(DrawingPoint cursor)
    {
        int radius = PixelCount / 2;
        using (ILockedFramebuffer framebuffer = _sample.Lock())
        {
            for (int y = 0; y < PixelCount; y++)
            {
                uint* row = (uint*)((byte*)framebuffer.Address + y * framebuffer.RowBytes);
                int sourceY = Math.Clamp(cursor.Y - _desktop.Top + y - radius, 0, _snapshot.Height - 1);
                for (int x = 0; x < PixelCount; x++)
                {
                    int sourceX = Math.Clamp(cursor.X - _desktop.Left + x - radius, 0, _snapshot.Width - 1);
                    row[x] = (uint)_snapshot.GetPixel(sourceX, sourceY);
                }
            }
        }

        _magnifierImage.InvalidateVisual();
    }

    private static (Rect Area, double Scale) GetMonitor(Window window, int x, int y)
    {
        if (window.Screens.ScreenFromPoint(new PixelPoint(x, y)) is not { } screen)
        {
            return (new Rect(window.ClientSize), 1);
        }

        PixelRect bounds = screen.Bounds;
        Rect area = new Rect(ToClient(window, bounds.X, bounds.Y), ToClient(window, bounds.Right, bounds.Bottom))
            .Intersect(new Rect(window.ClientSize));
        return (area, screen.Scaling / window.RenderScaling);
    }

    private static Point ToClient(Window window, int x, int y) => window.PointToClient(new PixelPoint(x, y));

    private static Size PositionSize(Control panel, double scale)
    {
        if (panel.RenderTransform is not ScaleTransform transform || transform.ScaleX != scale)
        {
            panel.RenderTransform = new ScaleTransform(scale, scale);
        }
        panel.Measure(Unconstrained);
        return new Size(panel.DesiredSize.Width * scale, panel.DesiredSize.Height * scale);
    }

    private static void Position(Control panel, double x, double y, Rect area, Size size, double scaling)
    {
        double clampedX = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - size.Width));
        double clampedY = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - size.Height));
        SetLeft(panel, Math.Round(clampedX * scaling) / scaling);
        SetTop(panel, Math.Round(clampedY * scaling) / scaling);
    }

    public void Dispose()
    {
        _sample.Dispose();
        _snapshot.Dispose();
    }
}
