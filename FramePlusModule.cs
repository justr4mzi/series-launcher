using System;
using System.IO;
using System.Security.Cryptography;

namespace LeonidaLauncher;

internal static class FramePlusModule
{
    // Only the assembly resources are immutable. Recheck installed files
    // on every launch, including same-length replacements.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> EmbeddedHashes = new();
    public const string Profile = "-native-x3-v2";
    public static bool Native => typeof(FramePlusModule).Assembly.GetManifestResourceInfo("SeriesNativeX3.exe") != null;

    public static bool UseX3(GraphicsCard gpu, Preferences config) =>
        Native && config.FramePlus && !gpu.IsRtx50 && config.XeFgFor(gpu);

    public static void Install(string bin, bool vodka)
    {
        var prefix = vodka ? LauncherFiles.NvidiaProfile : LauncherFiles.AmdProfile;
        if (!Path.GetFileName(bin).StartsWith(prefix + Profile + "-", StringComparison.Ordinal))
            throw new InvalidDataException("Dossier 3× isolé requis.");
        void Module(string name, string file)
        {
            using var input = typeof(FramePlusModule).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidDataException("Module 3× absent.");
            var path = Path.Combine(bin, file);
            var expected = EmbeddedHashes.GetOrAdd(name, static (_, stream) => SHA256.HashData(stream), input);
            if (File.Exists(path) && new FileInfo(path).Length == input.Length)
            {
                using var installed = File.OpenRead(path);
                if (SHA256.HashData(installed).AsSpan().SequenceEqual(expected)) return;
            }
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                input.Position = 0;
                using (var output = File.Create(temp)) input.CopyTo(output);
                using (var check = File.OpenRead(temp))
                    if (!SHA256.HashData(check).AsSpan().SequenceEqual(expected))
                        throw new InvalidDataException("Échec du contrôle du module 3×.");
                File.Move(temp, path, true);
            }
            finally { File.Delete(temp); }
        }
        Module(vodka ? "SeriesVodkaMfg.dll" : "SeriesNativeMfg.dll", @"xess\SeriesNativeMfg.dll");
        Module("MFG-Unlocker-LICENSE.txt", @"xess\MFG-Unlocker-LICENSE.txt");
        Module("MinHook-LICENSE.txt", @"xess\MinHook-LICENSE.txt");
        if (!vodka) Module("SeriesNativeX3.exe", LauncherFiles.EngineName("amd"));
    }
}
