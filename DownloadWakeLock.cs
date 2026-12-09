using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LeonidaLauncher;

internal sealed class DownloadWakeLock : IDisposable
{
    private const int SystemRequired = 1;
    private readonly SafeFileHandle handle;

    private DownloadWakeLock(SafeFileHandle handle) => this.handle = handle;

    public static DownloadWakeLock? Acquire()
    {
        IntPtr message = Marshal.StringToHGlobalUni("Le lanceur termine le téléchargement BitTorrent du jeu.");
        try
        {
            var handle = PowerCreateRequest(new ReasonContext { Flags = 1, Message = message });
            if (!handle.IsInvalid && PowerSetRequest(handle, SystemRequired)) return new(handle);
            handle.Dispose();
            return null;
        }
        finally { Marshal.FreeHGlobal(message); }
    }

    public void Dispose()
    {
        if (handle.IsClosed) return;
        PowerClearRequest(handle, SystemRequired);
        handle.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ReasonContext
    {
        public uint Version, Flags;
        public IntPtr Message;
        // The native union also supports a localized reason and is larger than a pointer.
        public uint ReasonId, StringCount;
        public IntPtr LocalizedStrings;
    }

    [DllImport("kernel32.dll")]
    private static extern SafeFileHandle PowerCreateRequest(in ReasonContext context);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PowerSetRequest(SafeFileHandle handle, int type);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PowerClearRequest(SafeFileHandle handle, int type);
}
