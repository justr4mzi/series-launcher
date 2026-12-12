using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class OptiScaler
{
    public const string Profile = "opti-f6-a5add74b-mfg173";
    public static bool Bundled => typeof(OptiScaler).Assembly.GetManifestResourceInfo("SeriesOpti.dll") != null;
    private static Stream OpenModule() => typeof(OptiScaler).Assembly.GetManifestResourceStream("SeriesOpti.dll")
        ?? throw new InvalidDataException("Module XeFG absent.");
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };
    private sealed record Package(string Url, long Size, string Digest);
    private static readonly Package Mfg = new(
        "https://github.com/dashdogy/MFG-Unlocker/releases/download/v1.7.3/MFGUnlocker-v1.7.3.zip",
        5_365_303, "004A22747FD00AA0EA906B5D9A6F2F7EF35578631B7F3849DA73CBA811CD1222");
    private const string PluginHash = "AE31D1D40AD47C017E7A61C94B40EE828475EBC544BF4A84711C70B7FA46DB7C";
    private const string Plugin = @"OptiScaler\plugins\MFGUnlocker.asi";

    private static bool Matches(string path, string digest)
    {
        if (!File.Exists(path)) return false;
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)) == digest;
    }

    private static async Task<string> DownloadAsync(Package package, CancellationToken token)
    {
        string cache = Path.Combine(LauncherFiles.Root, "updates", Profile);
        Directory.CreateDirectory(cache);
        string path = Path.Combine(cache, Path.GetFileName(package.Url));
        if (Matches(path, package.Digest)) return path;
        string part = path + $".{Guid.NewGuid():N}.part";
        try
        {
            using var response = await Client.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(token);
            await using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                byte[] buffer = new byte[65536];
                int count;
                while ((count = await input.ReadAsync(buffer, token)) != 0)
                {
                    if (output.Length + count > package.Size) throw new InvalidDataException("Archive trop volumineuse.");
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                }
            }
            if (new FileInfo(part).Length != package.Size || !Matches(part, package.Digest))
                throw new InvalidDataException("Archive incomplète ou empreinte SHA-256 incorrecte.");
            File.Move(part, path, true);
            return path;
        }
        finally { File.Delete(part); }
    }

    private static async Task InstallAsync(string bin, string proxy, string digest)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        string plugin = await DownloadAsync(Mfg, timeout.Token);
        string stage = Directory.CreateDirectory(Path.Combine(bin, $".opti-{Guid.NewGuid():N}")).FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(stage, @"OptiScaler\plugins"));
            using var zip = ZipFile.OpenRead(plugin);
            var entry = zip.GetEntry("MFGUnlocker.dll") ?? throw new InvalidDataException("Module MFG absent.");
            entry.ExtractToFile(Path.Combine(stage, Plugin));
            string dll = Path.Combine(stage, "OptiScaler.dll");
            using (var input = OpenModule())
            using (var output = File.Create(dll)) input.CopyTo(output);
            if (!Matches(dll, digest) || !Matches(Path.Combine(stage, Plugin), PluginHash))
                throw new InvalidDataException("Les modules extraits ne correspondent pas aux versions attendues.");
            Directory.CreateDirectory(Path.Combine(bin, @"OptiScaler\plugins"));
            File.Move(Path.Combine(stage, Plugin), Path.Combine(bin, Plugin), true);
            File.Move(dll, proxy, true);
        }
        finally { Directory.Delete(stage, true); }
    }

    public static async Task PrepareAsync(string bin, bool menyoo)
    {
        if (!Path.GetFileName(bin).StartsWith($"amd-131-{Profile}-", StringComparison.Ordinal))
            throw new InvalidDataException("Profil OptiScaler séparé requis.");
        // Menyoo owns dxgi.dll. OptiScaler also supports the D3D12 proxy name.
        string proxy = Path.Combine(bin, menyoo ? "d3d12.dll" : "dxgi.dll");
        using var module = OpenModule();
        string digest = Convert.ToHexString(SHA256.HashData(module));
        if (!Matches(proxy, digest) || !Matches(Path.Combine(bin, Plugin), PluginHash))
            await InstallAsync(bin, proxy, digest);
        foreach (string folder in new[] { "xess", "fsr" })
        foreach (string file in Directory.EnumerateFiles(Path.Combine(bin, folder), "*.dll"))
        {
            string target = Path.Combine(bin, "OptiScaler", Path.GetFileName(file));
            using var source = File.OpenRead(file);
            if (!Matches(target, Convert.ToHexString(SHA256.HashData(source)))) File.Copy(file, target, true);
        }

        // OptiScaler uses the number of intermediate frames, not the output multiplier.
        string ini = """
            [Upscalers]
            Dx12Upscaler=ffx
            [FrameGen]
            Enabled=true
            FGInput=Upscaler
            FGOutput=XeFG
            [XeFG]
            InterpolationCount=1
            DynamicMFG=false
            [Plugins]
            LoadAsiPlugins=true
            [Spoofing]
            Dxgi=false
            [Menu]
            OverlayMenu=true
            ShortcutKey=-1
            FpsShortcutKey=-1
            FpsCycleShortcutKey=-1
            FGShortcutKey=-1
            ShowFps=false
            [Hotfix]
            CheckForUpdate=false
            [Log]
            LogToFile=true
            OpenConsole=false
            LogToConsole=false
            LogLevel=2
            """;
        string path = Path.Combine(bin, "OptiScaler.ini");
        File.WriteAllText(path + ".new", ini + Environment.NewLine);
        File.Move(path + ".new", path, true);
        string settings = Path.Combine(bin, "RTXMFG-Universal.json");
        File.WriteAllText(settings + ".new", """{"followGame":true,"mode":"follow","multiplier":2,"optiScalerUi":"optiscaler"}""");
        File.Move(settings + ".new", settings, true);
    }
}
