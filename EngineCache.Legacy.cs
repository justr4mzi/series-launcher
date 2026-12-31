using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace LeonidaLauncher;

internal static partial class EngineCache
{
    // Before 2.0.2 the plain packages lived directly under engines-v1.
    // Never descend into series-202, lab sessions or optional mod profiles.
    private static string LegacyRoot => Path.Combine(LauncherFiles.Root, "engines-v1");
    private static string[] LegacyPaths()
    {
        var locks = new Stack<SafeFileHandle>();
        try
        {
            PinParents(locks);
            return Directory.EnumerateDirectories(LegacyRoot).Order(StringComparer.Ordinal).ToArray();
        }
        finally { foreach (var handle in locks) handle.Dispose(); }
    }

    private static void PinParents(Stack<SafeFileHandle> locks)
    {
        var parents = new Stack<DirectoryInfo>();
        for (var dir = new DirectoryInfo(LegacyRoot); dir != null; dir = dir.Parent) parents.Push(dir);
        foreach (var parent in parents) locks.Push(Pin(parent));
    }

    private static readonly Regex LegacyName = new(
        @"\A(?:amd(?:-131)?|nvidia(?:-vodka-(?:055|063|073|075))?)-[1-9][0-9]{7,8}\z");
    private static readonly Regex Shader = new(
        @"\A[0-9a-f]{16}\.(?:pixel\.dxil|compute\.(?:dxil|views|interface|cbvs|srvs|tsrvs|tuavs))\z");
    private static readonly HashSet<string> LegacyFiles = new(StringComparer.Ordinal)
    {
        "Grand Theft Auto 6.exe", "SeriesLauncher.Vodka.exe", "SDL3.dll", "msvcp140.dll",
        "vcruntime140.dll", "vcruntime140_1.dll", "sdl3-license.txt", "CHANGELOG.md", "LICENSE", "LICENSE.txt", "README.md",
        "D3D12/D3D12Core.dll", "D3D12/LICENSE-CODE.txt", "D3D12/LICENSE.txt", "D3D12/d3d12SDKLayers.dll",
        "dlss/LICENSE.txt", "dlss/nvngx_dlss.dll", "dlss/nvngx_dlssd.dll", "dlss/nvngx_dlssg.dll",
        "fsr/LICENSE.md", "fsr/amd_fidelityfx_framegeneration_dx12.dll", "fsr/amd_fidelityfx_loader_dx12.dll",
        "fsr/amd_fidelityfx_upscaler_dx12.dll", "licenses/D3D12MA-LICENSE.txt", "licenses/D3D12MA-NOTICES.txt",
        "licenses/VI-Ultrawide-CREDITS.txt", "scripts/get-runtimes.ps1", "source/BUILD.txt", "source/changes.patch",
        "source/larp-base.zip", "source/last_input.patch", "source/xefg.patch", "streamline/3rd-party-licenses.md",
        "streamline/license.txt", "streamline/nvngx_dlss.license.txt", "streamline/nvngx_dlssg.dll",
        "streamline/reflex.license.txt", "streamline/sl.common.dll", "streamline/sl.dlss_g.dll",
        "streamline/sl.interposer.dll", "streamline/sl.pcl.dll", "streamline/sl.reflex.dll",
        "xess/LICENSE.txt", "xess/libxell.dll", "xess/libxess.dll", "xess/libxess_fg.dll"
    };

    private static bool ShaderDir(string path) => path is "shader-replace" or "shader-replace/heap-2097152"
        or "shader-replace/nvidia-od" or "shader-replace/nvidia-od/heap-2097152"
        or "shader-replace/rt-counts" or "shader-replace/rt-counts/heap-2097152";

    // Hold the complete package open until the preview has been matched. A
    // locked file, hard link, junction or unexpected entry rejects the whole tree.
    private static Entry InspectEngine(string name, CancellationToken cancel, Entry? approved = null,string? kind=null)
    {
        if (kind==null && (!LegacyName.IsMatch(name) || !Allowed(name))) throw new IOException();
        var locks = new Stack<SafeFileHandle>();
        var directories = new Stack<DirectoryInfo>();
        var preserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<SafeFileHandle>();
        var stamp = new HashCode();
        long bytes = 0;
        int shaders = 0;
        bool xess = false;
        try
        {
            if(kind==null) PinParents(locks);
            string path=Path.Combine(kind==null?LegacyRoot:PackageRoot(kind),name);
            if(Directory.Exists(path)) Visit(new DirectoryInfo(path), "");
            else if(kind!=null) AddFile(new FileInfo(path));
            else throw new IOException();
            // Some older installations already removed the runtime binaries.
            if (kind==null && (!xess || shaders < 80)) throw new IOException();
            var entry = new Entry(name, bytes, files.Count, stamp.ToHashCode(), kind==null || kind=="Moteur"){Kind=kind};
            if (approved == null) return entry;
            if (entry != approved) throw new IOException();
            cancel.ThrowIfCancellationRequested();
            if (LauncherFiles.GameRunning()) throw new OperationCanceledException();
            var timer=System.Diagnostics.Stopwatch.StartNew();
            foreach (var file in files)
            {
                cancel.ThrowIfCancellationRequested();
                if(timer.ElapsedMilliseconds>=500)
                {
                    if(LauncherFiles.GameRunning()) throw new OperationCanceledException();
                    timer.Restart();
                }
                int delete = 1;
                if (!SetFileInformationByHandle(file, 4, ref delete, 4)) throw new IOException();
            }
            foreach (var file in files) file.Dispose();
            foreach (var dir in directories)
            {
                locks.Pop().Dispose();
                if(!preserved.Contains(dir.FullName)) dir.Delete(false);
            }
            return entry;
        }
        finally
        {
            foreach (var file in files) file.Dispose();
            foreach (var handle in locks) handle.Dispose();
        }

        void Visit(DirectoryInfo folder, string relative)
        {
            locks.Push(Pin(folder));
            directories.Push(folder);
            foreach (var child in folder.EnumerateFileSystemInfos())
            {
                cancel.ThrowIfCancellationRequested();
                if (child.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
                string path = relative.Length == 0 ? child.Name : relative + "/" + child.Name;
                if(kind=="Moteur" && (Regex.IsMatch(path,@"\A(?:native/)?(?:plugins/(?:spotify_radio(?:\.ini|\.asi)?|ExtendedShops|ambiance_vice_city\.ini)|scripts/\.data|mods/textures|\.kz-ground-3\.2|plugins/[^/]+\.ini)\z",RegexOptions.IgnoreCase)
                   || Other(name) && Regex.IsMatch(path,@"\A(?:native/)?(?:mods|plugins|scripts|\.kz-light-3\.2|\.carswap-ready|vise\.ini)\z",RegexOptions.IgnoreCase)))
                {
                    for(var parent=folder;parent!=null;parent=parent.Parent) preserved.Add(parent.FullName);
                    continue;
                }
                if(Regex.IsMatch(child.Name,@"^(data|auto-backups|torrent-engines|bindings.*|launcher\.json.*|save-slots\.json|game_scarlett_master\.exe)$",RegexOptions.IgnoreCase)) throw new IOException();
                stamp.Add(path);
                if(kind!=null)
                {
                    if(child is DirectoryInfo nested) Visit(nested,path);
                    else AddFile(child);
                    continue;
                }
                if (child is DirectoryInfo sub)
                {
                    if (!ShaderDir(path) && path is not ("D3D12" or "dlss" or "fsr" or "licenses" or "scripts" or "source" or "streamline" or "xess"))
                        throw new IOException();
                    Visit(sub, path);
                    continue;
                }
                if (ShaderDir(relative) && Shader.IsMatch(child.Name))
                {
                    if (relative == "shader-replace" && child.Name.EndsWith(".dxil", StringComparison.Ordinal)) shaders++;
                }
                else if (!LegacyFiles.Contains(path)) throw new IOException();
                xess |= path == "xess/LICENSE.txt";
                AddFile(child);
            }
        }
        void AddFile(FileSystemInfo child)
        {
                const uint readAttributes = 0x80, deleteAccess = 0x10000, openReparsePoint = 0x00200000;
                var handle = CreateFileW(child.FullName, readAttributes | (approved == null ? 0u : deleteAccess),
                    FileShare.Read, IntPtr.Zero, FileMode.Open, openReparsePoint, IntPtr.Zero);
                files.Add(handle);
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info) || info.Links != 1 ||
                    (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) != 0)
                    throw new IOException();
                long length = ((long)info.High << 32) | info.Low;
                bytes += length;
                stamp.Add(info.IdHigh); stamp.Add(info.IdLow); stamp.Add(info.Write); stamp.Add(length);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct FileDetails
    {
        public FileAttributes Attributes;
        public long Created, Access, Write;
        public uint Volume, High, Low, Links, IdHigh, IdLow;
    }
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileDetails info);
    [DllImport("kernel32.dll")]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int type, ref int value, uint size);
}
