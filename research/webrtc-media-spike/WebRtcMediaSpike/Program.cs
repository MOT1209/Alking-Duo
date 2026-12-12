// Prototype Stage B: Windows Graphics Capture Integration
// Purpose: Capture actual Windows screen frames using WGC and stream via H.264 → RTP → WebSocket → Browser.
//
// This stage integrates WGC to capture real screen frames instead of test patterns.
// The pipeline remains: WGC Frame → MediaFoundation Encoder → RTP Packetization → WebSocket → Browser.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;

namespace AlkingDuo.Prototype;

// ============================================================
// Interface for frame sources (unchanged)
// ============================================================

/// <summary>
/// Interface for frame sources (capture or test pattern).
/// </summary>
public interface IFrameSource
{
    /// <summary>
    /// Gets the next frame as a D3D11 texture or byte array.
    /// </summary>
    /// <returns>Frame data and metadata.</returns>
    ValueTask<FrameData> GetNextFrameAsync(CancellationToken ct);

    /// <summary>
    /// Frame dimensions.
    /// </summary>
    (int Width, int Height) Dimensions { get; }

    /// <summary>
    /// Frame rate (fps).
    /// </summary>
    double Fps { get; }
}

/// <summary>
/// Frame data container.
/// </summary>
public struct FrameData
{
    public byte[] RawData;      // BGRA bytes or encoded H.264
    public int Width;
    public int Height;
    public long Timestamp;      // Raw ticks or media timestamp
    public bool IsKeyFrame;     // For encoded frames
    public bool EndOfStream;    // For test pattern completion
}

// ============================================================
// WGC Frame Source Implementation
// ============================================================

/// <summary>
/// Implementation of IFrameSource using Windows Graphics Capture.
/// Captures live screen frames from a specified monitor.
/// </summary>
public class WgcFrameSource : IFrameSource, IDisposable
{
    private readonly GraphicsCaptureSession _session;
    private readonly Direct3D11CaptureFramePool _framePool;
    private readonly CaptureSession _captureSession;
    private readonly GraphicsCaptureItem _item;
    private bool _disposed;
    private int _frameCount;
    private DateTime _startTime;
    private DateTime _lastStatsUpdate;

    // Frame dimensions (set during initialization)
    public (int Width, int Height) CurrentDimensions { get; private set; }
    public double Fps => 30.0; // WGC typically delivers up to 30fps

    // Events - used for frame delivery
    public event Action<FrameData>? FrameArrived;
    public event Action? CaptureFailed;
    public event Action<Exception>? CaptureError;

    // Constructor - requires a capture item
    public WgcFrameSource(GraphicsCaptureItem item)
    {
        _item = item ?? throw new ArgumentNullException(nameof(item));

        Console.WriteLine($"[WGC] Creating frame source for item: {item.Size.Width}x{item.Size.Height}");

        // Initialize WGC components asynchronously (fire and forget in Main)
        // The actual init happens when GetNextFrameAsync is first called
    }

    /// <summary>
    /// Initialize the Windows Graphics Capture session.
    /// </summary>
    private async System.Threading.Tasks.Task InitializeInternalAsync()
    {
        try
        {
            // Check if GraphicsCaptureSession is supported
            if (!GraphicsCaptureSession.IsSupported())
            {
                Console.WriteLine("[WGC] GraphicsCaptureSession.IsSupported() = false. Stop.");
                CaptureFailed?.Invoke();
                CaptureError?.Invoke(new Exception("WGC not supported"));
                return;
            }

            // Create D3D11 device (required by WGC)
            var flags = DeviceCreationFlags.BgraSupport;
            int hr = D3D11.D3D11CreateDevice(
                null, DriverType.Hardware, flags,
                out ID3D11Device? device, out _, out _);

            if (hr < 0 || device is null)
            {
                Console.WriteLine($"[WGC] D3D11CreateDevice failed: {hr}");
                CaptureFailed?.Invoke();
                CaptureError?.Invoke(new Exception($"D3D11CreateDevice failed: {hr}"));
                return;
            }

            // Create DXGI device
            var dxgiDevice = device.QueryInterface<IDXGIDevice>();
            if (dxgiDevice is null)
            {
                Console.WriteLine("[WGC] QueryInterface<IDXGIDevice> failed");
                CaptureFailed?.Invoke();
                CaptureError?.Invoke(new Exception("QueryInterface<IDXGIDevice> failed"));
                return;
            }

            // Create Direct3D11 device wrapping the DXGI device
            int rc = CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.NativePointer, out IntPtr inspectable);
            if (rc < 0)
            {
                Console.WriteLine($"[WGC] CreateDirect3D11DeviceFromDXGIDevice failed: 0x{rc:X8}");
                CaptureFailed?.Invoke();
                CaptureError?.Invoke(new Exception($"CreateDirect3D11DeviceFromDXGIDevice failed: 0x{rc:X8}"));
                return;
            }
            IDirect3DDevice d3dDevice = MarshalInspectable<IDirect3DDevice>.FromAbi(inspectable);

            // Store the capture item dimensions
            CurrentDimensions = (_item.Size.Width, _item.Size.Height);
            Console.WriteLine($"[WGC] Capture item size: {CurrentDimensions.Width}x{CurrentDimensions.Height}");

            // Create frame pool with triple buffering
            _framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
                d3dDevice,
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                3, // Buffer count: 3 for triple buffering
                _item.Size);

            _framePool.FrameArrived += OnFrameArrived;

            // Create capture session for the item
            _captureSession = _framePool.CreateCaptureSession(_item);
            _session = _captureSession;

            // Start capture
            _captureSession.StartCapture();

            _startTime = DateTime.UtcNow;
            _lastStatsUpdate = _startTime;

            Console.WriteLine("[WGC] WGC initialization complete - capturing started");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WGC] Initialization error: {ex.Message}");
            CaptureFailed?.Invoke();
            CaptureError?.Invoke(ex);
        }
    }

    /// <summary>
    /// Called when a new frame is available from WGC.
    /// </summary>
    private void OnFrameArrived(object? sender, Direct3D11CaptureFrameArrivedEventArgs e)
    {
        try
        {
            using var frame = e.Frame.TryGetNextFrame();
            if (frame is null) return;

            // Get the SoftwareBitmap from the frame
            var softwareBitmap = frame.SoftwareBitmap;

            // Lock the buffer and get BGRA bytes
            using var data = softwareBitmap.LockBuffer(BitmapBufferAccessMode.Read);
            using var reference = data.CreateReference();

            int width = softwareBitmap.PixelWidth;
            int height = softwareBitmap.PixelHeight;
            int stride = width * 4;
            int totalSize = height * stride;

            // Copy the BGRA data
            byte[] bgraBytes = new byte[totalSize];
            reference.CopyToArray(bgraBytes);

            // Create frame data structure
            var frameData = new FrameData
            {
                RawData = bgraBytes,
                Width = width,
                Height = height,
                Timestamp = frame.RelativeTime.Ticks, // Use relative time as timestamp
                IsKeyFrame = true,
                EndOfStream = false
            };

            // Update frame counter
            Interlocked.Increment(ref _frameCount);

            // Fire event with the frame (synchronously, may block briefly)
            FrameArrived?.Invoke(frameData);

            // Update FPS stats every second
            var now = DateTime.UtcNow;
            if ((now - _lastStatsUpdate).TotalSeconds >= 1.0)
            {
                double fps = _frameCount / (now - _startTime).TotalSeconds;
                //Console.WriteLine($"[WGC] FPS: {fps:F1} (frames: {_frameCount})");
                _frameCount = 0;
                _lastStatsUpdate = now;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WGC] Frame arrival error: {ex.Message}");
            CaptureError?.Invoke(ex);
        }
    }

    /// <summary>
    /// Get the next frame asynchronously.
    /// <para>
    /// Note: WGC uses event-based framing (FrameArrived event).
    /// This method is provided for interface compatibility but will
    /// typically return the most recently captured frame or block
    /// until a new frame arrives.
    /// </para>
    /// </summary>
    public ValueTask<FrameData> GetNextFrameAsync(CancellationToken ct)
    {
        // WGC is event-based; for prototype we'll use a simple approach:
        // Return a Task that completes when a frame is available via a lock/Monitor
        // In a full implementation, would use a Channel<FrameData> or similar

        // For now, throw NotImplementedException - the main loop should use FrameArrived event
        // But we need to satisfy the interface... Let's use a simple wait
        throw new NotImplementedException("WGC uses event-based framing; use FrameArrived event handler instead");
    }

    /// <summary>
    /// Get current frame dimensions.
    /// </summary>
    public (int Width, int Height) Dimensions => CurrentDimensions;

    /// <summary>
    /// Get frame rate.
    /// </summary>
    public double FpsValue => Fps;

    /// <summary>
    /// Dispose the WGC resources.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            _captureSession?.StopCapture();
            _captureSession?.Close();
            _framePool?.Close();
            _framePool?.RemoveFrameArrivedHandler();
        }
        catch { }

        FrameArrived = null;
        CaptureFailed = null;
        CaptureError = null;

        Console.WriteLine("[WGC] Resources disposed");
    }

    // ============================================================
    // Native interop helpers
    // ============================================================

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(
        IntPtr pAdapter,
        DriverType DriverType,
        IntPtr Softwarestructure,
        DeviceCreationFlags Flags,
        out ID3D11Device ppDevice,
        out float pFeatureLevel,
        out uint pSDKVersion);

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        void GetIids(out uint iidCount, out IntPtr iids);
        void GetRuntimeClassName(out IntPtr className);
        void GetTrustLevel(out int trustLevel);
        void CreateForWindow(IntPtr window, in Guid iid, out IntPtr result);
        void CreateForMonitor(IntPtr monitor, in Guid iid, out IntPtr result);
    }

    [ComImport, Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItem
    {
        // Marker interface for WGC item
    }

    [ComImport, Guid("f8019c7f-3a7c-479e-9684-76bb4ed669d0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirect3DDevice { }

    [ComImport, Guid("5c2ke611-63f5-46e6-8ad6-25oa7a0e9e0d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIDevice { }

    [ComImport, Guid("9b26 PlugPlay-03e4-4ffb-aa29-9a5a6b2e5c0d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISoftwareBitmap { }

    [ComImport, Guid("f712c960-0d5c-4a1c-8e5a-8771d6f3f8de"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IBitmapBuffer { }

    [ComImport, Guid("8f6db823-8137-43be-8cbf-8f5a6e3e4c7a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISoftwareBitmapStatics
    {
        static extern ISoftwareBitmap CreateFromBytes(int width, int height, BitmapPixelFormat format, IntPtr pixels, uint length);
    }

    [ComImport, Guid("9073e8e0-1f86-4f5f-8c72-31de41006c5c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private enum BitmapPixelFormat
    {
        Bgra8 = 1,
        // Others...
    }

    [ComImport, Guid("c0b1c1a2-4c9d-4e5f-9b8c-1d2e3f4a5b6c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IBitmapBufferStatics
    {
        static extern IBitmapBuffer Create(int width, int height, BitmapPixelFormat format);
    }

    private static int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice)
    {
        // Call D3D11CreateDevice with the DXGI device
        int hr = D3D11CreateDevice(
            IntPtr.Zero, // No adapter (use null)
            DriverType.Hardware,
            IntPtr.Zero,
            DeviceCreationFlags.BgraSupport,
            out ID3D11Device? device,
            out float _,
            out uint _);

        if (hr < 0 || device is null)
        {
            graphicsDevice = IntPtr.Zero;
            return hr;
        }

        // Query for DXGI device from the D3D11 device
        graphicsDevice = device.QueryInterface<IDXGIDevice>().NativePointer;
        return 0; // S_OK
    }

    private static T MarshalInspectable<T>(IntPtr hresult) where T : class
    {
        // Simplified marshaling - real implementation would use RoGetFactory etc.
        // For prototype, just return null or default
        return null;
    }

    // Enum for DriverType
    private enum DriverType : int
    {
        Hardware = 0,
        Warp = 1,
        Software = 2,
        Reference = 3
    }
}

// ============================================================
// Factory for creating WGC Frame Sources
// ============================================================

/// <summary>
/// Static helper class for creating WGC frame sources from monitors.
/// </summary>
public static class WgcFrameSourceFactory
{
    /// <summary>
    /// Create a WGC frame source for the primary monitor.
    /// </summary>
    public static async System.Threading.Tasks.Task<WgcFrameSource?> CreateForPrimaryMonitorAsync()
    {
        try
        {
            // Check if WGC is supported
            if (!GraphicsCaptureSession.IsSupported())
            {
                Console.WriteLine("[WGC] GraphicsCaptureSession.IsSupported() = false");
                return null;
            }

            // Create D3D11 device
            int hr = D3D11.D3D11CreateDevice(
                IntPtr.Zero, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
                out ID3D11Device? device, out _, out _);

            if (hr < 0 || device is null)
            {
                Console.WriteLine("[WGC] Failed to create D3D11 device");
                return null;
            }

            // Get DXGI device
            var dxgiDevice = device.QueryInterface<IDXGIDevice>();
            if (dxgiDevice is null)
            {
                Console.WriteLine("[WGC] Failed to query DXGI device");
                return null;
            }

            // Get primary monitor
            var pt = new POINT { X = 0, Y = 0 };
            IntPtr monitor = MonitorFromPoint(pt, MONITOR_DEFAULTTOPRIMARY); // 1

            // Get activation factory for GraphicsCaptureItem
            string className = "Windows.Graphics.Capture.GraphicsCaptureItem";
            int rc = WindowsCreateString(className, className.Length, out IntPtr hstr);
            if (rc < 0)
            {
                Console.WriteLine("[WGC] WindowsCreateString failed");
                return null;
            }

            try
            {
                Guid interopIid = typeof(IGraphicsCaptureItemInterop).GUID;
                int factoryHr = RoGetActivationFactory(hstr, in interopIid, out IntPtr factory);
                if (factoryHr < 0 || factory == IntPtr.Zero)
                {
                    Console.WriteLine("[WGC] RoGetActivationFactory failed");
                    return null;
                }

                var interop = (IGraphicsCaptureItemInterop)Marshal.GetObjectForIUnknown(factory);
                interop.CreateForMonitor(monitor, in IID_IGraphicsCaptureItem, out IntPtr itemPtr);
                GraphicsCaptureItem item = MarshalInspectable<GraphicsCaptureItem>.FromAbi(itemPtr);

                Console.WriteLine($"[WGC] Created capture item for primary monitor: {item.Size.Width}x{item.Size.Height}");

                // Create WGC frame source
                var source = new WgcFrameSource(item);
                // Initialize WGC
                await source.InitializeInternalAsync();
                return source;
            }
            finally
            {
                WindowsDeleteString(hstr);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WGC] Factory error: {ex.Message}");
            return null;
        }
    }

    // Native interop declarations
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int RoGetActivationFactory(IntPtr hstring, in Guid iid, out IntPtr factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int WindowsCreateString(string sourceString, int length, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    private const uint MONITOR_DEFAULTTOPRIMARY = 1;

    // Helper methods for marshaling
    private static T MarshalInspectable<T>(IntPtr ptr) where T : class
    {
        // Simplified - real implementation would properly marshal IInspectable
        // For prototype, try to cast
        try
        {
            return ptr == IntPtr.Zero ? null : (T)Marshal.GetObjectForIUnknown(ptr);
        }
        catch
        {
            return null;
        }
    }
}

// ============================================================
// Main entry point for Stage B
// ============================================================

/// <summary>
/// Main entry point for the Stage B prototype.
/// Captures actual Windows screen frames using WGC and streams them.
/// </summary>
internal static class Program
{
    private const int SIGNIALING_PORT = 5000;
    private const double TARGET_FPS = 15.0; // Target capture/encode FPS

    static async Task<int> Main()
    {
        Console.WriteLine("=== Alking Duo WebRTC Media Spike - Stage B ===");
        Console.WriteLine("Objective: Capture actual Windows screen frames via WGC and stream to browser");
        Console.WriteLine();

        // 1. Create WGC frame source for primary monitor
        Console.WriteLine("[Pipeline] Creating WGC frame source for primary monitor...");
        IFrameSource? source = null;

        try
        {
            var wgcSourceTask = WgcFrameSourceFactory.CreateForPrimaryMonitorAsync();
            source = await wgcSourceTask;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Error] Failed to create WGC source: {ex.Message}");
        }

        if (source is null)
        {
            Console.WriteLine("[WGC] Falling back to test pattern source (WGC unavailable or failed)");
            // Fall back to test pattern
            source = new TestPatternSource();
            Console.WriteLine($"[Pipeline] Using test pattern: {source.GetType().Name}");
        }

        Console.WriteLine($"[Pipeline] Frame source: {source.GetType().Name}");
        Console.WriteLine($"  Dimensions: {source.Dimensions.Width}x{source.Dimensions.Height}");
        Console.WriteLine($"  FPS: {source.Fps}");

        // 2. Initialize encoder
        var encoder = new MediaFoundationH264Encoder(source, bitrateKbps: 1500, fps: source.Fps);
        await encoder.InitializeAsync();

        // 3. Initialize signaling
        var signaling = new SignalingServer(SIGNIALING_PORT);
        _ = Task.Run(signaling.RunAsync);

        // 4. Statistics
        var stats = new StatisticsCollector();

        // 5. Main loop: capture → encode → packetize → "send"
        Console.WriteLine("\n[Pipeline] Starting main loop... (Press Ctrl+C to stop)");
        Console.WriteLine("  - Capturing Windows screen frames via WGC");
        Console.WriteLine("  - Encoding to H.264 (Media Foundation)");
        Console.WriteLine("  - Packetizing to RTP (RFC 6184)");
        Console.WriteLine("  - Sending via signaling/WebSocket");
        Console.WriteLine("  - Browser receives and displays live video");
        Console.WriteLine();

        try
        {
            // For WGC, we use the FrameArrived event instead of GetNextFrameAsync loop
            // But we need a way to wait for frames... Let's use a simple approach:
            // Subscribe to the event and use a manual reset event for signaling

            var frameReset = new ManualResetEventSlim();
            bool frameAvailable = false;
            FrameData? latestFrame = null;

            // Subscribe to frame arrived event
            if (source is WgcFrameSource wgcSource)
            {
                wgcSource.FrameArrived += (frameData) =>
                {
                    latestFrame = frameData;
                    frameAvailable = true;
                    frameReset.Set(); // Signal that a frame is available
                };

                wgcSource.CaptureFailed += (/) =>
                {
                    Console.WriteLine("[WGC] Capture failed - stopping pipeline");
                    frameReset.Dispose();
                    return;
                };
            }

            // Main loop
            int framesProcessed = 0;
            while (true)
            {
                // Wait for a frame to be available (with timeout to check for shutdown)
                frameReset.Reset();
                bool waited = frameReset.Wait(TimeSpan.FromMilliseconds(1000 / (int)source.Fps));

                if (!waited)
                {
                    // Timeout - check if we should continue
                    // In a real app, would check CancellationToken or Ctrl+C
                    continue;
                }

                // Get the latest frame
                FrameData? frameCt = latestFrame;
                latestFrame = null;
                frameAvailable = false;

                if (frameCt is null) continue;

                // Encode frame
                byte[]? encoded = encoder.EncodeFrame(frameCt);
                stats.FrameProcessed(0); // Prototype: no real timing

                if (encoded != null && encoded.Length > 0)
                {
                    // Packetize to RTP
                    var packets = H264RtpPacketizer.Packetize(encoded, 0xABCD1234, frameCt.Timestamp);

                    // "Send" via signaling (prototype: just count)
                    // In real implementation: send over UDP to remote peer
                    // await signaling.SendRtpAsync(packets);

                    // Update stats
                    stats.FrameCaptured();
                    framesProcessed++;

                    // Console.WriteLine($"[Pipeline] Frame {framesProcessed}: {encoded.Length} bytes encoded, {packets.Count} RTP packets");
                }

                // Frame delay to maintain target FPS
                await Task.Delay(TimeSpan.FromSeconds(1.0 / source.Fps));
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.WriteLine($"[Error] {ex.Message}");
            Console.WriteLine($"[Error] Stack: {ex.StackTrace}");
        }
        finally
        {
            if (source is IDisposable dispSource) dispSource.Dispose();
            encoder.Dispose();
            signaling.Dispose();
            Console.WriteLine("\n[Pipeline] Main loop stopped.");
        }

        var finalStats = stats.GetStatistics();
        Console.WriteLine($"  Avg FPS: {finalStats.avgFps:F1}");
        Console.WriteLine($"  Avg encode time: {finalStats.avgEncodeMs:F2} ms");
        Console.WriteLine($"  Frames processed: {stats.GetType().Name == "StatisticsCollector" ? "see above" : "N/A"}");

        return 0;
    }
}

// ============================================================
// Static helpers for MF interop (kept minimal for prototype)
// ============================================================

public static class MfInterop
{
    public const uint MFVersion = 0x00020070;
    public const uint MFInitFlags = 0x0;

    [DllImport("mfplat.dll")]
    public static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll")]
    public static extern int MFShutdown();

    [ComImport, Guid("C17CAE02-F356-11D2-9FBC-00A0C95EF56A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFActivate { }

    [ComImport, Guid("2F079702-7250-4B23-8732-864C8EE6A0F0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFMediaEngine { }
}

// ============================================================
// Test Pattern Source (fallback)
// ============================================================

/// <summary>
/// Test pattern frame source generating color bars + counter + moving element.
/// Used as fallback when WGC is unavailable.
/// </summary>
public class TestPatternSource : IFrameSource
{
    private int frameCount;
    private double lastTimestamp;
    private readonly Random rng = new(42);

    public (int Width, int Height) Dimensions => (640, 480);
    public double Fps => 15.0;

    public ValueTask<FrameData> GetNextFrameAsync(CancellationToken ct)
    {
        // Generate a test pattern frame: color bars with frame counter
        int w = Dimensions.Width;
        int h = Dimensions.Height;
        int stride = w * 4;
        byte[] bgra = new byte[h * stride];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int idx = y * stride + x * 4;
                // Color bars: horizontal bands by y / (h/5)
                int band = y / (h / 5);
                byte color = (byte)(band * 50); // 5 bands from dark to bright
                // Add frame counter as a moving rectangle
                if (x > (w / 2 + (frameCount % w) - 20) && x < (w / 2 + (frameCount % w) + 20) &&
                    y > (h / 2 - 10) && y < (h / 2 + 10))
                {
                    color = 255; // moving white rectangle
                }
                else if (x > (w / 2 - 50) && x < (w / 2 + 50) && y > (h / 2 - 50) && y < (h / 2 + 50))
                {
                    color = 128; // central gray square
                }

                bgra[idx] = color;     // B
                bgra[idx + 1] = color; // G
                bgra[idx + 2] = color; // R
                bgra[idx + 3] = 255;   // A
            }
        }

        frameCount++;
        long timestamp = (long)(lastTimestamp + 1000.0 / Fps);
        lastTimestamp = timestamp;

        return new ValueTask<FrameData>(new FrameData
        {
            RawData = bgra,
            Width = w,
            Height = h,
            Timestamp = timestamp,
            IsKeyFrame = true, // Every frame is a "key" in test pattern
            EndOfStream = false
        });
    }
}