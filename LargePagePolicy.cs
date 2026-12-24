using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class LargePagePolicy
{
    internal static bool Supported => Hardware.Memory()?.RamMiB > 16 * 1024;
    [DllImport("kernel32.dll")]
    private static extern bool GetPhysicallyInstalledSystemMemory(out ulong kib);

    internal static ulong InstalledMiB() => GetPhysicallyInstalledSystemMemory(out ulong kib)
        ? kib / 1024 : Hardware.Memory()?.RamMiB ?? 0;

    internal static bool Recommend(ulong installedMiB, bool enabled, bool seen) =>
        installedMiB >= 32 * 1024 && !enabled && !seen;
    internal static bool Elevated
    {
        get
        {
            using var user = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [DllImport("advapi32.dll")]
    private static extern bool GetTokenInformation(IntPtr token, int type, byte[]? data, int length, out int needed);

    internal static bool TokenHasRight()
    {
        using var user = WindowsIdentity.GetCurrent();
        if (!LookupPrivilegeValue(null, "SeLockMemoryPrivilege", out long wanted)) return false;
        const int TokenPrivileges = 3;
        GetTokenInformation(user.Token, TokenPrivileges, null, 0, out int length);
        if (length < 4 || length > 65536) return false;
        var buffer = new byte[length];
        if (!GetTokenInformation(user.Token, TokenPrivileges, buffer, length, out int used)) return false;
        // A disabled privilege in the session can be enabled by the engine.
        for (int i = 4; i + 12 <= used; i += 12)
            if (BitConverter.ToInt64(buffer,i) == wanted && (BitConverter.ToUInt32(buffer,i+8) & 4) == 0) return true;
        return false;
    }

    internal static void Configure(IDictionary<string,string?> env, bool enabled, bool assigned)
    {
        env["LARP_LARGE_PAGES"] = env["LARP_GUEST_LARGE_PAGES"] = enabled ? "auto" : "0";
        const string key = "MIMALLOC_ALLOW_LARGE_OS_PAGES";
        if (enabled && assigned) env[key] = "1";
        else env.Remove(key);
    }

    internal static string Sid
    {
        get
        {
            using var user = WindowsIdentity.GetCurrent();
            return user.User?.Value ?? throw new InvalidOperationException();
        }
    }

    // Only the in-memory LSA helper runs elevated. Capture the caller before UAC,
    // which can use a different account. No path or SID comes from settings.
    internal static async Task<bool> ChangeAsync(bool remove)
    {
        if (LauncherFiles.IsolatedProfile || Elevated) throw new InvalidOperationException();
        string script = Helper.Replace("@SID@", Sid).Replace("@REMOVE@", remove ? "true" : "false");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = Environment.SystemDirectory, UseShellExecute = true, Verb = "runas",
            Arguments = "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script))
        };
        using var child = Process.Start(start) ?? throw new InvalidOperationException();
        await child.WaitForExitAsync();
        return child.ExitCode switch { 20 => true, 21 => false, _ => throw new InvalidOperationException() };
    }

    // Adapted from larp-more-better 82a3657a, launcher/tools/enable-large-pages.ps1.
    // 20 = changed; 21 = no change. Never claim a pre-existing assignment.
    internal const string Helper = """
        $ErrorActionPreference = 'Stop'
        Add-Type -TypeDefinition @'
        using System;
        using System.Security.Principal;
        using System.Runtime.InteropServices;
        public static class SeriesPages {
            [StructLayout(LayoutKind.Sequential)] struct Attributes {
                public uint length; public IntPtr root, name; public uint flags; public IntPtr descriptor, qos;
            }
            [StructLayout(LayoutKind.Sequential)] struct Text {
                public ushort length, maximum; public IntPtr buffer;
            }
            [DllImport("advapi32.dll")] static extern uint LsaOpenPolicy(IntPtr host,ref Attributes attributes,uint access,out IntPtr policy);
            [DllImport("advapi32.dll")] static extern uint LsaEnumerateAccountRights(IntPtr policy,byte[] sid,out IntPtr rights,out uint count);
            [DllImport("advapi32.dll")] static extern uint LsaAddAccountRights(IntPtr policy,byte[] sid,ref Text right,uint count);
            [DllImport("advapi32.dll")] static extern uint LsaRemoveAccountRights(IntPtr policy,byte[] sid,byte all,ref Text right,uint count);
            [DllImport("advapi32.dll")] static extern uint LsaFreeMemory(IntPtr ptr);
            [DllImport("advapi32.dll")] static extern uint LsaClose(IntPtr policy);
            public static int Apply(string id,bool remove) {
                var user=new SecurityIdentifier(id);
                byte[] sid=new byte[user.BinaryLength];
                user.GetBinaryForm(sid,0);
                var attr=new Attributes();
                attr.length=(uint)Marshal.SizeOf(attr);
                IntPtr policy;
                if(LsaOpenPolicy(IntPtr.Zero,ref attr,remove?0x800u:0x810u,out policy)!=0) return 1;
                const string key="SeLockMemoryPrivilege";
                try {
                    IntPtr rights; uint count;
                    uint status=LsaEnumerateAccountRights(policy,sid,out rights,out count);
                    bool exists=false;
                    if(status==0) {
                        try {
                            for(int i=0;i<count;i++) {
                                var t=(Text)Marshal.PtrToStructure(IntPtr.Add(rights,i*Marshal.SizeOf(typeof(Text))),typeof(Text));
                                if(Marshal.PtrToStringUni(t.buffer,t.length/2)==key) exists=true;
                            }
                        } finally { LsaFreeMemory(rights); }
                    } else if(status!=0xc0000034u) return 2;
                    if(exists!=remove) return 21;
                    var right=new Text { length=(ushort)(key.Length*2),maximum=(ushort)(key.Length*2+2),buffer=Marshal.StringToHGlobalUni(key) };
                    try {
                        status=remove?LsaRemoveAccountRights(policy,sid,0,ref right,1):LsaAddAccountRights(policy,sid,ref right,1);
                        return status==0?20:3;
                    } finally { Marshal.FreeHGlobal(right.buffer); }
                } finally { LsaClose(policy); }
            }
        }
        '@
        exit [SeriesPages]::Apply('@SID@',$@REMOVE@)
        """;
}
