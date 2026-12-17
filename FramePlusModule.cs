using System;
using System.IO;
using System.Security.Cryptography;

namespace LeonidaLauncher;

internal static class FramePlusModule
{
    public const string Profile = "-native-x3-v2";
    public static bool Native => typeof(FramePlusModule).Assembly.GetManifestResourceInfo("SeriesNativeX3.exe") != null;

    public static bool UseX3(GraphicsCard gpu, Preferences config) =>
        Native && config.FramePlus && !gpu.IsRtx50 && (gpu.Engine == "amd" ? config.XeFg : config.NvidiaXeFg);

    public static void Install(string bin, bool vodka)
    {
        var prefix = vodka ? "nvidia-vodka-075" : "amd-131";
        if (!Path.GetFileName(bin).StartsWith(prefix + Profile + "-", StringComparison.Ordinal))
            throw new InvalidDataException("Dossier 3× isolé requis.");
        void Module(string name, string file)
        {
            using var input = typeof(FramePlusModule).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidDataException("Module 3× absent.");
            var path = Path.Combine(bin, file);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var output = File.Create(temp)) input.CopyTo(output);
                input.Position = 0;
                using (var check = File.OpenRead(temp))
                    if (!SHA256.HashData(check).AsSpan().SequenceEqual(SHA256.HashData(input)))
                        throw new InvalidDataException("Échec du contrôle du module 3×.");
                File.Move(temp, path, true);
            }
            finally { File.Delete(temp); }
        }
        Module("SeriesNativeMfg.dll", @"xess\SeriesNativeMfg.dll");
        Module("MFG-Unlocker-LICENSE.txt", @"xess\MFG-Unlocker-LICENSE.txt");
        Module("MinHook-LICENSE.txt", @"xess\MinHook-LICENSE.txt");
        if (!vodka) Module("SeriesNativeX3.exe", LauncherFiles.EngineName("amd"));
    }
}
