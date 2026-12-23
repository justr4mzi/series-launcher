using System;
using System.Diagnostics;
using System.IO;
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

    private static bool Ready(string mods) =>
        File.Exists(Path.Combine(mods, "carswap.dll")) &&
        File.Exists(Path.Combine(mods, "carswap", "logos-sauvegarde", "liste.json"));

    // Installs the real car logos into the profile's default mods folder, where
    // the engine loads carswap.dll when LARP_NO_MODS is not set. The game files
    // and saves are only read; unchecking the mod leaves the files on disk.
    public static async Task PrepareAsync(string bin, string gameFolder, IProgress<string>? progress)
    {
        string mods = Path.Combine(bin, "mods");
        string marker = Path.Combine(bin, ".carswap-ready");
        if (File.Exists(marker) && File.ReadAllText(marker) == Version && Ready(mods)) return;
        File.Delete(marker);
        string source = Path.Combine(bin, "carswap-source");
        try
        {
            Directory.CreateDirectory(source);
            await Archive.InstallAsync(source, SelectSource, progress);
            Directory.CreateDirectory(mods);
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
            info.ArgumentList.Add(mods);
            info.ArgumentList.Add("--oui");
            using var process = Process.Start(info) ?? throw new IOException("Installeur Real Car Logos absent.");
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            await process.WaitForExitAsync(timeout.Token);
            if (process.ExitCode != 0)
            {
                string error = (await stderr).Trim();
                if (error.Length == 0) error = (await stdout).Trim();
                throw new InvalidDataException($"L'installeur a rendu le code 0x{process.ExitCode:X8}. {error}".Trim());
            }
            if (!Ready(mods)) throw new InvalidDataException("Installation des vrais logos incomplète.");
        }
        finally
        {
            // The installer copies what the game needs; the 328 Mo source is no
            // longer useful and the verified archive stays in Root\updates.
            try { Directory.Delete(source, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        File.WriteAllText(marker, Version);
    }
}