// Prototype A2: Windows Graphics Capture (WGC) of the primary monitor.
// Measures frames delivered per second and this process's CPU time while capturing.
// Frames are NOT read back to the CPU: they are only acquired and released, so the
// numbers describe capture cost, not encode or stream cost.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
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
    void CreateForWindow(IntPtr window, in Guid iid, out IntPtr result);
    void CreateForMonitor(IntPtr monitor, in Guid iid, out IntPtr result);
}

internal static class Program
{
    private static readonly Guid IID_IGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetModuleHandle(string? name);

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int RoGetActivationFactory(IntPtr hstring, in Guid iid, out IntPtr factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int WindowsCreateString(string sourceString, int length, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    private const uint MONITOR_DEFAULTTOPRIMARY = 1;
    private const int RunSeconds = 10;

    private static async Task<int> Main()
    {
        Console.WriteLine("== Alking Duo WGC probe (Phase 0, Prototype A2) ==");
        if (!GraphicsCaptureSession.IsSupported())
        {
            Console.WriteLine("GraphicsCaptureSession.IsSupported() = false. Stop.");
            return 1;
        }

        // 1. D3D11 device (hardware, BGRA support required by WGC).
        var flags = DeviceCreationFlags.BgraSupport;
        var hr = D3D11.D3D11CreateDevice(null, DriverType.Hardware, flags, null, out ID3D11Device? device, out _, out _);
        if (hr.Failure || device is null)
        {
            Console.WriteLine($"D3D11CreateDevice failed: {hr}");
            return 1;
        }
        using var dxgiDevice = device.QueryInterface<IDXGIDevice>();

        // 2. WinRT Direct3D device wrapping the DXGI device.
        int rc = CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.NativePointer, out IntPtr inspectable);
        if (rc < 0)
        {
            Console.WriteLine($"CreateDirect3D11DeviceFromDXGIDevice failed: 0x{rc:X8}");
            return 1;
        }
        IDirect3DDevice d3dDevice = MarshalInspectable<IDirect3DDevice>.FromAbi(inspectable);

        // 3. Capture item for the primary monitor.
        IntPtr monitor = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
        IntPtr interopFactory = IntPtr.Zero;
        string className = "Windows.Graphics.Capture.GraphicsCaptureItem";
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
        var interop = (IGraphicsCaptureItemInterop)Marshal.GetObjectForIUnknown(interopFactory);
        interop.CreateForMonitor(monitor, in IID_IGraphicsCaptureItem, out IntPtr itemPtr);
        GraphicsCaptureItem item = MarshalInspectable<GraphicsCaptureItem>.FromAbi(itemPtr);
        Console.WriteLine($"Capture item size: {item.Size.Width}x{item.Size.Height}");

        // 4. Frame pool and session.
        int frames = 0;
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            d3dDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, item.Size);
        pool.FrameArrived += (sender, _) =>
        {
            using var frame = sender.TryGetNextFrame();
            if (frame is not null) Interlocked.Increment(ref frames);
        };
        using var session = pool.CreateCaptureSession(item);
        session.StartCapture();

        // 5. Measure.
        var proc = Process.GetCurrentProcess();
        var cpu0 = proc.TotalProcessorTime;
        var wall = Stopwatch.StartNew();
        await Task.Delay(TimeSpan.FromSeconds(RunSeconds));
        wall.Stop();
        var cpu1 = proc.TotalProcessorTime;

        int total = Volatile.Read(ref frames);
        double secs = wall.Elapsed.TotalSeconds;
        double cpuPct = (cpu1 - cpu0).TotalSeconds / secs / Environment.ProcessorCount * 100.0;
        Console.WriteLine($"Frames delivered: {total} in {secs:F1}s = {total / secs:F1} fps");
        Console.WriteLine($"Process CPU (all cores, capture only): {cpuPct:F1}% of total CPU");
        Console.WriteLine("Note: static screen = few frames; WGC delivers only on change.");
        return 0;
    }
}
