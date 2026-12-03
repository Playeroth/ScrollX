using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ScrollX;

// The selected app has focus during capture, so the regular window key and pointer events are unavailable.
internal sealed class CaptureStopInput : IDisposable
{
    private const int KeyDown = 0x0100;
    private const int SystemKeyDown = 0x0104;
    private const int Escape = 0x1B;
    private const int RightButtonDown = 0x0204;
    private const int RightButtonUp = 0x0205;
    private const int MouseWheel = 0x020A;

    private readonly nint _target;
    private readonly Action _stop;
    private readonly HookProc _keyboardCallback;
    private readonly HookProc _mouseCallback;
    private readonly nint _keyboardHook;
    private readonly nint _mouseHook;
    private bool _suppressRightRelease;
    internal int ObservedWheelEvents { get; private set; }

    internal CaptureStopInput(nint target, Action stop)
    {
        _target = target;
        _stop = stop;
        _keyboardCallback = OnKeyboard;
        _mouseCallback = OnMouse;

        nint module = GetModuleHandle(null);
        _keyboardHook = SetWindowsHookEx(13, _keyboardCallback, module, 0);
        if (_keyboardHook == 0)
        {
            throw new Win32Exception();
        }

        _mouseHook = SetWindowsHookEx(14, _mouseCallback, module, 0);
        if (_mouseHook == 0)
        {
            Win32Exception error = new();
            UnhookWindowsHookEx(_keyboardHook);
            throw error;
        }
    }

    private nint OnKeyboard(int code, nint message, nint data)
    {
        if (code >= 0 && (message == KeyDown || message == SystemKeyDown) && Marshal.ReadInt32(data) == Escape)
        {
            _stop();
            if (NativeCapture.IsForeground(_target))
            {
                return 1;
            }
        }

        return CallNextHookEx(0, code, message, data);
    }

    private nint OnMouse(int code, nint message, nint data)
    {
        if (code >= 0)
        {
            if (message == MouseWheel && ScrollTrace.Enabled &&
                Marshal.PtrToStructure<MouseHookData>(data).ExtraInfo == ScrollTrace.WheelTag)
            {
                ObservedWheelEvents++;
            }
            else if (message == RightButtonDown)
            {
                _suppressRightRelease = NativeCapture.IsForeground(_target);
                if (_suppressRightRelease)
                {
                    return 1;
                }
            }
            else if (message == RightButtonUp)
            {
                _stop();
                if (_suppressRightRelease)
                {
                    _suppressRightRelease = false;
                    return 1;
                }
            }
        }

        return CallNextHookEx(0, code, message, data);
    }

    public void Dispose()
    {
        UnhookWindowsHookEx(_mouseHook);
        UnhookWindowsHookEx(_keyboardHook);
    }

    private delegate nint HookProc(int code, nint message, nint data);

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseHookData
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public nuint ExtraInfo;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? moduleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SetWindowsHookEx(int type, HookProc callback, nint module, uint threadId);

    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
}
