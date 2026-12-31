using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace LeonidaLauncher;

internal sealed record GraphicsCard(uint Index, uint Vendor, uint Device, uint Subsystem, string Name, ulong DedicatedVideoBytes)
{
    public string Engine => Vendor switch { 0x1002 => "amd", 0x10de => "nvidia", _ => throw new NotSupportedException() };
    public string Brand => Vendor switch { 0x1002 => "AMD", _ => "NVIDIA" };
    public string? DriverVersion { get; init; }
    public bool IsRtx50 => Vendor == 0x10de && System.Text.RegularExpressions.Regex.IsMatch(Name, @"\bGeForce\s+RTX\s+50[0-9]{2}\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    public string ModelKey => $"{Vendor:x}:{Device:x}:{Subsystem:x}:{Name}";
    public string Key => $"{ModelKey}|dxgi={Index}";
}

internal sealed record GraphicsChoice(string Name, GraphicsCard? Card)
{
    public string Compact => Card is null ? Name :
        Card.Name.Replace("AMD Radeon ", "").Replace("NVIDIA GeForce ", "") +
        (Name.Contains("(GPU ") ? $" · GPU {Card.Index}" : "");
    public override string ToString() => Name;
}

internal sealed record Display(Forms.Screen Screen, string? Model = null)
{
    public string Key => Screen.DeviceName;
    public int Width => Screen.Bounds.Width;
    public int Height => Screen.Bounds.Height;
    public bool IsPrimary => Screen.Primary;
    public int RefreshHz { get; } = Hardware.RefreshRate(Screen.DeviceName);
    public string DeviceId { get; init; } = "";
    public string Preference => IsPrimary ? "" : string.IsNullOrEmpty(DeviceId) ? Key : DeviceId;
    private string Numbered => Key.Replace(@"\\.\DISPLAY", "Écran ");
    public string Compact => (IsPrimary ? "Principal" : Numbered) + (RefreshHz > 1 ? $" · {RefreshHz} Hz" : "");
    public string Label
    {
        get
        {
            string name = IsPrimary ? $"{Numbered} — {Compact}" : Compact;
            return string.IsNullOrWhiteSpace(Model) ? $"{name} ({Width} × {Height})" : $"{name} ({Model})";
        }
    }
    public override string ToString() => Label;
}

internal sealed record SizeChoice(int Width, int Height)
{
    public string Key => $"{Width}x{Height}";
    public bool Is1080p => Width == 1920 && Height == 1080;
    public bool Is1440p => Width == 2560 && Height == 1440;
    public override string ToString() => $"{Width} × {Height}";
}

internal sealed record MemoryInfo(ulong RamMiB, ulong CommitMiB, ulong LimitMiB, ulong? MaxPageMiB, bool Managed)
{
    public bool Warn => !Managed && MaxPageMiB is ulong max && RamMiB < 56 * 1024 && max < 56 * 1024 - RamMiB;

    public static MemoryInfo FromSettings(ulong ram, ulong used, ulong limit, string[]? settings)
    {
        ulong maximum = 0;
        if (settings is null) return new(ram, used, limit, null, false);
        foreach (string entry in settings)
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;
            var parts = entry.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !uint.TryParse(parts[^2], out uint min) || !uint.TryParse(parts[^1], out uint max) || max < min)
                return new(ram, used, limit, null, false);
            // Windows can manage a specific volume even when global automatic management is off.
            if (max == 0) return new(ram, used, limit, null, true);
            maximum += max;
        }
        return new(ram, used, limit, maximum, false);
    }

    public string Summary => $"RAM={RamMiB} MiB; commit={CommitMiB}/{LimitMiB} MiB; pagefile max=" +
        (Managed ? "Windows" : MaxPageMiB is ulong max ? $"{max} MiB" : "?");
}

internal static class Hardware
{
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct CurrentMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(184)] public uint Frequency;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern bool ReadMode(string device, int number, ref CurrentMode mode);

    internal static int RefreshRate(string device)
    {
        var mode = new CurrentMode { Size = (ushort)Marshal.SizeOf<CurrentMode>() };
        return ReadMode(device, -1, ref mode) && mode.Frequency is > 1 and < 2000
            ? (int)mode.Frequency : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInfo
    {
        public uint Size;
        public nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache,
            KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public uint HandleCount, ProcessCount, ThreadCount;
    }

    [DllImport("psapi.dll")]
    private static extern bool GetPerformanceInfo(out PerformanceInfo info, uint size);

    public static MemoryInfo? Memory()
    {
        if (!GetPerformanceInfo(out var info, (uint)Marshal.SizeOf<PerformanceInfo>()) || info.PageSize == 0) return null;
        ulong MiB(nuint pages) => (ulong)pages * info.PageSize >> 20;
        string[]? settings = null;
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management");
            settings = key?.GetValue("PagingFiles") as string[];
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException) { }
        return MemoryInfo.FromSettings(MiB(info.PhysicalTotal), MiB(info.CommitTotal), MiB(info.CommitLimit), settings);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayPath
    {
        public long SourceAdapter;
        public uint SourceId, SourceMode, SourceFlags;
        // DISPLAYCONFIG_PATH_TARGET_INFO starts at offset 20 and uses 4-byte alignment.
        public uint TargetAdapterLow;
        public int TargetAdapterHigh;
        public uint TargetId, TargetMode, OutputTechnology, Rotation, Scaling;
        public uint RefreshNumerator, RefreshDenominator, ScanLineOrdering, Available, TargetFlags;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct DisplayNameHeader
    {
        public uint Type, Size, AdapterLow;
        public int AdapterHigh;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplaySourceName
    {
        public DisplayNameHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string GdiName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayTargetName
    {
        public DisplayNameHeader Header;
        public uint Flags, OutputTechnology;
        public ushort EdidManufacturer, EdidProduct;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] DisplayPath[] entries, ref uint modes, IntPtr modeInfo, IntPtr topology);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int GetDisplaySourceName(ref DisplaySourceName name);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int GetDisplayTargetName(ref DisplayTargetName name);

    public static Dictionary<string, string> MonitorNames() => MonitorNames(out _);

    public static Dictionary<string, string> MonitorNames(out Dictionary<string, string> deviceIds)
    {
        deviceIds = new(StringComparer.OrdinalIgnoreCase);
        const uint activePaths = 2;
        const int bufferTooSmall = 122;
        const int modeInfoSize = 64; // sizeof(DISPLAYCONFIG_MODE_INFO)
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(activePaths, out uint count, out uint modes) != 0 || count == 0) break;
            var paths = new DisplayPath[count];
            IntPtr modeInfo = Marshal.AllocHGlobal(checked((int)modes * modeInfoSize));
            int status;
            try { status = QueryDisplayConfig(activePaths, ref count, paths, ref modes, modeInfo, IntPtr.Zero); }
            finally { Marshal.FreeHGlobal(modeInfo); }
            if (status == bufferTooSmall) continue;
            if (status != 0) break;
            for (int i = 0; i < count; i++)
            {
                var path = paths[i];
                var source = new DisplaySourceName { Header = new DisplayNameHeader
                {
                    Type = 1, Size = (uint)Marshal.SizeOf<DisplaySourceName>(), Id = path.SourceId,
                    AdapterLow = (uint)path.SourceAdapter, AdapterHigh = (int)(path.SourceAdapter >> 32)
                } };
                var target = new DisplayTargetName { Header = new DisplayNameHeader
                {
                    Type = 2, Size = (uint)Marshal.SizeOf<DisplayTargetName>(), Id = path.TargetId,
                    AdapterLow = path.TargetAdapterLow, AdapterHigh = path.TargetAdapterHigh
                } };
                if (GetDisplaySourceName(ref source) != 0 || GetDisplayTargetName(ref target) != 0 ||
                    string.IsNullOrWhiteSpace(source.GdiName)) continue;
                if (!string.IsNullOrWhiteSpace(target.DevicePath))
                    deviceIds.TryAdd(source.GdiName, target.DevicePath);
                if (string.IsNullOrWhiteSpace(target.FriendlyName)) continue;
                string model = target.FriendlyName.Trim();
                if (!names.TryAdd(source.GdiName, model) && !names[source.GdiName].Contains(model, StringComparison.OrdinalIgnoreCase))
                    names[source.GdiName] += " / " + model;
            }
            break;
        }
        return names;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint threadId);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyExW(uint code, uint mapType, IntPtr layout);

    public static bool IsAzerty()
    {
        IntPtr layout = GetKeyboardLayout(0);
        return MapVirtualKeyExW(0x11, 3, layout) == 'Z' && MapVirtualKeyExW(0x1e, 3, layout) == 'Q' &&
               MapVirtualKeyExW(0x1f, 3, layout) == 'S' && MapVirtualKeyExW(0x20, 3, layout) == 'D';
    }

    [StructLayout(LayoutKind.Sequential, Size = 16)]
    private struct XInputState { }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out XInputState state);

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public IntPtr Handle;
        public uint Type;
    }

    // RID_DEVICE_INFO, with the HID variant of its native union.
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct RawHidInfo
    {
        [FieldOffset(0)] public uint Size;
        [FieldOffset(8)] public uint Vendor;
        [FieldOffset(12)] public uint Product;
        [FieldOffset(20)] public ushort UsagePage;
        [FieldOffset(22)] public ushort Usage;
    }

    [DllImport("user32.dll")]
    private static extern uint GetRawInputDeviceList([Out] RawInputDevice[]? devices, ref uint count, uint entrySize);

    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")]
    private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, ref RawHidInfo info, ref uint size);

    public static string? ConnectedController()
    {
        if (HasPlayStationController()) return "playstation";
        for (uint slot = 0; slot < 4; slot++)
            if (XInputGetState(slot, out _) == 0) return "xbox";
        return null;
    }

    internal static bool HasDualSense() => HasPlayStationController(true);
    internal static bool HasDualSenseEdge() => HasPlayStationController(true,true);
    private static bool HasPlayStationController(bool dualSenseOnly=false,bool edgeOnly=false)
    {
        const uint hidDevice = 2;
        const uint deviceInfo = 0x2000000B;
        uint entrySize = (uint)Marshal.SizeOf<RawInputDevice>();
        uint infoSize = (uint)Marshal.SizeOf<RawHidInfo>();
        for (int attempt = 0; attempt < 2; attempt++)
        {
            uint count = 0;
            if (GetRawInputDeviceList(null, ref count, entrySize) == uint.MaxValue || count == 0) return false;
            var devices = new RawInputDevice[count];
            uint filled = GetRawInputDeviceList(devices, ref count, entrySize);
            if (filled == uint.MaxValue) continue; // A device can arrive between calls.
            for (int i = 0; i < filled; i++)
            {
                if (devices[i].Type != hidDevice) continue;
                var info = new RawHidInfo { Size = infoSize };
                uint size = infoSize;
                if (GetRawInputDeviceInfo(devices[i].Handle, deviceInfo, ref info, ref size) != uint.MaxValue &&
                    info.UsagePage == 1 && info.Usage is 4 or 5 && info.Vendor == 0x054C &&
                    (info.Product==0x0DF2 || (!edgeOnly && info.Product==0x0CE6) ||
                    (!dualSenseOnly && info.Product is 0x05C4 or 0x09CC or 0x0BA0)))
                    return true;
            }
            return false;
        }
        return false;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory2(uint flags, in Guid iid, out IntPtr factory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
        public uint Vendor, Device, Subsystem, Revision;
        public nuint DedicatedVideo, DedicatedSystem, SharedSystem;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapter(IntPtr self, uint index, uint preference, in Guid iid, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDescription(IntPtr self, out AdapterDescription description);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CheckInterfaceSupport(IntPtr self, in Guid iid, out ulong version);

    private static string? DriverPackage(IntPtr adapter)
    {
        // IDXGIAdapter::CheckInterfaceSupport(IID_IDXGIDevice), as in the AMD cache identity.
        var iid = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        if (Method<CheckInterfaceSupport>(adapter, 9)(adapter, in iid, out ulong version) < 0 || version == 0)
            return null;
        return FormattableString.Invariant($"{version >> 48}.{(ushort)(version >> 32)}.{(ushort)(version >> 16)}.{(ushort)version}");
    }

    private static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

    public static List<GraphicsCard> Cards() => EnumerateCards(out _);
    internal static string? OnlyEngine()
    {
        try
        {
            var cards=EnumerateCards(out bool complete);
            return complete && cards.Count>0 && cards.TrueForAll(c=>c.Vendor==cards[0].Vendor) ? cards[0].Engine : null;
        }
        catch(Exception) { return null; }
    }

    private static List<GraphicsCard> EnumerateCards(out bool complete)
    {
        complete=false;
        var result = new List<GraphicsCard>();
        var factoryId = new Guid("c1b6694f-ff09-44a9-b03c-77900a0a1d17");
        var adapterId = new Guid("29038f61-3839-4626-91fd-086879011a05");
        if (CreateDXGIFactory2(0, in factoryId, out IntPtr factory) < 0)
            return result;

        try
        {
            // Same order as LARP: IDXGIFactory6::EnumAdapterByGpuPreference, HIGH_PERFORMANCE.
            var enumerate = Method<EnumAdapter>(factory, 29);
            bool failed=false;
            for (uint index = 0; ; index++)
            {
                int hr=enumerate(factory,index,2,in adapterId,out IntPtr adapter);
                if(hr<0) { complete=!failed && hr==unchecked((int)0x887A0002); break; }
                try
                {
                    // IDXGIAdapter1::GetDesc1.
                    if (Method<GetDescription>(adapter, 10)(adapter, out var desc) < 0) { failed=true; continue; }
                    if ((desc.Flags & 2) == 0 && desc.Vendor is 0x1002 or 0x10de)
                        result.Add(new GraphicsCard(index, desc.Vendor, desc.Device, desc.Subsystem, desc.Name.Trim(), (ulong)desc.DedicatedVideo)
                            { DriverVersion = DriverPackage(adapter) });
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
        return result;
    }
}
