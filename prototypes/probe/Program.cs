// Prototype A (probe only): enumerate attached monitors and H.264 video encoder MFTs.
// Purpose: check the Phase 0 assumptions on the real machine. It captures nothing
// and streams nothing. Windows Graphics Capture is a separate prototype (wgc-probe).
//
// Encoder enumeration uses three separate MFTEnumEx queries (hardware, synchronous
// software, asynchronous software) so that a software MFT cannot be reported as hardware.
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

    [StructLayout(LayoutKind.Sequential)]
    private struct MFT_REGISTER_TYPE_INFO { public Guid guidMajorType; public Guid guidSubtype; }

    // IMFAttributes (mfobjects.h). Only the slots used here are meaningful; the
    // preceding slots are declared so that vtable indices match the SDK order.
    [ComImport]
    [Guid("2CD2D921-C447-44A7-A13C-4ADABFC247E3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMFAttributes
    {
        [PreserveSig] int GetItem(in Guid key, IntPtr pValue);                       // 0
        [PreserveSig] int GetItemType(in Guid key, out int pType);                   // 1
        [PreserveSig] int CompareItem(in Guid key, IntPtr value, out int pResult);   // 2
        [PreserveSig] int Compare(IntPtr other, int matchType, out int pResult);     // 3
        [PreserveSig] int GetUINT32(in Guid key, out uint value);                    // 4
        [PreserveSig] int GetUINT64(in Guid key, out ulong value);                   // 5
        [PreserveSig] int GetDouble(in Guid key, out double value);                  // 6
        [PreserveSig] int GetGUID(in Guid key, out Guid value);                      // 7
        [PreserveSig] int GetStringLength(in Guid key, out uint length);             // 8
        [PreserveSig] int GetString(in Guid key, IntPtr buf, uint bufSize, out uint length); // 9
        [PreserveSig] int GetAllocatedString(in Guid key, out IntPtr value, out uint length); // 10
    }

    private static readonly Guid MFT_CATEGORY_VIDEO_ENCODER = new("{F79EAC7D-E545-4387-BDEE-D647D7BDE42A}");
    private static readonly Guid MFMediaType_Video = new("{73646976-0000-0010-8000-00AA00389B71}");
    private static readonly Guid MFVideoFormat_H264 = new("{34363248-0000-0010-8000-00AA00389B71}");
    private static readonly Guid MFT_TRANSFORM_CLSID_Attribute = new("{6821C42B-65A4-4E82-99BC-9A88205ECD0C}");
    private static readonly Guid MFT_ENUM_HARDWARE_URL_Attribute = new("{2FB866AC-B078-4942-AB6C-003D05CDA674}");

    private const uint MFT_ENUM_FLAG_SYNCMFT = 0x1;
    private const uint MFT_ENUM_FLAG_ASYNCMFT = 0x2;
    private const uint MFT_ENUM_FLAG_HARDWARE = 0x4;
    private const uint MF_VERSION = 0x00020070;
    private const uint COINIT_MULTITHREADED = 0x0;
    private const int RPC_E_CHANGED_MODE = unchecked((int)0x80010106);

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

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr pv);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, uint coInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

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

        Console.WriteLine("-- H.264 video encoder MFTs (one query per category) --");
        // COM: initialise MTA for this thread; only uninitialise if this call did the init.
        int coHr = CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED);
        bool comInitialised = coHr >= 0; // S_OK or S_FALSE (already initialised, counts as a ref)
        if (coHr != RPC_E_CHANGED_MODE && coHr < 0)
        {
            Console.WriteLine($"  CoInitializeEx failed: 0x{coHr:X8}");
            return 1;
        }

        int hr = MFStartup(MF_VERSION, 0);
        if (hr < 0)
        {
            Console.WriteLine($"  MFStartup failed: 0x{hr:X8}");
            if (comInitialised) CoUninitialize();
            return 1;
        }
        try
        {
            IntPtr outPtr = Marshal.AllocHGlobal(Marshal.SizeOf<MFT_REGISTER_TYPE_INFO>());
            try
            {
                Marshal.StructureToPtr(new MFT_REGISTER_TYPE_INFO
                {
                    guidMajorType = MFMediaType_Video,
                    guidSubtype = MFVideoFormat_H264
                }, outPtr, false);

                int hwCount = ProbeCategory("hardware", MFT_ENUM_FLAG_HARDWARE, outPtr);
                ProbeCategory("software-sync", MFT_ENUM_FLAG_SYNCMFT, outPtr);
                ProbeCategory("software-async", MFT_ENUM_FLAG_ASYNCMFT, outPtr);

                Console.WriteLine();
                Console.WriteLine(hwCount > 0
                    ? $"Hardware H.264 encoder MFTs reported: {hwCount}. Verify usability in Prototype A runtime test."
                    : "No hardware H.264 encoder MFT reported. Do not assume hardware encoding is available.");
            }
            finally
            {
                Marshal.FreeHGlobal(outPtr);
            }
        }
        finally
        {
            MFShutdown();
            if (comInitialised) CoUninitialize();
        }
        return 0;
    }

    // Returns the number of MFTs the query reported (or 0 on failure).
    private static int ProbeCategory(string label, uint flags, IntPtr outTypePtr)
    {
        int hr = MFTEnumEx(MFT_CATEGORY_VIDEO_ENCODER, flags, IntPtr.Zero, outTypePtr, out IntPtr ppActivate, out uint n);
        if (hr < 0)
        {
            Console.WriteLine($"  [{label}] MFTEnumEx failed: 0x{hr:X8}");
            return 0;
        }

        Console.WriteLine($"  [{label}] flags=0x{flags:X} enumeration OK, H.264 encoder MFTs: {n}");
        try
        {
            if (n == 0 || ppActivate == IntPtr.Zero) return 0;
            for (int i = 0; i < n; i++)
            {
                IntPtr activate = Marshal.ReadIntPtr(ppActivate, i * IntPtr.Size);
                if (activate == IntPtr.Zero) continue;
                try
                {
                    DescribeActivate(label, i, activate);
                }
                finally
                {
                    // MFTEnumEx returns each IMFActivate with one reference owned by the caller.
                    Marshal.Release(activate);
                }
            }
        }
        finally
        {
            // The array itself was allocated by MFTEnumEx with CoTaskMemAlloc.
            CoTaskMemFree(ppActivate);
        }
        return (int)n;
    }

    private static void DescribeActivate(string label, int index, IntPtr activate)
    {
        // Obtain an IMFAttributes view of the activate object. Releasing this RCW only drops
        // the reference created by the cast; the caller's reference is released by the caller.
        var attrs = (IMFAttributes)Marshal.GetObjectForIUnknown(activate);
        try
        {
            // The activate object does not carry MFT_FRIENDLY_NAME_Attribute (MF_E_ATTRIBUTENOTFOUND),
            // so the name is read from the MFT registry entry via MFTGetInfo, keyed by CLSID.
            string clsid = "(not available)";
            string friendly = "(name not available)";
            if (attrs.GetGUID(MFT_TRANSFORM_CLSID_Attribute, out Guid clsidValue) >= 0)
            {
                clsid = clsidValue.ToString("B");
                friendly = MftFriendlyName(clsidValue) ?? friendly;
            }
            bool hardwareMarked = attrs.GetStringLength(MFT_ENUM_HARDWARE_URL_Attribute, out _) >= 0;

            Console.WriteLine($"    [{label} #{index}] {friendly}");
            Console.WriteLine($"        CLSID: {clsid}  hardware-url-attribute: {hardwareMarked}");
        }
        finally
        {
            Marshal.ReleaseComObject(attrs);
        }
    }

    [DllImport("mfplat.dll")]
    private static extern int MFTGetInfo(in Guid clsidMFT, out IntPtr ppszName, out IntPtr ppInputTypes,
        out uint pcInputTypes, out IntPtr ppOutputTypes, out uint pcOutputTypes, IntPtr ppAttributes);

    private static string? MftFriendlyName(Guid clsid)
    {
        int hr = MFTGetInfo(clsid, out IntPtr name, out IntPtr inTypes, out _, out IntPtr outTypes, out _, IntPtr.Zero);
        try
        {
            if (hr < 0 || name == IntPtr.Zero) return null;
            return Marshal.PtrToStringUni(name);
        }
        finally
        {
            // MFTGetInfo allocates the name and the type arrays with CoTaskMemAlloc.
            if (name != IntPtr.Zero) CoTaskMemFree(name);
            if (inTypes != IntPtr.Zero) CoTaskMemFree(inTypes);
            if (outTypes != IntPtr.Zero) CoTaskMemFree(outTypes);
        }
    }

}
