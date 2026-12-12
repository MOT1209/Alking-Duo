// Prototype A2: Windows Graphics Capture (WGC) of the primary monitor.
// Measures frames delivered per second and this process's CPU time while capturing.
// Frames are NOT read back to the CPU: they are only acquired and released, so the
// numbers describe capture cost, not encode or stream cost.
// Usage: WgcProbe.exe [seconds]   (default 10; Ctrl+C stops early and still cleans up)
using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Foundation;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace AlkingDuo.WgcProbe;

// .NET does not marshal IInspectable-based ComImport interfaces, so this is declared as
// IUnknown with the three IInspectable methods spelled out first (vtable order matters).
[ComImport]
[Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IGraphicsCaptureItemInterop
{
    void GetIids(out uint iidCount, out IntPtr iids);
    void GetRuntimeClassName(out IntPtr className);
    void GetTrustLevel(out int trustLevel);
    [PreserveSig] int CreateForWindow(IntPtr window, ref Guid iid, out IntPtr result);
    [PreserveSig] int CreateForMonitor(IntPtr monitor, ref Guid iid, out IntPtr result);
}

internal static class Program
{
    private static readonly Guid IID_IGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private const uint MONITOR_DEFAULTTOPRIMARY = 1;
    private const int DefaultRunSeconds = 10;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int RoGetActivationFactory(IntPtr hstring, in Guid iid, out IntPtr factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int WindowsCreateString(string sourceString, int length, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    private static async Task<int> Main(string[] args)
    {
        int runSeconds = args.Length > 0 && int.TryParse(args[0], out int parsed) && parsed > 0
            ? parsed
            : DefaultRunSeconds;

        Console.WriteLine("== Alking Duo WGC probe (Phase 0, Prototype A2) ==");
        Console.WriteLine($"OS: {Environment.OSVersion}");
        if (!GraphicsCaptureSession.IsSupported())
        {
            Console.WriteLine("GraphicsCaptureSession.IsSupported() = false. Stop.");
            return 1;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        // Every resource below is released in the finally block, in reverse order of creation.
        ID3D11Device? device = null;
        ID3D11DeviceContext? context = null;
        IDXGIDevice? dxgiDevice = null;
        IDirect3DDevice? d3dDevice = null;
        IntPtr interopFactory = IntPtr.Zero;
        IGraphicsCaptureItemInterop? interop = null;
        GraphicsCaptureItem? item = null;
        Direct3D11CaptureFramePool? pool = null;
        GraphicsCaptureSession? session = null;
        TypedEventHandler<Direct3D11CaptureFramePool, object>? onFrame = null;
        int exitCode = 0;

        try
        {
            // 1. D3D11 hardware device (BGRA support is required by WGC).
            // A null feature-level array means "use the default feature levels" in D3D11CreateDevice.
            var hr = D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
                null!, out device, out FeatureLevel featureLevel, out context);
            if (hr.Failure || device is null)
            {
                Console.WriteLine($"D3D11CreateDevice failed: {hr}");
                return 1;
            }
            Console.WriteLine($"D3D11 device: hardware, feature level {featureLevel}");

            dxgiDevice = device.QueryInterface<IDXGIDevice>();

            // 2. WinRT Direct3D device wrapping the DXGI device. The returned reference is owned
            //    by the managed wrapper created by FromAbi.
            int rc = CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.NativePointer, out IntPtr inspectable);
            if (rc < 0)
            {
                Console.WriteLine($"CreateDirect3D11DeviceFromDXGIDevice failed: 0x{rc:X8}");
                return 1;
            }
            d3dDevice = MarshalInspectable<IDirect3DDevice>.FromAbi(inspectable)
                ?? throw new InvalidOperationException("Could not wrap IDirect3DDevice from its ABI pointer.");

            // 3. Monitor and capture item for the primary monitor.
            IntPtr monitor = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfoW(monitor, ref mi))
            {
                Console.WriteLine($"Selected monitor: {mi.szDevice} {mi.rcMonitor.Right - mi.rcMonitor.Left}x{mi.rcMonitor.Bottom - mi.rcMonitor.Top}");
            }

            const string className = "Windows.Graphics.Capture.GraphicsCaptureItem";
            rc = WindowsCreateString(className, className.Length, out IntPtr hstr);
            if (rc < 0) { Console.WriteLine($"WindowsCreateString failed: 0x{rc:X8}"); return 1; }
            try
            {
                Guid interopIid = typeof(IGraphicsCaptureItemInterop).GUID;
                rc = RoGetActivationFactory(hstr, in interopIid, out interopFactory);
            }
            finally
            {
                WindowsDeleteString(hstr);
            }
            if (rc < 0 || interopFactory == IntPtr.Zero)
            {
                Console.WriteLine($"RoGetActivationFactory(interop) failed: 0x{rc:X8}");
                return 1;
            }
            // GetObjectForIUnknown adds its own reference; the factory reference returned by
            // RoGetActivationFactory is released explicitly after the cast.
            interop = (IGraphicsCaptureItemInterop)Marshal.GetObjectForIUnknown(interopFactory);

            Guid itemIid = IID_IGraphicsCaptureItem;
            rc = interop.CreateForMonitor(monitor, ref itemIid, out IntPtr itemPtr);
            if (rc < 0)
            {
                Console.WriteLine($"CreateForMonitor failed: 0x{rc:X8}");
                return 1;
            }
            item = MarshalInspectable<GraphicsCaptureItem>.FromAbi(itemPtr)
                ?? throw new InvalidOperationException($"Could not wrap GraphicsCaptureItem from pointer 0x{itemPtr.ToInt64():X}.");
            Console.WriteLine($"Capture item size: {item.Size.Width}x{item.Size.Height}");

            // 4. Frame pool and session.
            int frames = 0;
            pool = Direct3D11CaptureFramePool.CreateFreeThreaded(
                d3dDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, item.Size);
            onFrame = (sender, _) =>
            {
                // Acquire and release: the frame is not read back to the CPU.
                using var frame = sender.TryGetNextFrame();
                if (frame is not null) Interlocked.Increment(ref frames);
            };
            pool.FrameArrived += onFrame;
            session = pool.CreateCaptureSession(item);
            session.StartCapture();
            Console.WriteLine($"Capturing for up to {runSeconds} s ...");

            // 5. Measure.
            var proc = Process.GetCurrentProcess();
            var cpu0 = proc.TotalProcessorTime;
            var wall = Stopwatch.StartNew();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(runSeconds), cts.Token);
            }
            catch (TaskCanceledException)
            {
                Console.WriteLine("Interrupted by Ctrl+C; reporting partial results.");
            }
            wall.Stop();
            var cpu1 = proc.TotalProcessorTime;

            int total = Volatile.Read(ref frames);
            double secs = wall.Elapsed.TotalSeconds;
            double cpuPct = (cpu1 - cpu0).TotalSeconds / secs / Environment.ProcessorCount * 100.0;
            Console.WriteLine($"Frames delivered: {total} in {secs:F1}s = {total / secs:F1} fps");
            Console.WriteLine($"Process CPU (all cores, capture only): {cpuPct:F1}% of total CPU");
            Console.WriteLine("Note: WGC delivers frames only when the screen content changes.");
            if (total == 0)
                Console.WriteLine("0 frames: the screen was static during the run. Repeat while content changes before judging capture.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Capture error: {ex}");
            exitCode = 1;
        }
        finally
        {
            // Shutdown: stop the session, unsubscribe, then dispose in reverse order.
            if (session is not null) session.Dispose();
            if (pool is not null)
            {
                if (onFrame is not null) pool.FrameArrived -= onFrame;
                pool.Dispose();
            }
            if (interop is not null) Marshal.ReleaseComObject(interop);
            if (interopFactory != IntPtr.Zero) Marshal.Release(interopFactory);
            dxgiDevice?.Dispose();
            context?.Dispose();
            device?.Dispose();
            Console.WriteLine($"Shutdown: resources released (exit code {exitCode}).");
        }
        return exitCode;
    }
}
