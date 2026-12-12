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
    bool SmoothXeFgUi = false,
    string Input = "auto", double MouseSensitivity = 0.4, double AimSensitivity = 1,
    bool InvertMouseY = false, bool InvertWheel = false, bool DlssTriple = false,
    string InstallDestination = "", bool MenyooEnabled = false, bool Native1080p = false,
    bool TorrentIncomingConnections = false, bool TorrentTcpOnly = true, int TorrentConnectionLimit = Preferences.DefaultTorrentConnectionLimit,
    bool SeriesX = false, bool MaxGraphics = false, bool Native1440p = false, bool AmdExperimentalF6 = false)
{
    public const int DefaultTorrentConnectionLimit = 200;
    public bool UsesOptiScaler(string engine) => engine == "amd" && XeFg && AmdExperimentalF6 && OptiScaler.Bundled;
}

internal sealed record InputChoice(string Key, string Label, string Mode, string Prompts)
{
    public override string ToString() => Label;
}

internal static class LauncherFiles
{
    public const string GameName = "game_scarlett_master.exe";
    // LEONIDA_LAUNCHER_PROFILE (an absolute folder) runs the launcher on an isolated test profile.
    private static readonly string? ProfileOverride = Environment.GetEnvironmentVariable("LEONIDA_LAUNCHER_PROFILE") is { Length: > 0 } p && Path.IsPathFullyQualified(p) ? p : null;
    public static bool IsolatedProfile => ProfileOverride is not null;
    public static readonly string Root = ProfileOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Grand Theft Auto VI Launcher");
    public static readonly string Data = Path.Combine(Root, "data");
    public static readonly string Cache = Path.Combine(Root, "cache");
    public static readonly string TitleData = Path.Combine(Data, "7952987A");
    public static readonly string Saves = Path.Combine(TitleData, "saves");
    public static readonly string Logs = Path.Combine(Root, "logs");
    public static readonly string ShaderProgress = Path.Combine(Root, "shader-progress.txt");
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

    public static InputChoice DetectAutomaticInput()
    {
        string key = Hardware.ConnectedController() ?? "keyboard";
        var choice = InputChoices.First(input => input.Key == key);
        // Keep controller hot-plug available in the engine when starting without one.
        return key == "keyboard" ? choice with { Mode = "auto" } : choice;
    }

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

    public static string EnginePath(string engine, bool menyooEnabled = false)
        => ExtractEngine(engine, menyooEnabled, false);

    public static string LaunchFolder(string engine, Preferences config)
        => ExtractEngine(engine, config.MenyooEnabled, config.UsesOptiScaler(engine));

    private static string ExtractEngine(string engine, bool menyooEnabled, bool optiScaler)
    {
        if (engine is not ("amd" or "nvidia")) throw new ArgumentOutOfRangeException(nameof(engine));
        Directory.CreateDirectory(Engines);
        string executable = EngineName(engine);
        string profile = engine == "nvidia" ? "nvidia-vodka-063" : "amd-131";
        if (optiScaler) profile += "-" + OptiScaler.Profile;
        if (menyooEnabled) profile += $"-menyoo-{Menyoo.Version}";
        string marker = Path.Combine(Engines, profile + ".txt");
        using Stream? zip = Assembly.GetExecutingAssembly().GetManifestResourceStream(engine + ".zip");
        if (zip is null)
        {
            if (File.Exists(marker))
            {
                string folder = File.ReadAllText(marker).Trim();
                if (folder.StartsWith(profile + "-", StringComparison.Ordinal) && folder == Path.GetFileName(folder))
                {
                    string installed = Path.Combine(Engines, folder);
                    if (File.Exists(Path.Combine(installed, executable))) return installed;
                }
            }
            string label = menyooEnabled ? $"{engine.ToUpperInvariant()} avec Menyoo DX12" : engine.ToUpperInvariant();
            throw new InvalidOperationException($"Moteur {label} absent de cette version du lanceur.");
        }
        string bin = Path.Combine(Engines, $"{profile}-{zip.Length}");
        if (!File.Exists(Path.Combine(bin, executable)))
        {
            string staged = Path.Combine(Engines, Guid.NewGuid().ToString("N"));
            try
            {
                using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
                archive.ExtractToDirectory(staged);
                if (!File.Exists(Path.Combine(staged, executable)))
                    throw new InvalidDataException("Le paquet moteur est incomplet.");
                try { Directory.Move(staged, bin); }
                catch (IOException) when (File.Exists(Path.Combine(bin, executable))) { }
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

    public static string EngineName(string engine) => engine == "nvidia"
        ? Diagnostics.CrashProtocol.VodkaEngineName : Diagnostics.CrashProtocol.EngineName;

    public static bool GameRunning()
    {
        bool running = false;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.ProcessName.StartsWith("vodka", StringComparison.OrdinalIgnoreCase) ||
                        process.ProcessName.Equals("Grand Theft Auto 6", StringComparison.OrdinalIgnoreCase))
                        running = true;
                }
                catch (InvalidOperationException) { }
            }
        }
        if (running) return true;
        foreach (var name in new[] { Path.GetFileNameWithoutExtension(EngineName("amd")),
            Path.GetFileNameWithoutExtension(EngineName("nvidia")), "vodka", "larp", "larp-kbm", "larp-perf", "larp-diag", "jaxe", "game_scarlett_master" })
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            if (processes.Length != 0) return true;
        }
        return false;
    }

    public static ProcessStartInfo GameStart(string bin, GraphicsCard gpu, Display display, SizeChoice size, Preferences config)
    {
        bool nvidia = gpu.Engine == "nvidia";
        string cache = Path.Combine(Cache, nvidia ? "nvidia-vodka" : gpu.Engine);
        Directory.CreateDirectory(cache);
        Directory.CreateDirectory(Data);
        var info = new ProcessStartInfo(Path.Combine(bin, EngineName(gpu.Engine)))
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
        if (SaveSlots.Load().UseSecond) env["LARP_LAUNCHER_SECOND_SAVE"] = "1";
        env["LARP_CONTROLS_INI"] = controlsIni;
        var input = InputChoices.FirstOrDefault(choice => choice.Key == config.Input) ?? InputChoices[0];
        if (input.Key == "auto" && nvidia) input = DetectAutomaticInput();
        env["LARP_CONTROLS"] = input.Mode;
        env["LARP_PROMPTS"] = input.Prompts;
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
        env["LARP_MAX_GRAPHICS"] = config.MaxGraphics ? "1" : "0";
        if (config.MaxGraphics) env["LARP_TEXTURE_DETAIL"] = "full";
        env["LARP_BORDERLESS_EXACT"] = "1";
        env["LARP_WINDOW_CENTER"] = FormattableString.Invariant($"{display.Screen.Bounds.Left + display.Width / 2},{display.Screen.Bounds.Top + display.Height / 2}");
        if (icon is not null) env["LARP_WINDOW_ICON"] = icon;
        env["LARP_QUIET_WINDOW"] = "1";
        env["LARP_PERF_OVERLAY"] = "off";
        env["LARP_PIPELINE_PROGRESS_LOADING_ONLY"] = "1";
        env["LARP_LAUNCHER_SHADER_PROGRESS"] = ShaderProgress;
        env["LARP_NO_SETTINGS_MENU"] = "1";
        env["LARP_FRAME_RATE"] = "30";
        env["LARP_GAMMA"] = "17";
        env["LARP_MOTION_BLUR"] = "off";
        bool useUltraQuality = size.Is1080p && !config.Native1080p;
        bool useNative1440p = size.Is1440p && config.Native1440p && config.SeriesX;
        // The fixed mode renders at exactly 1920x1080, without rounding to the engine's grid.
        env["LARP_RENDER_1080P"] = useUltraQuality || useNative1440p ? "0" : "1";
        // VODKA only accepts numeric scales and aligns scaled targets to 16-pixel tiles.
        env["LARP_UPSCALER_SCALE"] = (nvidia, size.Height) switch
        {
            (true, 1080) => useUltraQuality ? "0.77" : "1",
            (true, 1440) => useNative1440p ? "1" : "0.75",
            (true, 2160) => "0.5",
            _ => useNative1440p ? "1" : useUltraQuality ? "ultra quality" : "native"
        };
        env["LARP_FSR_PATH"] = Path.Combine(bin, "fsr");
        if (gpu.Engine == "amd")
        {
            try
            {
                Directory.CreateDirectory(Logs);
                env["LARP_LOG_FILE"] = Path.Combine(Logs, "play.log");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            env["LARP_REFLEX"] = "off";
            env["LARP_ANTILAG2"] = config.XeFg ? "0" : "1";
            env["LARP_XINPUT_RUMBLE_PERCENT"] = "75";
            env["LARP_UPSCALER"] = "fsr";
            bool external = config.UsesOptiScaler(gpu.Engine);
            env["LARP_PERF_OVERLAY"] = "mini";
            env["LARP_PANEL_CORNER"] = "top-left";
            SetFrameGeneration(env, config.XeFg && !external);
            if (!external)
            {
                env["LARP_FSR_VERSION"] = "4.1.2";
                env["LARP_XEFG_UI_COMPOSITION"] = config.SmoothXeFgUi ? "0" : "1";
            }
            env["LARP_MENU_MOUSE"] = "1";
            env["LARP_MOUSE_RAW_THREAD"] = "1";
            env.Remove("LARP_NO_SETTINGS_MENU");
            env["LARP_ASYNC_PIPELINES"] = "1";
            env["LARP_KEEP_WORLD_LOAD"] = "1";
            env["LARP_D3D12_DRED"] = "1";
            env["LARP_BORDERLESS_COMPOSED"] = "1";
            env["LARP_OPT_SKIP_EMPTY_LISTS"] = "0";
        }
        else
        {
            env["LARP_GAME_DIR"] = config.GameFolder;
            env["LARP_SHADER_REPLACE"] = Path.Combine(bin, "shader-replace");
            env["LARP_MNK_BINDINGS"] = Path.Combine(Root, "bindings-vodka.ini");
            if (config.Input != "auto" && input.Mode == "pad") env["LARP_MNK"] = "0";
            env["LARP_PROMPTS"] = config.Input == "auto" ? "auto" : input.Prompts;
            env["LARP_DLSS_PATH"] = Path.Combine(bin, "dlss");
            env["LARP_STREAMLINE_DIR"] = Path.Combine(bin, "streamline");
            env["LARP_XESS_PATH"] = Path.Combine(bin, "xess");
            env["NO_COLOR"] = "1";
            if (gpu.IsRtx50)
            {
                env["LARP_UPSCALER"] = "dlss";
                env["LARP_FRAME_GENERATOR"] = "dlss";
                env["LARP_FRAME_GENERATION"] = config.DlssTriple ? "3x" : "2x";
                env["LARP_REFLEX"] = "on";
            }
            else
            {
                env["LARP_UPSCALER"] = "fsr";
                env["LARP_FRAME_GENERATION"] = config.NvidiaXeFg ? "2x" : "off";
                if (config.NvidiaXeFg)
                {
                    env["LARP_FRAME_GENERATOR"] = "xess";
                    env["LARP_XESS_FG"] = "2";
                    env["LARP_REFLEX"] = "off";
                }
            }
        }

        string console = config.SeriesX ? "series-x" : "series-s";
        foreach (string arg in new[] { "run", Path.Combine(config.GameFolder, GameName), "--execute", "--console", console, "--" })
            info.ArgumentList.Add(arg);
        return info;
    }

    private static void SetFrameGeneration(IDictionary<string, string?> env, bool enabled)
    {
        if (enabled) env["LARP_FRAME_GENERATOR"] = "xefg";
        env["LARP_FRAME_GENERATION"] = enabled ? "2x" : "off";
    }
}
