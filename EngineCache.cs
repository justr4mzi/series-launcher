using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace LeonidaLauncher;

internal static partial class EngineCache
{
    public static string Current(uint vendor) => vendor switch
    {
        0x1002 => "amd-hustler-1.1", 0x10de => "nvidia-vodka-090", _ => throw new NotSupportedException()
    };

    private static bool Allowed(string name)
    {
        bool Started(string dir,string marker,string? hash=null)
        {
            string path=Path.Combine(LauncherFiles.Cache,dir,marker);
            if(!File.Exists(path)) return false;
            using var cache=Pin(new DirectoryInfo(LauncherFiles.Cache));
            using var folder=Pin(new DirectoryInfo(Path.GetDirectoryName(path)!));
            var file=new FileInfo(path);
            return !file.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                (hash==null || file.Length<=128 && File.ReadAllText(path).Trim()==hash);
        }
        bool amd=Started(Current(0x1002),"hustler11.started");
        bool nv=Started("nvidia-tequila","tequila.started",Tequila.Hash);
        if(name.StartsWith("amd",StringComparison.OrdinalIgnoreCase)) return amd;
        if(name.StartsWith("nvidia",StringComparison.OrdinalIgnoreCase))
            return nv && !(LauncherFiles.Load().LegacyNvidia && name.StartsWith("nvidia-vodka-09",StringComparison.OrdinalIgnoreCase))
                && !name.Equals("nvidia-tequila",StringComparison.OrdinalIgnoreCase);
        return amd || nv;
    }
    internal static void Automatic(string engine,CancellationToken cancel)
    {
        try
        {
            if(engine is not ("amd" or "nvidia") || LauncherFiles.GameRunning() || !Allowed(engine)) return;
            var packages=new DirectoryInfo(Path.Combine(LauncherFiles.Root,"packages"));
            if(packages.Exists && !cancel.IsCancellationRequested)
            {
                using var root=Pin(new DirectoryInfo(LauncherFiles.Root));
                using var folder=Pin(packages);
                long freed=LauncherFiles.Packages.Clean(engine);
                if(freed>0)
                {
                    Directory.CreateDirectory(LauncherFiles.Logs);
                    File.AppendAllText(Path.Combine(LauncherFiles.Logs,"nettoyage.log"),
                        $"{DateTime.Now:s} Archives moteur : {freed} octets libérés ({Format(freed)})\r\n");
                }
            }
            var scan=Scan(cancel);
            foreach(var entry in scan.Entries)
            {
                if(cancel.IsCancellationRequested || !Allowed(engine) || LauncherFiles.GameRunning()) break;
                if((entry.Engine || entry.Kind==null) && !entry.Name.StartsWith(engine,StringComparison.OrdinalIgnoreCase)) continue;
                var result=Remove(new([entry],0,false),new Progress<double>(),cancel);
                if(result.Removed==0 && result.Bytes==0) continue;
                Directory.CreateDirectory(LauncherFiles.Logs);
                File.AppendAllText(Path.Combine(LauncherFiles.Logs,"nettoyage.log"),
                    $"{DateTime.Now:s} {entry.Label} : {result.Bytes} octets libérés ({Format(result.Bytes)})\r\n");
            }
        }
        catch(Exception ex) when(Unavailable(ex) || ex is OperationCanceledException) { }
    }
    private static bool Eligible(string name) => Regex.IsMatch(name,@"\A(?:amd|nvidia|intel)(?:-[\w.-]+)?\z",RegexOptions.IgnoreCase)
        && Allowed(name) && !new uint[] { 0x1002, 0x10de }.Any(v => Current(v).Equals(name, StringComparison.OrdinalIgnoreCase));

    public static string Format(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):N2} Gio",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):N1} Mio",
        >= 1024 => $"{bytes / 1024.0:N1} Kio",
        _ => $"{bytes} o"
    };

    internal sealed record Entry(string Name, long Bytes, int Files, int Stamp, bool Engine = false)
    {
        public string Size => Format(Bytes);
        public string? Kind {get;init;}
        public string Label => (Kind ?? (Engine ? "Moteur" : "Cache")) + " · " + Name;
    }
    internal sealed record Inventory(List<Entry> Entries, int Skipped, bool Running)
    {
        public long Bytes => Entries.Sum(e => e.Bytes);
    }
    internal sealed record Result(long Bytes, int Removed, int Skipped, bool Running);

    private static bool Unavailable(Exception e) => e is IOException or UnauthorizedAccessException or Win32Exception;

    public static Inventory Scan(CancellationToken cancel)
    {
        var found = new List<Entry>();
        int skipped = 0;
        if (LauncherFiles.GameRunning()) return new(found, 0, true);
        try
        {
        foreach (var path in Directory.Exists(LauncherFiles.Cache)?Directory.GetDirectories(LauncherFiles.Cache):Array.Empty<string>())
        {
            string name=Path.GetFileName(path);
            cancel.ThrowIfCancellationRequested();
            if (!Eligible(name) || !Directory.Exists(Path.Combine(LauncherFiles.Cache, name))) continue;
            try { found.Add(Inspect(name, cancel)); }
            catch (Exception ex) when (Unavailable(ex)) { skipped++; }
        }
            ScanPackages(found,cancel);
        }
        catch(Exception ex) when(Unavailable(ex)) { skipped++; }
        try
        {
            if (Directory.Exists(LegacyRoot))
            {
                foreach (var path in LegacyPaths())
                {
                    cancel.ThrowIfCancellationRequested();
                    string name = Path.GetFileName(path);
                    if (!LegacyName.IsMatch(name) || !Allowed(name)) continue;
                    try { found.Add(InspectEngine(name, cancel)); }
                    catch (Exception ex) when (Unavailable(ex)) { skipped++; }
                }
            }
        }
        catch (Exception ex) when (Unavailable(ex)) { skipped++; }
        return new(found, skipped, false);
    }

    public static Result Remove(Inventory preview, IProgress<double> progress, CancellationToken cancel)
    {
        int removed = 0, files = 0;
        long bytes = 0;
        int total = Math.Max(1, preview.Entries.Sum(e => e.Files));
        var timer = Stopwatch.StartNew();
        bool running = false;
        foreach (var item in preview.Entries)
        {
            if (cancel.IsCancellationRequested || (running = LauncherFiles.GameRunning())) break;
            try
            {
                if (item.Engine || item.Kind!=null)
                {
                    if(item.Kind!=null) InspectPackage(item.Name,item.Kind,cancel,item);
                    else InspectEngine(item.Name, cancel, item);
                    bytes += item.Bytes;
                    files += item.Files;
                    removed++;
                    progress.Report((double)files / total);
                    continue;
                }
                if (!Eligible(item.Name)) continue;
                // Recheck the entire tree after confirmation. A changed, mixed or
                // inaccessible cache is left alone. No recursive Directory.Delete.
                if (Inspect(item.Name, cancel) != item) continue;
                running = LauncherFiles.GameRunning();
                if (running) break;
                Walk(item.Name, cancel, file =>
                {
                    if (timer.ElapsedMilliseconds >= 1500)
                    {
                        running = LauncherFiles.GameRunning();
                        if (running) throw new OperationCanceledException();
                        timer.Restart();
                    }
                    long length = file.Length;
                    file.Delete();
                    bytes += length;
                    if (++files % 512 == 0) progress.Report((double)files / total);
                }, remove: true);
                removed++;
            }
            catch (OperationCanceledException) { running |= LauncherFiles.GameRunning(); break; }
            catch (Exception ex) when (Unavailable(ex)) { /* Locked or changed: allow a later retry. */ }
        }
        return new(bytes, removed, preview.Entries.Count - removed, running);
    }

    private static Entry Inspect(string name, CancellationToken cancel)
    {
        long bytes = 0;
        int count = 0;
        var stamp = new HashCode();
        Walk(name, cancel, file =>
        {
            count++;
            bytes += file.Length;
            stamp.Add(file.FullName);
            stamp.Add(file.Length);
            stamp.Add(file.LastWriteTimeUtc.Ticks);
        }, remove: false);
        return new(name, bytes, count, stamp.ToHashCode());
    }

    private enum Level { Root, Images, Storage, Pipelines, Shaders, Blobs, ShaderBucket, BlobBucket, Packs, Pack, Base, Collection, Pc, Own }
    private static readonly Regex BlobFolder = new(@"\Ablobs-windows-v1-[0-9a-f]{64}-[0-9a-f]{16}-plain\z", RegexOptions.Compiled);
    private static bool Hex(string value, int length) => value.Length == length && !value.AsSpan().ContainsAnyExcept("0123456789abcdef");
    private static Level Child(Level parent, string name) => (parent, name) switch
    {
        (Level.Root,"base")=>Level.Base,
        (Level.Root,"pack")=>Level.Packs,
        (Level.Packs,_) when Regex.IsMatch(name,@"\A[\da-fA-F]{32}\z")=>Level.Pack,
        (Level.Pack,_) when Regex.IsMatch(name,@"\Acollect-[\da-fA-F]{32}\z")=>Level.Collection,
        (Level.Collection,"images")=>Level.Images,
        (Level.Collection,"dstorage")=>Level.Storage,
        (Level.Collection,"pipelines")=>Level.Pipelines,
        (Level.Pipelines,"pc")=>Level.Pc,
        (Level.Pc,"own")=>Level.Own,
        (Level.Root, "images") => Level.Images,
        (Level.Root, "dstorage") => Level.Storage,
        (Level.Root, "pipelines") => Level.Pipelines,
        (Level.Root, "shaders") => Level.Shaders,
        (Level.Pipelines, _) when BlobFolder.IsMatch(name) || Regex.IsMatch(name,@"\Ablobs-win-[a-f0-9]{32}\z") => Level.Blobs,
        (Level.Shaders, _) when Hex(name, 2) => Level.ShaderBucket,
        (Level.Blobs, _) when Hex(name, 2) => Level.BlobBucket,
        _ => throw new IOException("Dossier non reconnu.")
    };

    private static bool Known(Level level, string file) => level switch
    {
        Level.Images => file.Length == 31 && file.StartsWith("larp-image-", StringComparison.Ordinal) &&
            file.EndsWith(".dll", StringComparison.Ordinal) && Hex(file.Substring(11, 16), 16),
        Level.Storage => file is "data.bin" or "index.bin" or "series-ranges-v1.bin",
        Level.Root => file is "series-500.started" or "series-prepared-v2.txt" or "created.lock" or "hustler.started" or "series3.started" or "preparation.lock",
        Level.Base => file is "render.pack" or "render.pipelines",
        Level.Pack => Regex.IsMatch(file,@"\Arender-(?:beta7|series-\d+)\.(?:pack(?:\.ready)?|pipelines)\z"),
        Level.Collection => file=="family.txt",
        Level.Pc => file is "created-shaders.bin" or "created.bin" or "drawn.bin" or "pipelines.bin" or "pipelines.list" or "places.bin" or "programs-wanted.bin",
        Level.Own => Shader.IsMatch(file),
        Level.Pipelines => file is "created-pipelines.bin" or "created-shaders.bin" or "drawn-pipelines.txt" or "quad-pipelines.txt" or "created.lock" or "attempted-created-pipelines.bin" or "attempted-quad-pipelines.txt",
        Level.Blobs => file is "warm-manifest-v1.bin" or "blobs.data" or "blobs.index" or "blobs.lock" or "blobs.imported" ||
            Regex.IsMatch(file,@"\Awarm-manifest-v1-[a-f0-9]{64}\.bin\z"),
        Level.ShaderBucket => Hex(file, 62),
        Level.BlobBucket => Hex(file, 30),
        _ => false
    };

    private static void Walk(string name, CancellationToken cancel, Action<FileInfo> visit, bool remove)
    {
        if (!Eligible(name)) throw new IOException();
        var cache = new DirectoryInfo(LauncherFiles.Cache);
        var parents = new Stack<DirectoryInfo>();
        for (var dir = cache; dir != null; dir = dir.Parent) parents.Push(dir);
        var locks = new Stack<SafeFileHandle>();
        try
        {
            foreach (var dir in parents) locks.Push(Pin(dir));
            Traverse(new DirectoryInfo(Path.Combine(cache.FullName, name)), Level.Root);
        }
        finally { foreach (var handle in locks) handle.Dispose(); }

        void Traverse(DirectoryInfo dir, Level level)
        {
            using (Pin(dir))
            {
                foreach (var entry in dir.EnumerateFileSystemInfos())
                {
                    cancel.ThrowIfCancellationRequested();
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
                    if (entry is DirectoryInfo sub) Traverse(sub, Child(level, sub.Name));
                    else if (entry is FileInfo file && Known(level, file.Name)) visit(file);
                    else throw new IOException("Fichier non reconnu.");
                }
            }
            if (remove) dir.Delete(recursive: false);
        }
    }

    // Open the directory itself, without following a junction. Keep parents open
    // without FILE_SHARE_DELETE so they cannot be renamed underneath the walk.
    private static SafeFileHandle Pin(DirectoryInfo dir)
    {
        const uint backupSemantics = 0x02000000, openReparsePoint = 0x00200000;
        var handle = CreateFileW(dir.FullName, 0, FileShare.ReadWrite, IntPtr.Zero, FileMode.Open,
            backupSemantics | openReparsePoint, IntPtr.Zero);
        if (!handle.IsInvalid && GetFileInformationByHandleEx(handle, 9, out var info, 8) &&
            (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory) return handle;
        handle.Dispose();
        throw new IOException("Lien ou dossier inaccessible.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeTag { public FileAttributes Attributes; public uint Tag; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
        FileMode mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int type, out AttributeTag info, uint size);
}
