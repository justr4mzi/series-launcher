using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class RealCarLogos
{
    public const string Version = "1.9";
    private const string Bundle = $"Vrais-Logos-Voitures-{Version}";
    // Official release, downloaded on first use and never embedded: players who
    // do not want the mod do not pay for its 328 Mo.
    private static readonly ModArchive Archive = new("Real Car Logos",
        $"https://github.com/robin00795/gta6-real-car-logos/releases/download/v{Version}/{Bundle}.zip",
        328_522_826, "c7db05d9ad3d111928397b310de7b6101ffd0bba53e35da6434eeb014bafce2b");

    // The installer reads logos.pak and carswap.dll from its own folder.
    private static string? SelectSource(string name)
    {
        if (!name.StartsWith(Bundle + "/", StringComparison.Ordinal)) return null;
        string file = name[(Bundle.Length + 1)..];
        return file switch
        {
            "logos-installeur.exe" or "logos.pak" or "carswap.dll" => file,
            "LISEZMOI.txt" => "licenses/RealCarLogos.txt",
            _ => null
        };
    }

    // Clean 1.9 installation on Xbox 1.0.2.1. Never trust paths or digests
    // from an unverified profile, even if its old ready marker is present.
    private const string List = @"carswap\logos-sauvegarde\liste.json";
    private const string ListHash = "24C36F46126770395C9BEE2DA2E02D781E5191BC9346BD0E753F698B384EA43D";
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLinkW(string link, string existing, IntPtr reserved);

    private static bool Plain(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;

    private static bool Valid(string file, string sha)
    {
        if (!File.Exists(file) || !Plain(file)) return false;
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 256, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(sha, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Place(string from, string to, bool share, string sha)
    {
        // Never overwrite in place: a damaged file may have other hard links.
        string temp = Path.Combine(Path.GetDirectoryName(to)!, Guid.NewGuid().ToString("N"));
        try
        {
            if (!File.Exists(from) || !Plain(from)) return false;
            if (!share || !CreateHardLinkW(temp, from, IntPtr.Zero)) File.Copy(from, temp);
            if (!Valid(temp, sha)) return false;
            File.Move(temp, to, true);
            return true;
        }
        finally { File.Delete(temp); }
    }

    private static bool Restore(string sourceMods, string mods, IProgress<string>? progress)
    {
        foreach (var dir in new[] { sourceMods, Path.Combine(sourceMods,"carswap"), Path.GetDirectoryName(Path.Combine(sourceMods,List))! })
            if (!Directory.Exists(dir) || !Plain(dir)) return false;
        string list = Path.Combine(sourceMods, List);
        if (!File.Exists(list) || !Plain(list) || new FileInfo(list).Length != 6247) return false;
        byte[] bytes = File.ReadAllBytes(list);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != ListHash) return false;
        using var json = JsonDocument.Parse(bytes);
        int count = 0;
        foreach (var item in json.RootElement.GetProperty("files").EnumerateArray())
        {
            string name = item.GetProperty("name").GetString()!;
            string sha = item.GetProperty("sha").GetString()!;
            bool patch = name.EndsWith(".carpatch", StringComparison.Ordinal);
            string relative = patch ? Path.Combine("carswap", name) : name;
            string file = Path.Combine(mods, relative);
            progress?.Report($"Vérification de Real Car Logos… {++count}/40");
            if (Valid(file, sha)) continue;
            if (sourceMods == mods) return false;
            string from = Path.Combine(sourceMods, relative);
            if (!Place(from, file, patch, sha)) return false;
        }
        return sourceMods == mods || Place(list, Path.Combine(mods,List), false, ListHash);
    }

    // Installs the real car logos into the profile's default mods folder, where
    // the engine loads carswap.dll when LARP_NO_MODS is not set. The game files
    // and saves are only read; unchecking the mod leaves the files on disk.
    public static async Task PrepareAsync(string bin, string gameFolder, IProgress<string>? progress)
    {
        string mods = Path.Combine(bin, "mods");
        string marker = Path.Combine(bin, ".carswap-ready");
        string profile=Path.GetFileName(bin)=="native"?Directory.GetParent(bin)!.FullName:bin;
        string engines = Directory.GetParent(profile)!.FullName;
        if (!Path.GetFileName(profile).Contains($"-carswap-{Version}-", StringComparison.Ordinal) || !Plain(profile) || !Plain(bin))
            throw new InvalidDataException("Profil Real Car Logos isolé requis.");
        using var gate = File.Open(Path.Combine(engines,".carswap.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        foreach (string dir in new[] { mods, Path.Combine(mods,"carswap"), Path.GetDirectoryName(Path.Combine(mods,List))! })
        {
            Directory.CreateDirectory(dir);
            if (!Plain(dir)) throw new InvalidDataException("Dossier Real Car Logos redirigé.");
        }
        if (Restore(mods, mods, progress))
        {
            if (!File.Exists(marker) || !Plain(marker) || new FileInfo(marker).Length != Version.Length || File.ReadAllText(marker) != Version)
                Mark(marker);
            return;
        }
        File.Delete(marker);
        foreach (string parent in Directory.EnumerateDirectories(engines, $"*-carswap-{Version}-*"))
        foreach (string other in new[]{parent,Path.Combine(parent,"native")})
        {
            if (other.Equals(bin, StringComparison.OrdinalIgnoreCase) || !Plain(parent) || !Directory.Exists(other) || !Plain(other)) continue;
            if (Restore(Path.Combine(other,"mods"), mods, progress)) { Mark(marker); return; }
        }
        string source = Path.Combine(engines, Guid.NewGuid().ToString("N"));
        string staged = Path.Combine(source, "mods");
        try
        {
            Directory.CreateDirectory(source);
            await Archive.InstallAsync(source, SelectSource, progress);
            Directory.CreateDirectory(staged);
            progress?.Report("Installation des vrais logos (quelques minutes)…");
            var info = new ProcessStartInfo(Path.Combine(source, "logos-installeur.exe"))
            {
                WorkingDirectory = source,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            info.ArgumentList.Add("--jeu");
            info.ArgumentList.Add(gameFolder);
            info.ArgumentList.Add("--mods");
            info.ArgumentList.Add(staged);
            info.ArgumentList.Add("--oui");
            using var process = Process.Start(info) ?? throw new IOException("Installeur Real Car Logos absent.");
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                throw;
            }
            if (process.ExitCode != 0)
            {
                string error = (await stderr).Trim();
                if (error.Length == 0) error = (await stdout).Trim();
                throw new InvalidDataException($"L'installeur a rendu le code 0x{process.ExitCode:X8}. {error}".Trim());
            }
            if (!Restore(staged, mods, progress)) throw new InvalidDataException("Installation des vrais logos incomplète ou incompatible.");
        }
        finally
        {
            // The installer copies what the game needs; the 328 Mo source is no
            // longer useful and the verified archive stays in Root\updates.
            try { Directory.Delete(source, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Mark(marker);
    }

    private static void Mark(string marker)
    {
        string temp = marker + ".tmp-" + Guid.NewGuid().ToString("N");
        try { File.WriteAllText(temp, Version); File.Move(temp, marker, true); }
        finally { File.Delete(temp); }
    }
}
