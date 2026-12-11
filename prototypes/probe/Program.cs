// Prototype A (probe only): enumerate attached monitors and H.264 encoder MFTs.
// Purpose: check the Phase 0 assumptions on the real machine. It captures nothing
// and streams nothing. Windows Graphics Capture is a separate prototype (not done here).
using System.Runtime.InteropServices;

namespace AlkingDuo.Probe;

internal static class Program
{
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT lprcMonitor, IntPtr dwData);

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

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("mfplat.dll")]
    private static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll")]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll")]
    private static extern int MFTEnumEx(Guid guidCategory, uint flags, IntPtr inputType, IntPtr outputType,
        out IntPtr ppActivate, out uint pcMFTActivate);

    private static readonly Guid MFT_CATEGORY_VIDEO_ENCODER = new("{F79EAC7D-E545-4387-BDEE-D647D7BDE42A}");
    private const uint MFT_ENUM_FLAG_HARDWARE = 0x4;
    private const uint MFT_ENUM_FLAG_SYNCMFT = 0x1;
    private const uint MFT_ENUM_FLAG_ASYNCMFT = 0x2;
    private const uint MF_VERSION = 0x00020070;

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr pv);

    private static int Main()
    {
        Console.WriteLine("== Alking Duo probe (Phase 0, Prototype A) ==");
        Console.WriteLine($"OS: {Environment.OSVersion}");
        Console.WriteLine($"Process: {(Environment.Is64BitProcess ? "x64" : "x86")}");
        Console.WriteLine();

        Console.WriteLine("-- Monitors --");
        int count = 0;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr data) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfoW(hMon, ref info))
            {
                int w = info.rcMonitor.Right - info.rcMonitor.Left;
                int h = info.rcMonitor.Bottom - info.rcMonitor.Top;
                bool primary = (info.dwFlags & 1) != 0;
                Console.WriteLine($"  {info.szDevice}: {w}x{h} at ({info.rcMonitor.Left},{info.rcMonitor.Top}){(primary ? " [primary]" : "")}");
                count++;
            }
            return true;
        }, IntPtr.Zero);
        Console.WriteLine($"  total: {count}");
        Console.WriteLine();

        Console.WriteLine("-- H.264 video encoder MFTs --");
        int hr = MFStartup(MF_VERSION, 0);
        if (hr < 0)
        {
            Console.WriteLine($"  MFStartup failed: 0x{hr:X8}");
            return 1;
        }
        try
        {
            ProbeEncoders("hardware", MFT_ENUM_FLAG_HARDWARE | MFT_ENUM_FLAG_SYNCMFT | MFT_ENUM_FLAG_ASYNCMFT);
            ProbeEncoders("software", MFT_ENUM_FLAG_SYNCMFT);
        }
        finally
        {
            MFShutdown();
        }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MFT_REGISTER_TYPE_INFO { public Guid guidMajorType; public Guid guidSubtype; }

    private static readonly Guid MFMediaType_Video = new("{73646976-0000-0010-8000-00AA00389B71}");
    private static readonly Guid MFVideoFormat_H264 = new("{34363248-0000-0010-8000-00AA00389B71}");

    private static void ProbeEncoders(string label, uint flags)
    {
        // Filter by output type H.264 so only H.264 encoders are counted.
        var outInfo = new MFT_REGISTER_TYPE_INFO { guidMajorType = MFMediaType_Video, guidSubtype = MFVideoFormat_H264 };
        IntPtr outPtr = Marshal.AllocHGlobal(Marshal.SizeOf<MFT_REGISTER_TYPE_INFO>());
        try
        {
            Marshal.StructureToPtr(outInfo, outPtr, false);
            ProbeEncodersWithFilter(label, flags, outPtr);
        }
        finally
        {
            Marshal.FreeHGlobal(outPtr);
        }
    }

    private static void ProbeEncodersWithFilter(string label, uint flags, IntPtr outPtr)
    {
        int hr = MFTEnumEx(MFT_CATEGORY_VIDEO_ENCODER, flags, IntPtr.Zero, outPtr, out IntPtr ppActivate, out uint n);
        if (hr < 0)
        {
            Console.WriteLine($"  [{label}] MFTEnumEx failed: 0x{hr:X8}");
            return;
        }
        Console.WriteLine($"  [{label}] H.264 encoder MFTs found: {n}");
        if (n > 0 && ppActivate != IntPtr.Zero)
        {
            // Each element is an IMFActivate*; reading the friendly name needs COM vtable
            // calls, which the capture prototype will add. Only the count is reported here.
            CoTaskMemFree(ppActivate);
        }
    }
}
