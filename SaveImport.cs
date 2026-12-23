using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LeonidaLauncher;

internal static partial class SaveImport
{
    private const string User = "0009000000000001";
    private const string Service = "00000000-0000-0000-0000-00007952987a";
    private const long MaxBytes = 2L * 1024 * 1024 * 1024;
    private static readonly Regex Container = new(@"^[A-Za-z0-9_%.-]+~[0-9a-f]{16}$", RegexOptions.IgnoreCase);
    private static readonly Regex Version = new(@"^v[1-9][0-9]*$", RegexOptions.IgnoreCase);
    private static readonly Regex Blob = new(@"^(manifest|0|[1-9][0-9]*)$", RegexOptions.IgnoreCase);

    public static bool Install(string path, bool isZip, string target)
    {
        string title = LauncherFiles.TitleData;
        Directory.CreateDirectory(title);
        string staged = Path.Combine(title, ".import-" + Guid.NewGuid().ToString("N"));
        string backup = Path.Combine(title, $"saves-secours-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        string output = Path.Combine(staged, User, Service);
        Directory.CreateDirectory(output);
        try
        {
            if (isZip) CopyZip(path, output);
            else CopyFolder(path, output);
            Validate(output);

            if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Ferme le jeu avant d’importer une sauvegarde.");
            bool hadSave = Directory.Exists(target);
            if (hadSave) Directory.Move(target, backup);
            try { Directory.Move(staged, target); }
            catch
            {
                if (hadSave && !Directory.Exists(target)) Directory.Move(backup, target);
                throw;
            }
            return hadSave;
        }
        finally
        {
            if (Directory.Exists(staged)) Directory.Delete(staged, true);
        }
    }

    private static void CopyZip(string path, string output)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        var files = new List<(ZipArchiveEntry Entry, string[] Parts)>();
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string[] parts = entry.FullName.Replace('\\', '/').Split('/');
            if (parts.Length < 3 || !ValidFile(parts[^3], parts[^2], parts[^1])) continue;
            if (parts.Any(p => p.Length == 0 || p is "." or ".." || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ||
                ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                throw new InvalidDataException("Le ZIP contient un chemin de sauvegarde non valide.");
            roots.Add(string.Join('/', parts[..^3]));
            Account(ref total, entry.Length);
            files.Add((entry, parts));
        }
        if (roots.Count != 1)
            throw new InvalidDataException("Le ZIP doit contenir une seule sauvegarde Xbox LARP complète.");

        foreach (var (entry, parts) in files)
        {
            string dir = Path.Combine(output, parts[^3], parts[^2]);
            Directory.CreateDirectory(dir);
            entry.ExtractToFile(Path.Combine(dir, parts[^1]));
        }
    }

    private static void CopyFolder(string path, string output, long budget = MaxBytes)
    {
        string[] candidates =
        [
            path, Path.Combine(path, Service), Path.Combine(path, User, Service),
            Path.Combine(path, "saves", User, Service), Path.Combine(path, "7952987A", "saves", User, Service),
            Path.Combine(path, "data", "7952987A", "saves", User, Service)
        ];
        string? source = candidates.FirstOrDefault(c => Directory.Exists(c) &&
            Directory.EnumerateDirectories(c).Any(d => Container.IsMatch(Path.GetFileName(d))));
        if (source is null) throw new InvalidDataException("Ce dossier ne contient pas de sauvegarde Xbox LARP reconnue.");
        for (var dir = new DirectoryInfo(source); dir is not null; dir = dir.Parent) CheckLink(dir.FullName);

        long total = 0;
        foreach (string container in Directory.EnumerateDirectories(source))
        {
            string name = Path.GetFileName(container);
            if (!Container.IsMatch(name)) continue;
            CheckLink(container);
            foreach (string version in Directory.EnumerateDirectories(container))
            {
                string number = Path.GetFileName(version);
                if (!Version.IsMatch(number)) continue;
                CheckLink(version);
                foreach (string file in Directory.EnumerateFiles(version))
                {
                    string blob = Path.GetFileName(file);
                    if (!Blob.IsMatch(blob)) continue;
                    CheckLink(file);
                    Account(ref total, new FileInfo(file).Length);
                    if (total > budget) throw new IOException("Espace insuffisant pour la copie de secours.");
                    string dir = Path.Combine(output, name, number);
                    Directory.CreateDirectory(dir);
                    File.Copy(file, Path.Combine(dir, blob));
                }
            }
        }
    }

    private static bool ValidFile(string container, string version, string blob) =>
        Container.IsMatch(container) && Version.IsMatch(version) && Blob.IsMatch(blob);

    private static void CheckLink(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Les liens et jonctions ne sont pas acceptés dans une sauvegarde.");
    }

    private static void Account(ref long total, long bytes)
    {
        if (bytes < 0 || bytes > MaxBytes - total) throw new InvalidDataException("La sauvegarde dépasse 2 Go.");
        total += bytes;
    }

    private static void Validate(string output)
    {
        string[] containers = Directory.GetDirectories(output);
        if (containers.Length == 0 || containers.Any(c => !Directory.EnumerateDirectories(c).Any(v => Complete(c, v))))
            throw new InvalidDataException("La sauvegarde est incomplète ou contient un manifeste invalide.");
    }

    private static bool Complete(string container, string version)
    {
        string file = Path.Combine(version, "manifest");
        var info = new FileInfo(file);
        if (!info.Exists || info.Length is < 8 or > 1024 * 1024) return false;
        ReadOnlySpan<byte> bytes = File.ReadAllBytes(file);
        var names = new List<string>();
        var utf8 = new UTF8Encoding(false, true);
        try
        {
            while (!bytes.IsEmpty)
            {
                if (bytes.Length < 4) return false;
                uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
                if (length > bytes.Length - 4) return false;
                names.Add(utf8.GetString(bytes.Slice(4, (int)length)));
                bytes = bytes[(4 + (int)length)..];
            }
        }
        catch (DecoderFallbackException) { return false; }
        if (names.Count < 2 || string.IsNullOrEmpty(names[0])) return false;
        ulong hash = 0xcbf29ce484222325UL;
        var readable = new StringBuilder();
        foreach (byte value in utf8.GetBytes(names[0]))
        {
            hash = unchecked((hash ^ value) * 0x100000001b3UL);
            char c = (char)value;
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_') readable.Append(c);
            else readable.Append($"%{value:X2}");
        }
        if (readable.Length > 100) readable.Length = 100;
        if (!Path.GetFileName(container).Equals($"{readable}~{hash:x16}", StringComparison.OrdinalIgnoreCase)) return false;
        return Enumerable.Range(0, names.Count - 2).All(i => File.Exists(Path.Combine(version, i.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }
}
