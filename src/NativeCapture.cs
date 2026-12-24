using SkiaSharp;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace ScrollX;

// Win32 uses physical desktop coordinates, including negative coordinates on secondary monitors.
internal static class NativeCapture
{
    private const uint CopyLayeredWindows = 0x40CC0020;

    internal static Rectangle DesktopBounds => new(GetSystemMetrics(76), GetSystemMetrics(77),
        GetSystemMetrics(78), GetSystemMetrics(79));

    internal static List<(nint Handle, Rectangle Bounds)> GetWindows()
    {
        List<(nint, Rectangle)> windows = new();
        EnumWindows((handle, _) =>
        {
            if (IsWindowVisible(handle) && !IsIconic(handle) && handle != GetShellWindow() &&
                DwmGetWindowAttribute(handle, 14, out int cloaked, sizeof(int)) >= 0 && cloaked == 0 &&
                GetWindowRect(handle, out NativeRect rect))
            {
                Rectangle bounds = Rectangle.Intersect(DesktopBounds, rect.ToRectangle());
                if (bounds.Width > 0 && bounds.Height > 0)
                {
                    windows.Add((handle, bounds));
                }
            }

            return true;
        }, 0);

        return windows;
    }

    internal static nint WindowAt(Point point, nint root)
    {
        nint window = WindowFromPoint(point);
        return window != 0 && GetAncestor(window, 2) == root ? window : root;
    }

    internal static void PositionWindow(nint handle, Rectangle bounds) =>
        SetWindowPos(handle, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x0014);

    internal static bool TryGetCursor(out Point point) => GetCursorPos(out point);
    internal static void Activate(nint window) => SetForegroundWindow(window);
    internal static bool IsForeground(nint window) => GetForegroundWindow() == window;
    internal static bool Exists(nint window) => IsWindow(window);
    internal static bool IsPointOver(nint window, Point point) => GetAncestor(WindowFromPoint(point), 2) == window;
    internal static uint GetProcessId(nint window)
    {
        GetWindowThreadProcessId(window, out uint processId);
        return processId;
    }

    internal static bool? IsAtScrollBottom(nint window)
    {
        ScrollInfo info = new() { Size = (uint)Marshal.SizeOf<ScrollInfo>(), Mask = 0x0007 };
        if (!GetScrollInfo(window, 1, ref info))
        {
            return null;
        }

        long lastPosition = info.Maximum - Math.Max(0L, (long)info.Page - 1);
        return lastPosition > info.Minimum ? info.Position >= lastPosition : null;
    }

    internal const int WheelDelta = 120;
    // The delta in WM_MOUSEWHEEL is a signed 16-bit value.
    internal const int MaxWheelSteps = -short.MinValue / WheelDelta;

    internal static bool SendScroll(nint window, int command) =>
        SendMessageTimeout(window, 0x0115, command, 0, 0x0002, 200, out _) != 0;

    internal static void SendWheel(int delta) =>
        mouse_event(0x0800, 0, 0, unchecked((uint)delta), ScrollTrace.Enabled ? ScrollTrace.WheelTag : 0);

    internal static bool SendWheelToWindow(nint root, Point point, int delta)
    {
        nint target = WindowFromPoint(point);
        if (target == 0 || GetAncestor(target, 2) != root || !IsForeground(root))
        {
            return false;
        }

        // WM_MOUSEWHEEL uses signed screen coordinates, including on monitors left of the primary.
        uint wheel = (uint)(ushort)delta << 16;
        uint coordinates = ((uint)(ushort)point.Y << 16) | (ushort)point.X;
        return PostMessage(target, 0x020A, (nuint)wheel, (nint)coordinates);
    }

    internal static bool SendWheelToPoint(nint root, Point point, int delta)
    {
        if (root == 0)
        {
            return false;
        }

        nint target = ChildWindowAt(root, point);
        uint wheel = (uint)(ushort)delta << 16;
        uint coordinates = ((uint)(ushort)point.Y << 16) | (ushort)point.X;
        return PostMessage(target, 0x020A, (nuint)wheel, (nint)coordinates);
    }

    private static nint ChildWindowAt(nint root, Point screenPoint)
    {
        nint current = root;
        while (true)
        {
            Point client = screenPoint;
            if (!ScreenToClient(current, ref client))
            {
                break;
            }

            // CWP_SKIPINVISIBLE | CWP_SKIPDISABLED | CWP_SKIPTRANSPARENT
            nint child = ChildWindowFromPointEx(current, client, 0x0007);
            if (child == 0 || child == current)
            {
                break;
            }

            current = child;
        }

        return current;
    }

    internal static void PressKey(byte key)
    {
        keybd_event(key, 0, 0x0001, 0);
        keybd_event(key, 0, 0x0003, 0);
    }

    internal static SKBitmap CreateBitmap(int width, int height) =>
        new(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));

    // Capture is adapted from ShareX's WindowsImageInterop. GDI supplies BGRA pixels with undefined alpha.
    internal static unsafe SKBitmap Capture(Rectangle bounds)
    {
        nint desktop = GetDC(0);
        if (desktop == 0)
        {
            throw new Win32Exception();
        }

        nint dc = 0, dib = 0, previous = 0;
        try
        {
            dc = CreateCompatibleDC(desktop);
            if (dc == 0)
            {
                throw new Win32Exception();
            }

            BitmapHeader header = new()
            {
                Size = 40,
                Width = bounds.Width,
                Height = -bounds.Height,
                Planes = 1,
                BitsPerPixel = 32
            };

            dib = CreateDIBSection(dc, ref header, 0, out nint pixels, 0, 0);
            if (dib == 0)
            {
                throw new Win32Exception();
            }

            previous = SelectObject(dc, dib);
            if (previous == 0 || !BitBlt(dc, 0, 0, bounds.Width, bounds.Height, desktop,
                bounds.X, bounds.Y, CopyLayeredWindows))
            {
                throw new Win32Exception();
            }

            GdiFlush();

            SKBitmap bitmap = CreateBitmap(bounds.Width, bounds.Height);
            try
            {
                if (bitmap.GetPixels() == 0)
                {
                    throw new InvalidOperationException("Unable to allocate the captured image.");
                }

                Span<uint> input = new(pixels.ToPointer(), checked(bounds.Width * bounds.Height));
                Span<uint> output = new(bitmap.GetPixels().ToPointer(), input.Length);
                for (int i = 0; i < input.Length; i++)
                {
                    output[i] = input[i] | 0xff000000u;
                }

                bitmap.NotifyPixelsChanged();
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }
        finally
        {
            if (previous != 0) SelectObject(dc, previous);
            if (dib != 0) DeleteObject(dib);
            if (dc != 0) DeleteDC(dc);
            ReleaseDC(0, desktop);
        }
    }

    internal static void MakeClickThrough(nint handle)
    {
        const int extendedStyle = -20;
        const int transparentToolWindow = 0x00A0;
        SetWindowLong(handle, extendedStyle, GetWindowLong(handle, extendedStyle) | transparentToolWindow);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitsPerPixel;
        public uint Compression, ImageSize;
        public int XPixelsPerMeter, YPixelsPerMeter;
        public uint ColorsUsed, ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScrollInfo
    {
        public uint Size, Mask;
        public int Minimum, Maximum;
        public uint Page;
        public int Position, TrackPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;

        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    private delegate bool WindowCallback(nint window, nint parameter);

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern nint ChildWindowFromPointEx(nint parent, Point point, uint flags);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(nint window, ref Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool GetScrollInfo(nint window, int bar, ref ScrollInfo info);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint SendMessageTimeout(nint window, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, nuint extraInfo);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extraInfo);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint window, int index, int value);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateDIBSection(nint dc, ref BitmapHeader header, uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(nint dest, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
