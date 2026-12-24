using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SkiaSharp;
using System;

namespace ScrollX;

internal sealed class CropOverlay : Control
{
    private const double HandleHitRadius = 8;
    private const double HandleVisualSize = 8;
    private const int MinCropSize = 4;

    private static readonly IBrush MaskBrush = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0));
    private static readonly IBrush HitBrush = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
    private static readonly Pen BorderPen = new(new SolidColorBrush(Color.Parse("#09AAFF")), 1.5);
    private static readonly IBrush HandleFill = Brushes.White;
    private static readonly Pen HandlePen = new(new SolidColorBrush(Color.Parse("#09AAFF")), 1);

    private static readonly Cursor CursorNS = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor CursorWE = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor CursorNWSE = new(StandardCursorType.TopLeftCorner);
    private static readonly Cursor CursorNESW = new(StandardCursorType.TopRightCorner);
    private static readonly Cursor CursorMove = new(StandardCursorType.SizeAll);
    private static readonly Cursor CursorCross = new(StandardCursorType.Cross);

    private int _imageWidth;
    private int _imageHeight;
    private double _zoom = 1;
    private SKRectI _selection;
    private DragMode _dragMode;
    private Point _dragStartImage;
    private SKRectI _dragStartRect;

    internal event Action<SKRectI>? SelectionChanged;

    internal SKRectI Selection => _selection;

    internal void Begin(int imageWidth, int imageHeight, double zoom)
    {
        _imageWidth = imageWidth;
        _imageHeight = imageHeight;
        _zoom = zoom > 0 ? zoom : 1;
        _selection = new SKRectI(0, 0, imageWidth, imageHeight);
        _dragMode = DragMode.None;
        IsVisible = true;
        InvalidateVisual();
        SelectionChanged?.Invoke(_selection);
    }

    internal void End()
    {
        _dragMode = DragMode.None;
        Cursor = null;
        IsVisible = false;
    }

    internal void UpdateZoom(double zoom)
    {
        _zoom = zoom > 0 ? zoom : 1;
        if (IsVisible)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (!IsVisible || _imageWidth <= 0 || _imageHeight <= 0)
        {
            return;
        }

        double totalW = _imageWidth * _zoom;
        double totalH = _imageHeight * _zoom;
        double left = _selection.Left * _zoom;
        double top = _selection.Top * _zoom;
        double right = _selection.Right * _zoom;
        double bottom = _selection.Bottom * _zoom;

        // 4-band dark mask outside the active crop rectangle.
        if (top > 0)
        {
            context.FillRectangle(MaskBrush, new Rect(0, 0, totalW, top));
        }

        if (bottom < totalH)
        {
            context.FillRectangle(MaskBrush, new Rect(0, bottom, totalW, totalH - bottom));
        }

        if (left > 0 && bottom > top)
        {
            context.FillRectangle(MaskBrush, new Rect(0, top, left, bottom - top));
        }

        if (right < totalW && bottom > top)
        {
            context.FillRectangle(MaskBrush, new Rect(right, top, totalW - right, bottom - top));
        }

        Rect selRect = new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        context.DrawRectangle(HitBrush, BorderPen, selRect);

        double half = HandleVisualSize / 2;
        double midX = (left + right) / 2;
        double midY = (top + bottom) / 2;
        Point[] handles =
        [
            new(left, top),
            new(midX, top),
            new(right, top),
            new(right, midY),
            new(right, bottom),
            new(midX, bottom),
            new(left, bottom),
            new(left, midY)
        ];

        foreach (Point h in handles)
        {
            context.DrawRectangle(HandleFill, HandlePen, new Rect(h.X - half, h.Y - half, HandleVisualSize, HandleVisualSize));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!IsVisible || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Point pos = e.GetPosition(this);
        _dragMode = HitTest(pos);
        _dragStartImage = ToImagePoint(pos);
        _dragStartRect = _selection;

        if (_dragMode == DragMode.NewRect)
        {
            int x = ClampX((int)Math.Round(_dragStartImage.X));
            int y = ClampY((int)Math.Round(_dragStartImage.Y));
            _selection = new SKRectI(x, y, x, y);
            InvalidateVisual();
        }

        Cursor = CursorForMode(_dragMode);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!IsVisible)
        {
            return;
        }

        Point pos = e.GetPosition(this);
        if (_dragMode == DragMode.None || e.Pointer.Captured != this)
        {
            Cursor = CursorForMode(HitTest(pos));
            return;
        }

        Point img = ToImagePoint(pos);
        int dx = (int)Math.Round(img.X - _dragStartImage.X);
        int dy = (int)Math.Round(img.Y - _dragStartImage.Y);

        SKRectI next = _dragMode switch
        {
            DragMode.Move => MoveRect(_dragStartRect, dx, dy),
            DragMode.Top => _dragStartRect with { Top = ClampTop(_dragStartRect.Top + dy, _dragStartRect.Bottom) },
            DragMode.Bottom => _dragStartRect with { Bottom = ClampBottom(_dragStartRect.Bottom + dy, _dragStartRect.Top) },
            DragMode.Left => _dragStartRect with { Left = ClampLeft(_dragStartRect.Left + dx, _dragStartRect.Right) },
            DragMode.Right => _dragStartRect with { Right = ClampRight(_dragStartRect.Right + dx, _dragStartRect.Left) },
            DragMode.TopLeft => new SKRectI(
                ClampLeft(_dragStartRect.Left + dx, _dragStartRect.Right),
                ClampTop(_dragStartRect.Top + dy, _dragStartRect.Bottom),
                _dragStartRect.Right,
                _dragStartRect.Bottom),
            DragMode.TopRight => new SKRectI(
                _dragStartRect.Left,
                ClampTop(_dragStartRect.Top + dy, _dragStartRect.Bottom),
                ClampRight(_dragStartRect.Right + dx, _dragStartRect.Left),
                _dragStartRect.Bottom),
            DragMode.BottomLeft => new SKRectI(
                ClampLeft(_dragStartRect.Left + dx, _dragStartRect.Right),
                _dragStartRect.Top,
                _dragStartRect.Right,
                ClampBottom(_dragStartRect.Bottom + dy, _dragStartRect.Top)),
            DragMode.BottomRight => new SKRectI(
                _dragStartRect.Left,
                _dragStartRect.Top,
                ClampRight(_dragStartRect.Right + dx, _dragStartRect.Left),
                ClampBottom(_dragStartRect.Bottom + dy, _dragStartRect.Top)),
            DragMode.NewRect => NormalizeRect(
                ClampX((int)Math.Round(_dragStartImage.X)),
                ClampY((int)Math.Round(_dragStartImage.Y)),
                ClampX((int)Math.Round(img.X)),
                ClampY((int)Math.Round(img.Y))),
            _ => _selection
        };

        if (next != _selection)
        {
            _selection = next;
            InvalidateVisual();
            SelectionChanged?.Invoke(_selection);
        }

        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.Pointer.Captured == this)
        {
            e.Pointer.Capture(null);
        }

        FinishDrag();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => FinishDrag();

    private void FinishDrag()
    {
        if (_dragMode == DragMode.NewRect &&
            (_selection.Width < MinCropSize || _selection.Height < MinCropSize))
        {
            _selection = _dragStartRect;
            InvalidateVisual();
            SelectionChanged?.Invoke(_selection);
        }

        _dragMode = DragMode.None;
    }

    private DragMode HitTest(Point pos)
    {
        double left = _selection.Left * _zoom;
        double top = _selection.Top * _zoom;
        double right = _selection.Right * _zoom;
        double bottom = _selection.Bottom * _zoom;

        bool nearLeft = Math.Abs(pos.X - left) <= HandleHitRadius;
        bool nearRight = Math.Abs(pos.X - right) <= HandleHitRadius;
        bool nearTop = Math.Abs(pos.Y - top) <= HandleHitRadius;
        bool nearBottom = Math.Abs(pos.Y - bottom) <= HandleHitRadius;
        bool withinX = pos.X >= left - HandleHitRadius && pos.X <= right + HandleHitRadius;
        bool withinY = pos.Y >= top - HandleHitRadius && pos.Y <= bottom + HandleHitRadius;

        if (nearLeft && nearTop) return DragMode.TopLeft;
        if (nearRight && nearTop) return DragMode.TopRight;
        if (nearLeft && nearBottom) return DragMode.BottomLeft;
        if (nearRight && nearBottom) return DragMode.BottomRight;
        if (nearTop && withinX) return DragMode.Top;
        if (nearBottom && withinX) return DragMode.Bottom;
        if (nearLeft && withinY) return DragMode.Left;
        if (nearRight && withinY) return DragMode.Right;
        if (pos.X > left && pos.X < right && pos.Y > top && pos.Y < bottom) return DragMode.Move;
        return DragMode.NewRect;
    }

    private static Cursor CursorForMode(DragMode mode) => mode switch
    {
        DragMode.Top or DragMode.Bottom => CursorNS,
        DragMode.Left or DragMode.Right => CursorWE,
        DragMode.TopLeft or DragMode.BottomRight => CursorNWSE,
        DragMode.TopRight or DragMode.BottomLeft => CursorNESW,
        DragMode.Move => CursorMove,
        _ => CursorCross
    };

    private Point ToImagePoint(Point pos) => new(pos.X / _zoom, pos.Y / _zoom);

    private int ClampX(int x) => Math.Clamp(x, 0, _imageWidth);
    private int ClampY(int y) => Math.Clamp(y, 0, _imageHeight);
    private int ClampLeft(int left, int right) => Math.Clamp(left, 0, Math.Max(0, right - MinCropSize));
    private int ClampRight(int right, int left) => Math.Clamp(right, Math.Min(_imageWidth, left + MinCropSize), _imageWidth);
    private int ClampTop(int top, int bottom) => Math.Clamp(top, 0, Math.Max(0, bottom - MinCropSize));
    private int ClampBottom(int bottom, int top) => Math.Clamp(bottom, Math.Min(_imageHeight, top + MinCropSize), _imageHeight);

    private SKRectI MoveRect(SKRectI rect, int dx, int dy)
    {
        int w = rect.Width;
        int h = rect.Height;
        int left = Math.Clamp(rect.Left + dx, 0, Math.Max(0, _imageWidth - w));
        int top = Math.Clamp(rect.Top + dy, 0, Math.Max(0, _imageHeight - h));
        return new SKRectI(left, top, left + w, top + h);
    }

    private static SKRectI NormalizeRect(int x1, int y1, int x2, int y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));

    private enum DragMode
    {
        None,
        Move,
        Top,
        Bottom,
        Left,
        Right,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
        NewRect
    }
}
