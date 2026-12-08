using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal sealed record Preferences(
    string GameFolder = "", string Gpu = "", string Screen = "", string Resolution = "",
    bool XeFg = true, bool Muted = false, bool Fullscreen = true, bool NvidiaXeFg = true,
    string Input = "auto", double MouseSensitivity = 0.4, double AimSensitivity = 1,
    bool InvertMouseY = false, bool InvertWheel = false, bool DlssTriple = false,
    string InstallDestination = "");

internal sealed record InputChoice(string Key, string Label, string Mode, string Prompts)
{
    public override string ToString() => Label;
}

internal static class LauncherFiles
{
    public const string GameName = "game_scarlett_master.exe";
    public const string CachePackName = "Pack-cache-LARP-AMD-NVIDIA.zip";
    internal const string EngineName = "Grand Theft Auto 6.exe";
    public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Grand Theft Auto VI Launcher");
    public static readonly string Data = Path.Combine(Root, "data");
    public static readonly string Cache = Path.Combine(Root, "cache");
    public static readonly string TitleData = Path.Combine(Data, "7952987A");
    public static readonly string Saves = Path.Combine(TitleData, "saves");
    public static readonly string Logs = Path.Combine(Root, "logs");
    private static readonly string Config = Path.Combine(Root, "launcher.json");
    private static readonly string Assets = Path.Combine(Root, "assets-v1");
    private static readonly string Engines = Path.Combine(Root, "engines-v1");
    public static readonly InputChoice[] InputChoices =
    {
        new("auto", "Automatique", "auto", "auto"),
        new("keyboard", "Clavier-souris", "mnk", "keys"),
        new("xbox", "Manette Xbox", "pad", "xbox"),
        new("playstation", "Manette PlayStation", "pad", "playstation")
    };

    public static Preferences Load()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Config)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public static void Save(Preferences preferences)
    {
        Directory.CreateDirectory(Root);
        string staged = Config + ".new";
        File.WriteAllText(staged, JsonSerializer.Serialize(preferences));
        File.Move(staged, Config, true);
    }

    public static string? MediaPath(string name)
    {
        string path = Path.Combine(Assets, name);
        using Stream? source = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (source is null) return File.Exists(path) ? path : null;
        Directory.CreateDirectory(Assets);
        if (!File.Exists(path) || new FileInfo(path).Length != source.Length)
        {
            string staged = path + $".{Guid.NewGuid():N}.tmp";
            try
            {
                using (var output = File.Create(staged)) source.CopyTo(output);
                if (!File.Exists(path) || new FileInfo(path).Length != source.Length)
                    File.Move(staged, path, true);
            }
            finally { File.Delete(staged); }
        }
        return path;
    }

    public static Task<string?> TrailerPath() => Task.Run(() => MediaPath("trailer.mp4"));

    public static bool HasCachePack => Assembly.GetExecutingAssembly().GetManifestResourceInfo(CachePackName) is not null;

    public static void ExportCachePack(string path)
    {
        using Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream(CachePackName)
            ?? throw new InvalidOperationException("Cette version du lanceur ne contient pas le pack AMD/NVIDIA.");
        string staged = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write)) source.CopyTo(output);
            File.Move(staged, path, true);
        }
        finally { File.Delete(staged); }
    }

    public static bool ExportCrashLog(string gameFolder)
    {
        string source = Path.Combine(TitleData, "crashes.log");
        if (!File.Exists(source)) return false;

        using var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        string report = reader.ReadToEnd();
        if (string.IsNullOrWhiteSpace(report)) return false;

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var (path, replacement) in new[] { (gameFolder, "<jeu>"), (profile, "<profil>"), (Environment.MachineName, "<PC>") })
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            report = report.Replace(path, replacement, StringComparison.OrdinalIgnoreCase)
                           .Replace(path.Replace('\\', '/'), replacement, StringComparison.OrdinalIgnoreCase);
        }

        Directory.CreateDirectory(Logs);
        File.WriteAllText(Path.Combine(Logs, "crashes.log"), report);
        return true;
    }

    public static void PreserveEmbeddedAssets()
    {
        foreach (string name in new[] { "trailer.mp4", "poster.jpg", "logo-download.png", "gta.ico" }) MediaPath(name);
        foreach (string engine in new[] { "amd", "nvidia" })
            if (Assembly.GetExecutingAssembly().GetManifestResourceInfo(engine + ".zip") is not null) EnginePath(engine);
    }

    public static string EnginePath(string engine)
    {
        if (engine is not ("amd" or "nvidia")) throw new ArgumentOutOfRangeException(nameof(engine));
        Directory.CreateDirectory(Engines);
        string marker = Path.Combine(Engines, engine + ".txt");
        using Stream? zip = Assembly.GetExecutingAssembly().GetManifestResourceStream(engine + ".zip");
        if (zip is null)
        {
            if (File.Exists(marker))
            {
                string folder = File.ReadAllText(marker).Trim();
                if (folder.StartsWith(engine + "-", StringComparison.Ordinal) && folder == Path.GetFileName(folder))
                {
                    string installed = Path.Combine(Engines, folder);
                    if (File.Exists(Path.Combine(installed, EngineName))) return installed;
                }
            }
            throw new InvalidOperationException($"Moteur {engine.ToUpperInvariant()} absent de cette version du lanceur.");
        }
        string bin = Path.Combine(Engines, $"{engine}-{zip.Length}");
        if (!File.Exists(Path.Combine(bin, EngineName)))
        {
            string staged = Path.Combine(Engines, Guid.NewGuid().ToString("N"));
            try
            {
                using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
                archive.ExtractToDirectory(staged);
                if (!File.Exists(Path.Combine(staged, EngineName)))
                    throw new InvalidDataException("Le paquet moteur est incomplet.");
                try { Directory.Move(staged, bin); }
                catch (IOException) when (File.Exists(Path.Combine(bin, EngineName))) { }
            }
            finally { if (Directory.Exists(staged)) Directory.Delete(staged, true); }
        }
        string pending = marker + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(pending, Path.GetFileName(bin));
            File.Move(pending, marker, true);
        }
        finally { File.Delete(pending); }
        return bin;
    }

    public static bool GameRunning()
    {
        foreach (var name in new[] { Path.GetFileNameWithoutExtension(EngineName), "larp", "larp-diag", "jaxe", "game_scarlett_master" })
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            if (processes.Length != 0) return true;
        }
        return false;
    }

    public static ProcessStartInfo GameStart(string bin, GraphicsCard gpu, Display display, SizeChoice size, Preferences config)
    {
        string cache = Path.Combine(Cache, gpu.Engine);
        Directory.CreateDirectory(cache);
        Directory.CreateDirectory(Data);
        var info = new ProcessStartInfo(Path.Combine(bin, EngineName))
        {
            WorkingDirectory = bin, UseShellExecute = false, CreateNoWindow = true
        };
        foreach (string key in info.Environment.Keys.Where(k => k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase)).ToArray())
            info.Environment.Remove(key);

        string? icon = MediaPath("gta.ico");

        string controlsIni = Path.Combine(Root, "controls-auto.ini");
        if (!File.Exists(controlsIni)) File.WriteAllText(controlsIni, "[global]\r\n");
        var env = info.Environment;
        env["LARP_CACHE_DIR"] = cache;
        env["LARP_DATA_DIR"] = Data;
        env["LARP_CONTROLS_INI"] = controlsIni;
        var input = InputChoices.FirstOrDefault(choice => choice.Key == config.Input) ?? InputChoices[0];
        env["LARP_CONTROLS"] = input.Mode;
        env["LARP_PROMPTS"] = input.Prompts;
        if (input.Key == "auto") env["LARP_LAUNCHER_LAST_INPUT"] = Path.Combine(Root, "last-input.txt");
        env["LARP_LAUNCHER_MOUSE_OPTIONS"] = "1";
        if (Hardware.IsAzerty()) env["LARP_LAUNCHER_AZERTY"] = "1";
        env["LARP_MOUSE_SENS"] = config.MouseSensitivity.ToString(CultureInfo.InvariantCulture);
        env["LARP_ADS_SENS"] = config.AimSensitivity.ToString(CultureInfo.InvariantCulture);
        env["LARP_MOUSE_INVERT_Y"] = config.InvertMouseY ? "1" : "0";
        env["LARP_WHEEL_SCROLL_INVERT"] = config.InvertWheel ? "1" : "0";
        env["LARP_DS_TRIGGERS"] = "1";
        env["LARP_NO_MODS"] = "1";
        env["LARP_TRAINER"] = "0";
        env["LARP_LAUNCHER_ADAPTER"] = gpu.Index.ToString(CultureInfo.InvariantCulture);
        env["LARP_RESOLUTION"] = size.Key;
        env["LARP_DISPLAY_MODE"] = config.Fullscreen ? "borderless" : "windowed";
        env["LARP_BORDERLESS_EXACT"] = "1";
        env["LARP_WINDOW_CENTER"] = FormattableString.Invariant($"{display.Screen.Bounds.Left + display.Width / 2},{display.Screen.Bounds.Top + display.Height / 2}");
        if (icon is not null) env["LARP_WINDOW_ICON"] = icon;
        env["LARP_QUIET_WINDOW"] = "1";
        env["LARP_PERF_OVERLAY"] = "off";
        env["LARP_PIPELINE_PROGRESS_LOADING_ONLY"] = "1";
        env["LARP_NO_SETTINGS_MENU"] = "1";
        env["LARP_FRAME_RATE"] = "30";
        env["LARP_GAMMA"] = "17";
        env["LARP_MOTION_BLUR"] = "off";
        bool outputIs1080p = size.Width == 1920 && size.Height == 1080;
        // Use Ultra Quality for 1080p output and a fixed 1080p render for 1440p and 4K.
        env["LARP_RENDER_1080P"] = outputIs1080p ? "0" : "1";
        env["LARP_UPSCALER_SCALE"] = outputIs1080p ? "ultra quality" : "native";
        env["LARP_FSR_PATH"] = Path.Combine(bin, "fsr");
        if (gpu.Engine == "amd")
        {
            env["LARP_REFLEX"] = "off";
            env["LARP_ANTILAG2"] = config.XeFg ? "0" : "1";
            env["LARP_XINPUT_RUMBLE_PERCENT"] = "75";
            env["LARP_UPSCALER"] = "fsr";
            env["LARP_FSR_VERSION"] = "4.1.2";
            SetFrameGeneration(env, config.XeFg);
            env["LARP_ASYNC_PIPELINES"] = "1";
            env["LARP_KEEP_WORLD_LOAD"] = "1";
            env["LARP_D3D12_DRED"] = "1";
            env["LARP_BORDERLESS_COMPOSED"] = "1";
            env["LARP_OPT_SKIP_EMPTY_LISTS"] = "0";
        }
        else if (gpu.IsRtx50)
        {
            env["LARP_DLSS_PATH"] = Path.Combine(bin, "dlss");
            env["LARP_UPSCALER"] = "dlss";
            env["LARP_FRAME_GENERATOR"] = "dlss";
            env["LARP_FRAME_GENERATION"] = config.DlssTriple ? "3x" : "2x";
            env["LARP_REFLEX"] = "on";
        }
        else
        {
            env["LARP_UPSCALER"] = "fsr";
            SetFrameGeneration(env, config.NvidiaXeFg);
            if (config.NvidiaXeFg) env["LARP_REFLEX"] = "off";
        }

        foreach (string arg in new[] { "run", Path.Combine(config.GameFolder, GameName), "--execute", "--console", "series-s", "--" })
            info.ArgumentList.Add(arg);
        return info;
    }

    private static void SetFrameGeneration(IDictionary<string, string?> env, bool enabled)
    {
        if (enabled) env["LARP_FRAME_GENERATOR"] = "xefg";
        env["LARP_FRAME_GENERATION"] = enabled ? "2x" : "off";
    }
}
