using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace ScrollX;

internal sealed unsafe class DiscordScrollEnd(nint window) : IDisposable
{
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromMilliseconds(250);
    private readonly DiscordScrollStability _stability = new();
    private readonly AutoResetEvent _signal = new(false);
    private Thread? _worker;
    private ProbeRequest? _request;
    private Task<Position?>? _pending;
    private int _wheelAttempts;
    private int _generation;
    private int _lastPaneId;
    private long _lastProbe;
    private bool _disposed;

    internal bool HasQuietBottom => _stability.HasQuietBottom;

    internal static DiscordScrollEnd? TryCreate(nint window)
    {
        try
        {
            using Process process = Process.GetProcessById((int)NativeCapture.GetProcessId(window));
            return process.ProcessName is "Discord" or "DiscordPTB" or "DiscordCanary"
                ? new DiscordScrollEnd(window)
                : null;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    internal bool ShouldStop(Point point, bool quietViewport)
    {
        if (_disposed)
        {
            return false;
        }

        _stability.ObserveViewport(quietViewport);
        if (_pending is { IsCompleted: true } completed)
        {
            _pending = null;
            if (completed.IsCompletedSuccessfully && completed.Result is { } sample &&
                sample.Generation == _generation &&
                sample.Bounds.Contains(point))
            {
                if (sample.PaneId != _lastPaneId)
                {
                    _lastPaneId = sample.PaneId;
                    _stability.Reset();
                }

                bool settled = _stability.Observe(sample.Value, sample.WheelAttempts, sample.Timestamp);
                ScrollTrace.Write($"discord sample position={sample.Value:F4} attempt={sample.WheelAttempts} pane={sample.Bounds.Width}x{sample.Bounds.Height} settled={settled}");
                if (settled)
                {
                    return true;
                }
            }
            else
            {
                ScrollTrace.Write($"discord sample unavailable taskStatus={completed.Status} hadReading={completed.IsCompletedSuccessfully && completed.Result.HasValue}");
                _lastPaneId = 0;
                _stability.Reset();
            }
        }

        if (_pending == null && (_lastProbe == 0 || Stopwatch.GetElapsedTime(_lastProbe) >= ProbeInterval))
        {
            _lastProbe = Stopwatch.GetTimestamp();
            int wheelAttempts = _wheelAttempts;
            int generation = _generation;
            ScrollTrace.Write($"discord probe request attempt={wheelAttempts} cachedPane={_lastPaneId != 0}");
            // A slow provider must not block capture or its manual stop controls.
            // Keep all COM UIA pointers confined to one dedicated MTA thread.
            EnsureWorker();
            TaskCompletionSource<Position?> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _request, new ProbeRequest(point, wheelAttempts, generation, tcs));
            _pending = tcs.Task;
            _signal.Set();
        }

        return false;
    }

    internal void WheelSent() => _wheelAttempts++;

    internal void Reset()
    {
        _generation++;
        _lastPaneId = 0;
        _stability.Reset();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Volatile.Write(ref _disposed, true);
        _generation++;
        _lastPaneId = 0;
        Interlocked.Exchange(ref _request, null)?.Completion.TrySetResult(null);
        if (_worker == null)
        {
            _signal.Dispose();
            return;
        }

        _signal.Set();
    }

    private void EnsureWorker()
    {
        if (_worker != null)
        {
            return;
        }

        Thread worker = new(WorkerLoop)
        {
            IsBackground = true,
            Name = "ScrollX.DiscordUIA"
        };
        worker.SetApartmentState(ApartmentState.MTA);
        _worker = worker;
        worker.Start();
    }

    private void WorkerLoop()
    {
        int initHr = CoInitializeEx(0, CoInitMultithreaded);
        bool shouldUninit = initHr is S_OK or S_FALSE;
        nint automation = 0;
        nint cachedPane = 0;
        int cachedPaneId = 0;
        int cachedGeneration = -1;
        int nextPaneId = 1;
        try
        {
            while (true)
            {
                _signal.WaitOne();
                if (Volatile.Read(ref _disposed))
                {
                    break;
                }

                ProbeRequest? req = Interlocked.Exchange(ref _request, null);
                if (req == null)
                {
                    continue;
                }

                Position? result = null;
                try
                {
                    if (req.Generation != cachedGeneration)
                    {
                        Release(cachedPane);
                        cachedPane = 0;
                        cachedPaneId = 0;
                        cachedGeneration = req.Generation;
                    }

                    if (NativeCapture.IsForeground(window) && NativeCapture.IsPointOver(window, req.Point))
                    {
                        if (automation == 0)
                        {
                            Guid clsid = ClsidCUIAutomation;
                            Guid iid = IidIUIAutomation;
                            int hr = CoCreateInstance(in clsid, 0, ClsCtxInprocServer, in iid, out automation);
                            if (hr < 0 || automation == 0)
                            {
                                ThrowIfFailed(hr);
                            }
                        }

                        if (automation != 0)
                        {
                            if (cachedPane != 0 &&
                                ReadPane(cachedPane, req.Point) is { } cached)
                            {
                                result = new Position(cachedPaneId, cached.Bounds, cached.Value,
                                    req.WheelAttempts, Stopwatch.GetTimestamp(), req.Generation);
                            }
                            else
                            {
                                Release(cachedPane);
                                cachedPane = 0;
                                cachedPaneId = 0;
                                if (FindPane(automation, window, req.Point) is { } found)
                                {
                                    cachedPane = found.Pointer;
                                    cachedPaneId = nextPaneId++;
                                    result = new Position(cachedPaneId, found.Bounds, found.Value,
                                        req.WheelAttempts, Stopwatch.GetTimestamp(), req.Generation);
                                }
                            }
                        }
                    }
                }
                catch (Exception error) when (error is InvalidOperationException or COMException or TimeoutException)
                {
                    ScrollTrace.Write($"discord probe error={error.GetType().Name} hresult={error.HResult:X8}");
                    Release(cachedPane);
                    cachedPane = 0;
                    cachedPaneId = 0;
                }

                req.Completion.TrySetResult(result);
            }
        }
        finally
        {
            Release(cachedPane);
            Release(automation);
            Interlocked.Exchange(ref _request, null)?.Completion.TrySetResult(null);
            if (shouldUninit)
            {
                CoUninitialize();
            }

            _signal.Dispose();
        }
    }

    private static FoundPane? FindPane(nint automation, nint window, Point point)
    {
        nint root = 0;
        nint groupCondition = 0;
        nint scrollCondition = 0;
        nint andCondition = 0;
        nint found = 0;
        nint bestPointer = 0;
        PaneReading bestReading = default;
        try
        {
            // IUIAutomation::ElementFromHandle [6]
            int hr = ElementFromHandle(automation, window, out root);
            if (hr < 0 || root == 0)
            {
                ThrowIfFailed(hr);
                return null;
            }

            Variant groupVar = Variant.FromInt32(UiaGroupControlTypeId);
            hr = CreatePropertyCondition(automation, UiaControlTypePropertyId, in groupVar, out groupCondition);
            if (hr < 0 || groupCondition == 0)
            {
                ThrowIfFailed(hr);
                return null;
            }

            Variant boolVar = Variant.FromBool(true);
            hr = CreatePropertyCondition(automation, UiaIsScrollPatternAvailablePropertyId, in boolVar, out scrollCondition);
            if (hr < 0 || scrollCondition == 0)
            {
                ThrowIfFailed(hr);
                return null;
            }

            hr = CreateAndCondition(automation, groupCondition, scrollCondition, out andCondition);
            if (hr < 0 || andCondition == 0)
            {
                ThrowIfFailed(hr);
                return null;
            }

            // Live Discord reports ScrollPattern on some individual text rows too.
            // Look for the enclosing scrollable group under the pointer.
            hr = FindAll(root, TreeScopeDescendants, andCondition, out found);
            if (hr < 0 || found == 0)
            {
                ThrowIfFailed(hr);
                return null;
            }

            hr = GetLength(found, out int count);
            if (hr < 0 || count <= 0)
            {
                ThrowIfFailed(hr);
                return null;
            }

            for (int i = 0; i < count; i++)
            {
                hr = GetElement(found, i, out nint elem);
                if (hr < 0 || elem == 0)
                {
                    continue;
                }

                bool adopted = false;
                try
                {
                    if (ReadPane(elem, point) is { } candidate &&
                        (bestPointer == 0 ||
                         (long)candidate.Bounds.Width * candidate.Bounds.Height >
                         (long)bestReading.Bounds.Width * bestReading.Bounds.Height))
                    {
                        Release(bestPointer);
                        bestPointer = elem;
                        bestReading = candidate;
                        adopted = true;
                    }
                }
                finally
                {
                    if (!adopted)
                    {
                        Release(elem);
                    }
                }
            }

            if (bestPointer == 0)
            {
                return null;
            }

            nint resultPtr = bestPointer;
            bestPointer = 0; // Ownership transferred to caller (WorkerLoop).
            return new FoundPane(resultPtr, bestReading.Bounds, bestReading.Value);
        }
        finally
        {
            Release(bestPointer);
            Release(found);
            Release(andCondition);
            Release(scrollCondition);
            Release(groupCondition);
            Release(root);
        }
    }

    private static PaneReading? ReadPane(nint panePtr, Point point)
    {
        if (GetCurrentBoundingRectangle(panePtr, out Rect rect) < 0)
        {
            return null;
        }

        Rectangle bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        if (bounds.Height < 96 || !bounds.Contains(point))
        {
            return null;
        }

        if (GetCurrentPattern(panePtr, UiaScrollPatternId, out nint patternUnknown) < 0 || patternUnknown == 0)
        {
            return null;
        }

        nint scrollPattern = 0;
        try
        {
            Guid scrollIid = IidIUIAutomationScrollPattern;
            if (QueryInterface(patternUnknown, in scrollIid, out scrollPattern) < 0 || scrollPattern == 0)
            {
                return null;
            }

            if (GetCurrentVerticallyScrollable(scrollPattern, out int scrollable) < 0 || scrollable == 0)
            {
                return null;
            }

            if (GetCurrentVerticalScrollPercent(scrollPattern, out double value) < 0 || !double.IsFinite(value))
            {
                return null;
            }

            return new PaneReading(bounds, value);
        }
        finally
        {
            Release(scrollPattern);
            Release(patternUnknown);
        }
    }

    private sealed record ProbeRequest(Point Point, int WheelAttempts, int Generation,
        TaskCompletionSource<Position?> Completion);

    private readonly record struct PaneReading(Rectangle Bounds, double Value);

    private readonly record struct FoundPane(nint Pointer, Rectangle Bounds, double Value);

    private readonly record struct Position(int PaneId, Rectangle Bounds, double Value,
        int WheelAttempts, long Timestamp, int Generation);

    // GUIDs and vtable slots verified against Windows SDK 10.0.26100.0 UIAutomationClient.h.
    private static readonly Guid ClsidCUIAutomation = new("ff48dba4-60ef-4201-aa87-54103eef594e");
    private static readonly Guid IidIUIAutomation = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
    private static readonly Guid IidIUIAutomationScrollPattern = new("88f4d42a-e881-459d-a77c-73bbbb7e02dc");

    private const int S_OK = 0;
    private const int S_FALSE = 1;
    private const uint ClsCtxInprocServer = 1;
    private const uint CoInitMultithreaded = 0;
    private const int TreeScopeDescendants = 4;
    private const int UiaControlTypePropertyId = 30003;
    private const int UiaIsScrollPatternAvailablePropertyId = 30034;
    private const int UiaScrollPatternId = 10004;
    private const int UiaGroupControlTypeId = 50026;
    private const ushort VtI4 = 3;
    private const ushort VtBool = 11;

    private static void ThrowIfFailed(int hr)
    {
        if (hr < 0)
        {
            Marshal.ThrowExceptionForHR(hr);
        }
    }

    private static void** VTable(nint obj) => *(void***)obj;

    private static int QueryInterface(nint obj, in Guid iid, out nint result)
    {
        fixed (Guid* pIid = &iid)
        fixed (nint* pResult = &result)
        {
            return ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)VTable(obj)[0])(obj, pIid, pResult);
        }
    }

    private static void Release(nint obj)
    {
        if (obj != 0)
        {
            ((delegate* unmanaged[Stdcall]<nint, uint>)VTable(obj)[2])(obj);
        }
    }

    private static int ElementFromHandle(nint automation, nint hwnd, out nint element)
    {
        fixed (nint* pElem = &element)
        {
            return ((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)VTable(automation)[6])(automation, hwnd, pElem);
        }
    }

    // Win64 ABI passes 24-byte VARIANT by pointer.
    private static int CreatePropertyCondition(nint automation, int propertyId, in Variant value, out nint condition)
    {
        fixed (Variant* pVar = &value)
        fixed (nint* pCond = &condition)
        {
            return ((delegate* unmanaged[Stdcall]<nint, int, Variant*, nint*, int>)VTable(automation)[23])(automation, propertyId, pVar, pCond);
        }
    }

    private static int CreateAndCondition(nint automation, nint cond1, nint cond2, out nint condition)
    {
        fixed (nint* pCond = &condition)
        {
            return ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)VTable(automation)[25])(automation, cond1, cond2, pCond);
        }
    }

    private static int FindAll(nint element, int scope, nint condition, out nint found)
    {
        fixed (nint* pFound = &found)
        {
            return ((delegate* unmanaged[Stdcall]<nint, int, nint, nint*, int>)VTable(element)[6])(element, scope, condition, pFound);
        }
    }

    private static int GetCurrentPattern(nint element, int patternId, out nint pattern)
    {
        fixed (nint* pPattern = &pattern)
        {
            return ((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)VTable(element)[16])(element, patternId, pPattern);
        }
    }

    private static int GetCurrentBoundingRectangle(nint element, out Rect rect)
    {
        fixed (Rect* pRect = &rect)
        {
            return ((delegate* unmanaged[Stdcall]<nint, Rect*, int>)VTable(element)[43])(element, pRect);
        }
    }

    private static int GetLength(nint array, out int length)
    {
        fixed (int* pLen = &length)
        {
            return ((delegate* unmanaged[Stdcall]<nint, int*, int>)VTable(array)[3])(array, pLen);
        }
    }

    private static int GetElement(nint array, int index, out nint element)
    {
        fixed (nint* pElem = &element)
        {
            return ((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)VTable(array)[4])(array, index, pElem);
        }
    }

    private static int GetCurrentVerticalScrollPercent(nint scroll, out double percent)
    {
        fixed (double* pPercent = &percent)
        {
            return ((delegate* unmanaged[Stdcall]<nint, double*, int>)VTable(scroll)[6])(scroll, pPercent);
        }
    }

    private static int GetCurrentVerticallyScrollable(nint scroll, out int scrollable)
    {
        fixed (int* pScrollable = &scrollable)
        {
            return ((delegate* unmanaged[Stdcall]<nint, int*, int>)VTable(scroll)[10])(scroll, pScrollable);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct Variant
    {
        [FieldOffset(0)] public ushort Vt;
        [FieldOffset(8)] public int IntVal;
        [FieldOffset(8)] public short BoolVal;

        public static Variant FromInt32(int value) => new() { Vt = VtI4, IntVal = value };
        public static Variant FromBool(bool value) => new() { Vt = VtBool, BoolVal = value ? (short)-1 : (short)0 };
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(nint reserved, uint coInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(in Guid clsid, nint outer, uint clsContext, in Guid iid, out nint ppv);
}
