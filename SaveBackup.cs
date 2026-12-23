using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace LeonidaLauncher;

internal static partial class SaveImport
{
    internal sealed record Snapshot(string Path, DateTime Created, string Digest)
    {
        public override string ToString() => Created.ToLocalTime().ToString("dd/MM/yyyy  ·  HH:mm:ss");
    }

    private static string BackupFolder(SaveSlots slots)
    {
        string folder = Path.Combine(LauncherFiles.Root, "auto-backups", slots.UseSecond ? "slot2" : "slot1");
        for (var dir = new DirectoryInfo(folder); dir != null; dir = dir.Parent)
            if (dir.Exists || dir.LinkTarget != null) CheckLink(dir.FullName);
        return folder;
    }

    internal static Snapshot[] Backups(SaveSlots slots)
    {
        string folder = BackupFolder(slots);
        if (!Directory.Exists(folder)) return [];
        return new DirectoryInfo(folder).EnumerateFiles("auto-*.zip")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                        Regex.IsMatch(f.Name, @"^auto-[0-9]{21}-[A-F0-9]{64}\.zip$"))
            .OrderByDescending(f => f.Name, StringComparer.Ordinal)
            .Select(f => new Snapshot(f.FullName, f.LastWriteTimeUtc, f.Name[^68..^4])).ToArray();
    }

    private static string DigestOf(string path)
    {
        CheckLink(path);
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    // Reuse the importer's path checks and manifest validation. Only rotate
    // verified archives created here; manual saves and import backups are separate.
    public static void BackupActive()
    {
        var slots = SaveSlots.Load();
        string source = Path.Combine(slots.ActivePath, User, Service);
        if (!Directory.Exists(source) || !Directory.EnumerateDirectories(source).Any()) return;
        if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Ferme le jeu avant la copie.");
        string folder = BackupFolder(slots);
        Directory.CreateDirectory(folder);
        string work = Path.Combine(folder, ".work-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        string temp = work + ".part";
        try
        {
            long reserve = Path.GetPathRoot(folder)!.Equals(@"C:\", StringComparison.OrdinalIgnoreCase) ? 12L << 30 : 512L << 20;
            long available = new DriveInfo(Path.GetPathRoot(folder)!).AvailableFreeSpace - reserve;
            CopyFolder(source, work, Math.Max(0, (available - (8L << 20)) / 2));
            Validate(work);
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.EnumerateFiles(work, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    var entry = zip.CreateEntry(Path.GetRelativePath(work, file).Replace('\\','/'), CompressionLevel.Fastest);
                    // Stable ZIP bytes allow identical saves to share one snapshot.
                    entry.LastWriteTime = new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);
                    using var output = entry.Open();
                    using var input = File.OpenRead(file);
                    input.CopyTo(output);
                }
            }
            string hash = DigestOf(temp);
            var old = Backups(slots);
            if (old.FirstOrDefault() is { } recent && recent.Digest == hash && DigestOf(recent.Path) == hash) return;
            if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Le jeu est déjà ouvert.");
            string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff", System.Globalization.CultureInfo.InvariantCulture);
            File.Move(temp, Path.Combine(folder, $"auto-{stamp}-{hash}.zip"));
            int valid = 1;
            foreach (var item in old)
                if (DigestOf(item.Path) == item.Digest && ++valid > 3) File.Delete(item.Path);
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work,true);
            File.Delete(temp);
        }
    }

    internal static bool Restore(Snapshot copy, string target)
    {
        var slots = SaveSlots.Load();
        if (slots.ActivePath != target || !Backups(slots).Contains(copy))
            throw new InvalidDataException("La copie ou la sélection de sauvegarde a changé. Rouvre les sauvegardes.");
        using var locked = File.OpenRead(copy.Path);
        if (Convert.ToHexString(SHA256.HashData(locked)) != copy.Digest)
            throw new InvalidDataException("La copie ou la sélection de sauvegarde a changé. Rouvre les sauvegardes.");
        return Install(copy.Path, true, target);
    }
}
