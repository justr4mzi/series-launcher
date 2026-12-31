using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal sealed record Preferences(
    string GameFolder = "", string Gpu = "", string Screen = "", string Resolution = "",
    bool XeFg = true, bool Muted = false, bool Fullscreen = true, bool NvidiaXeFg = true,
    string Input = "auto", double MouseSensitivity = 0.3, double AimSensitivity = 1,
    bool InvertMouseY = false, bool InvertWheel = false, bool DlssTriple = false,
    string InstallDestination = "", bool MenyooEnabled = false, bool Native1080p = false,
    bool TorrentIncomingConnections = false, bool TorrentTcpOnly = false, int TorrentConnectionLimit = Preferences.DefaultTorrentConnectionLimit,
    bool SeriesX = false, bool MaxGraphics = false, bool Native1440p = false, bool ViEmotesEnabled = false,
    bool DrawDistance150 = false, bool FramePlus = false,
    bool Limit20Fps = false, bool ViceNeon = true,
    bool OwnsVintageViceCity = false, bool OwnsUltimateUpgrade = false, bool CarLogosEnabled = false,
    bool Limit25Fps = false, DateTime CacheReminderUtc = default, bool ViceNights = false, bool MaximumQuality = false,
    bool PadOnly = false, string MusicRadio = "")
{
    // Older versions saved the Windows display number even for automatic selection.
    // Only an explicit secondary display should override the current primary.
    public string DisplayTarget { get; init; } = "";
    public bool LargePages { get; init; }
    public string LargePagesGrantedSid { get; init; } = "";
    public bool LargePagesOfferSeen { get; init; }
    public bool Kziox { get; init; }
    public bool KzTextures { get; init; }
    internal bool NeedsVise=>ColourMode!=0 || ExtendedShops || KzTextures;
    public bool ExtendedShops { get; init; }
    public bool AntivirusOfferSeen { get; init; }
    public bool ViceHybrid { get; init; }
    public bool LegacyNvidia { get; init; }
    public bool TequilaConfigured { get; init; }
    public bool NvidiaScaleChosen { get; init; }
    public string NvidiaScale { get; init; } = "1";
    internal int ColourMode => ViEmotesEnabled ? 0 : Kziox ? 4 : ViceHybrid ? 3 : ViceNights ? 1 : ViceNeon ? 2 : 0;
    internal int NativeFps => Limit20Fps ? 20 : Limit25Fps ? 25 : 30;
    public const int DefaultTorrentConnectionLimit = 500;

    public bool XeFgFor(GraphicsCard card) => card.Vendor switch
    {
        0x10de => NvidiaXeFg,
        _ => XeFg
    };

    public Preferences WithXeFg(GraphicsCard card, bool enabled) => card.Vendor switch
    {
        0x10de when card.IsRtx50 => this,
        0x10de => this with { NvidiaXeFg = enabled },
        _ => this with { XeFg = enabled }
    };
}

internal sealed record InputChoice(string Key, string Label, string Mode, string Prompts)
{
    public override string ToString() => Label;
}

internal static class LauncherFiles
{
    internal const string AmdProfile = "amd-hustler-1.1-r1";
    internal const string NvidiaProfile = "nvidia-tequila-v4";
    internal static string InstallFolder=>!IsolatedProfile && Environment.ProcessPath is string exe &&
        Path.GetFileName(exe).Equals("Grand Theft Auto VI.exe",StringComparison.OrdinalIgnoreCase)
        ?Path.GetDirectoryName(exe)!:"";
    internal const string NvidiaRevision = "330ec3044bb28214297d22537148ecd81efd78fd";
    public const string GameName = "game_scarlett_master.exe";
    // LEONIDA_LAUNCHER_PROFILE (an absolute folder) runs the launcher on an isolated test profile.
    private static readonly string? ProfileOverride = Environment.GetEnvironmentVariable("LEONIDA_LAUNCHER_PROFILE") is { Length: > 0 } p && Path.IsPathFullyQualified(p) ? p :
        null;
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
    private static readonly string Engines = Path.Combine(Root, "engines-v1", "series-202");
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
        return InputChoices.First(input => input.Key == key);
    }

    public static Preferences Load()
    {
        try {
            var p=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Config)) ?? new();
            if(p.ViEmotesEnabled) p=p with {Kziox=false,KzTextures=false,ExtendedShops=false};
            return p.ViEmotesEnabled || p.MusicRadio is not ("apple" or "spotify" or "deezer") ? p with { MusicRadio="" } : p;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public static void Save(Preferences preferences)
    {
        Directory.CreateDirectory(Root);
        string staged = Config + $".{Guid.NewGuid():N}.new";
        try
        {
            File.WriteAllText(staged, JsonSerializer.Serialize(preferences));
            File.Move(staged, Config, true);
        }
        finally { File.Delete(staged); }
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
        if (Hardware.Memory() is { } memory) report += $"\r\nMémoire au moment de l’export : {memory.Summary}\r\n";
        File.WriteAllText(Path.Combine(Logs, "crashes.log"), report);
        return true;
    }

    public static void PreserveEmbeddedAssets()
    {
        foreach (string name in new[] { "trailer.mp4", "poster.jpg", "logo-download.png", "gta.ico" }) MediaPath(name);
    }

    private static void RetryEngineMove(Action move)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { move(); return; }
            catch (Exception e) when (attempt < 5 && (e is IOException or UnauthorizedAccessException)
                && (e.HResult & 0xffff) is 5 or 32 or 33)
            {
                System.Threading.Thread.Sleep(40 << attempt);
            }
        }
    }

    private static readonly Lazy<EnginePackages> EngineStore = new(() =>
    {
        using var manifest = typeof(LauncherFiles).Assembly.GetManifestResourceStream("moteurs.json")
            ?? throw new InvalidDataException("Fiche des moteurs introuvable.");
        return new EnginePackages(Path.Combine(Root, "packages"), manifest);
    });
    internal static EnginePackages Packages => EngineStore.Value;

    // Older launchers keyed the directory on the launcher's build ID. Adopt
    // only the exact same profile, after checking every packaged file once.
    private static string? PreviousEngine(string marker, string prefix, Stream zip)
    {
        try
        {
            if (!File.Exists(marker)) return null;
            string name = File.ReadAllText(marker).Trim();
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParseExact(name[prefix.Length..], "N", out _)) return null;
            string folder = Path.Combine(Engines, name);
            if (!Directory.Exists(folder) || File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)) return null;
            zip.Position = 0;
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen:true);
            foreach (var entry in archive.Entries)
            {
                if (entry.Name.Length == 0) continue;
                string path = Path.Combine(folder, entry.FullName);
                for (var dir = Directory.GetParent(path); dir != null && dir.FullName != folder; dir = dir.Parent)
                    if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
                var file = new FileInfo(path);
                if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
                using var expected = entry.Open();
                if (expected is null) return null;
                using var installed = file.OpenRead();
                if (!SHA256.HashData(expected).AsSpan().SequenceEqual(SHA256.HashData(installed))) return null;
            }
            return folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static (string Profile, string Prefix, string Bin, string Executable, bool Ready) EngineFolder(
        string engine, bool menyooEnabled, bool viEmotesEnabled, bool framePlus, bool carLogosEnabled, string musicRadio, bool colours)
    {
        if (engine is not ("amd" or "nvidia")) throw new ArgumentOutOfRangeException(nameof(engine));
        string executable = engine=="amd" ? "hustler_game.dll" : EngineName(engine);
        string profile = engine switch { "nvidia" => NvidiaProfile, _ => AmdProfile };
        if (framePlus) profile += FramePlusModule.Profile;
        if (menyooEnabled) profile += $"-menyoo-{Menyoo.Version}";
        if (viEmotesEnabled) profile += $"-emotes-{ViEmotes.Version}-vise-{ViEmotes.ViseVersion}";
        if (carLogosEnabled) profile += $"-carswap-{RealCarLogos.Version}";
        if (musicRadio is "spotify" or "apple" or "deezer")
        {
            if (viEmotesEnabled) throw new InvalidOperationException(MusicRadio.Conflict);
            profile += "-radio-vise-1.2.2";
        }
        else if (colours && !viEmotesEnabled) profile += "-ambiance-vise-1.2.2";
        var package = Packages.Info(engine);
        string prefix = $"{profile}-{package.Size}-";
        string bin = Path.Combine(Engines, prefix + "sha-" + package.Digest[..32]);
        string adoption = bin + ".ref";
        if (File.Exists(adoption))
        {
            string name = File.ReadAllText(adoption).Trim();
            if (name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out _) &&
                File.Exists(Path.Combine(Engines, name, executable)) &&
                !File.GetAttributes(Path.Combine(Engines, name)).HasFlag(FileAttributes.ReparsePoint))
                bin = Path.Combine(Engines, name);
        }
        return (profile, prefix, bin, executable, File.Exists(Path.Combine(bin, executable)));
    }

    public static bool EngineReady(string engine, bool menyooEnabled = false, bool viEmotesEnabled = false, bool framePlus = false, bool carLogosEnabled = false, string musicRadio = "", bool colours = false) =>
        EngineFolder(engine, menyooEnabled, viEmotesEnabled, framePlus, carLogosEnabled, musicRadio, colours).Ready;

    public static string EnginePath(string engine, bool menyooEnabled = false, bool viEmotesEnabled = false, bool framePlus = false, bool carLogosEnabled = false, string musicRadio = "", bool colours = false)
    {
        var (profile, prefix, bin, executable, ready) = EngineFolder(engine, menyooEnabled, viEmotesEnabled, framePlus, carLogosEnabled, musicRadio, colours);
        string marker = Path.Combine(Engines, profile + ".txt");
        string adoption = bin + ".ref";
        Directory.CreateDirectory(Engines);
        using var zip = ready ? null : Packages.Open(engine) ?? throw new InvalidOperationException(
            $"Télécharge d’abord le moteur {engine.ToUpperInvariant()} pour ce profil.");
        if (zip != null && PreviousEngine(marker, prefix, zip) is string previous)
        {
            bin = previous;
            string temp = adoption + "." + Guid.NewGuid().ToString("N");
            try { File.WriteAllText(temp, Path.GetFileName(bin)); File.Move(temp, adoption, true); }
            finally { File.Delete(temp); }
        }
        else if (zip != null)
        {
            string staged = Path.Combine(Engines, Guid.NewGuid().ToString("N"));
            try
            {
                zip.Position = 0;
                using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
                archive.ExtractToDirectory(staged);
                if (profile.EndsWith("-radio-vise-1.2.2",StringComparison.Ordinal))
                {
                    // A change of engine, generator or mod also changes the profile marker.
                    var candidates=Directory.EnumerateDirectories(Engines,"*-radio-vise-*")
                        .Select(p=>new DirectoryInfo(p))
                        .Where(d=>!d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        .OrderByDescending(d=>new[]{d.FullName,Path.Combine(d.FullName,"native")}
                            .Max(dir=>File.GetLastWriteTimeUtc(Path.Combine(dir,"plugins","spotify_radio.ini"))));
                    string old=File.Exists(marker)?File.ReadAllText(marker).Trim():"";
                    foreach(var d in candidates.OrderByDescending(d=>d.Name==old).ThenByDescending(d=>d.Name.StartsWith(engine+"-",StringComparison.Ordinal)))
                    {
                        MusicRadio.CopySettings(d.FullName,staged);
                        if(engine=="nvidia") MusicRadio.CopySettings(d.FullName,Path.Combine(staged,"native"));
                        if(File.Exists(Path.Combine(staged,"plugins","spotify_radio.ini"))) break;
                    }
                }
                if (!File.Exists(Path.Combine(staged, executable)))
                    throw new InvalidDataException("Le paquet moteur est incomplet.");
                try { RetryEngineMove(() => Directory.Move(staged, bin)); }
                catch (IOException) when (File.Exists(Path.Combine(bin, executable))) { }
            }
            finally { if (Directory.Exists(staged)) Directory.Delete(staged, true); }
        }
        if (File.Exists(marker) && File.ReadAllText(marker) == Path.GetFileName(bin)) return bin;
        string pending = marker + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(pending, Path.GetFileName(bin));
            File.Move(pending, marker, true);
        }
        finally { File.Delete(pending); }
        return bin;
    }

    public static string EngineName(string engine) => engine is "nvidia"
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
                    if (Diagnostics.CrashProtocol.IsTequila(process.ProcessName+".exe") ||
                        process.ProcessName.Equals("hustler",StringComparison.OrdinalIgnoreCase) ||
                        process.ProcessName.StartsWith("vodka", StringComparison.OrdinalIgnoreCase) ||
                        process.ProcessName.StartsWith("clancy", StringComparison.OrdinalIgnoreCase) ||
                        process.ProcessName.StartsWith("victory", StringComparison.OrdinalIgnoreCase) ||
                        process.ProcessName.StartsWith("larp", StringComparison.OrdinalIgnoreCase) ||
                        process.ProcessName.Equals("SeriesLauncher.Vodka", StringComparison.OrdinalIgnoreCase) ||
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
        bool native=Tequila.Use(gpu,config);
        string cache = Path.Combine(Cache, native?"nvidia-tequila":EngineCache.Current(gpu.Vendor));
        Directory.CreateDirectory(cache);
        Directory.CreateDirectory(Data);
        var info = new ProcessStartInfo(Path.Combine(bin, native?"tequila.exe":EngineName(gpu.Engine)))
        {
            WorkingDirectory = nvidia ? bin : Data, UseShellExecute = false, CreateNoWindow = true
        };
        foreach (string key in info.Environment.Keys.Where(k => k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("HUSTLER_",StringComparison.OrdinalIgnoreCase) || (!nvidia && k.StartsWith("SERIES_",StringComparison.OrdinalIgnoreCase))).ToArray())
            info.Environment.Remove(key);

        string? icon = MediaPath("gta.ico");

        var env = info.Environment;
        env.Remove("SERIES_NATIVE_ONLY");
        env.Remove("TEQUILA_NATIVE_EMBED_DIR");
        if (nvidia)
        {
            bool pages=config.LargePages && LargePagePolicy.Supported;
            LargePagePolicy.Configure(env,pages,pages && LargePagePolicy.TokenHasRight());
            env["LARP_HEAT_HAZE"]="off";
        }
        else
        {
            env["LARP_WATER_DISTURBER_ORDER"]="1";
            env["LARP_KEEP_DRAW_DISTANCE"]=config.MaximumQuality || config.DrawDistance150 || config.MaxGraphics ? "1" : "0";
            env["LARP_CONSOLE"]=config.SeriesX ? "series-x" : "series-s";
            env["LARP_PC_RENDER_PACK"]=Hustler.Pack(gpu);
            env["HUSTLER_STARTS_AGAIN"]="1";
        }
        env.Remove("SERIES_EXTENDED_ENTRY");
        // Offline account declaration supported by both XStore backends.
        var owned = new List<string>(2);
        if (config.OwnsVintageViceCity) owned.Add("9PLVSSH8849X");
        if (config.OwnsUltimateUpgrade) owned.Add("9PN4LLBR8RCH");
        if (owned.Count != 0) env["LARP_OWNED"] = string.Join(",", owned);
        env.Remove("SERIES_RIDE_TRACE");
        env.Remove("SERIES_MENYOO_F7");
        if (config.MenyooEnabled && Menyoo.UsesF7(native?Path.Combine(bin,"native"):bin))
            env["SERIES_MENYOO_F7"] = "1";
        env.Remove("SERIES_NATIVE_X3");
        bool triple = FramePlusModule.UseX3(gpu, config);
        if (triple && nvidia) env["SERIES_NATIVE_X3"] = "1";
        env.Remove("SERIES_X3_CAMERA");
        env.Remove("SERIES_TIMING_LAB");
        env["LARP_CACHE_DIR"] = cache;
        env["LARP_DATA_DIR"] = Data;
        if (SaveSlots.Load().UseSecond) env["LARP_LAUNCHER_SECOND_SAVE"] = "1";
        var input = InputChoices.FirstOrDefault(choice => choice.Key == config.Input) ?? InputChoices[0];
        env["LARP_CONTROLS"] = input.Mode;
        env["LARP_PROMPTS"] = input.Prompts;
        env["LARP_LAUNCHER_MOUSE_OPTIONS"] = "1";
        bool azerty = Hardware.IsAzerty();
        env.Remove("LARP_LAUNCHER_AZERTY");
        if (azerty) env["LARP_LAUNCHER_AZERTY"] = "1";
        env["LARP_MOUSE_SENS"] = config.MouseSensitivity.ToString(CultureInfo.InvariantCulture);
        env["LARP_ADS_SENS"] = config.AimSensitivity.ToString(CultureInfo.InvariantCulture);
        env["LARP_MOUSE_INVERT_Y"] = config.InvertMouseY ? "1" : "0";
        env["LARP_WHEEL_SCROLL_INVERT"] = config.InvertWheel ? "1" : "0";
        env["LARP_DS_TRIGGERS"] = "1";
        // Real Car Logos is the only native mod: its carswap.dll loads from the
        // profile's mods folder, so every other profile keeps all mods off.
        if (!config.CarLogosEnabled && !config.KzTextures) env["LARP_NO_MODS"] = "1";
        env["LARP_TRAINER"] = "0";
        env["LARP_LAUNCHER_ADAPTER"] = gpu.Index.ToString(CultureInfo.InvariantCulture);
        env["LARP_RESOLUTION"] = size.Key;
        env["LARP_DISPLAY_MODE"] = config.Fullscreen ? "borderless" : "windowed";
        bool enhanced = config.MaxGraphics || config.MaximumQuality;
        env["LARP_MAX_GRAPHICS"] = enhanced ? "1" : "0";
        if (config.MaximumQuality) env["LARP_SERIES_MAXIMUM"] = "1";
        else env.Remove("LARP_SERIES_MAXIMUM");
        if (enhanced || config.DrawDistance150) env["LARP_DRAW_SCALE"] = "150%";
        if (enhanced) env["LARP_TEXTURE_DETAIL"] = "full";
        env["LARP_BORDERLESS_EXACT"] = "1";
        env["LARP_WINDOW_CENTER"] = FormattableString.Invariant($"{display.Screen.Bounds.Left + display.Width / 2},{display.Screen.Bounds.Top + display.Height / 2}");
        if (icon is not null) env["LARP_WINDOW_ICON"] = icon;
        env["LARP_QUIET_WINDOW"] = "1";
        env["LARP_PERF_OVERLAY"] = "off";
        if (gpu.Vendor == 0x10de)
        {
            env["LARP_PANEL_KEY"] = "f8";
            env["LARP_PIPELINE_BANNER"] = "startup";
        }
        foreach (var key in new[] { "LARP_AUDIO_ASYNC", "LARP_ASYNC_DSP" })
            if (Environment.GetEnvironmentVariable(key) == "0") env[key] = "0";
        env["LARP_NO_SETTINGS_MENU"] = "1";
        env["LARP_PIPELINE_PROGRESS_LOADING_ONLY"] = "1";
        env["LARP_LAUNCHER_SHADER_PROGRESS"] = ShaderProgress;
        env["LARP_FRAME_RATE"] = config.NativeFps.ToString(CultureInfo.InvariantCulture);
        env["LARP_GAMMA"] = "17";
        env["LARP_MOTION_BLUR"] = "off";
        bool useUltraQuality = size.Is1080p && !config.Native1080p;
        bool useNative1440p = size.Is1440p && config.Native1440p && config.SeriesX;
        // The fixed mode renders at exactly 1920x1080, without rounding to the engine's grid.
        env["LARP_RENDER_1080P"] = useUltraQuality || useNative1440p ? "0" : "1";
        // VODKA only accepts numeric scales and aligns scaled targets to 16-pixel tiles.
        env["LARP_UPSCALER_SCALE"] = (nvidia || gpu.Engine == "amd", size.Height) switch
        {
            (true, 1080) => useUltraQuality ? "0.77" : "1",
            (true, 1440) => useNative1440p ? "1" : "0.75",
            (true, 2160) => "0.5",
            _ => useNative1440p ? "1" : useUltraQuality ? "ultra quality" : "native"
        };
        env["LARP_FSR_PATH"] = Path.Combine(bin, "fsr");
        if (gpu.Engine == "amd")
        {
            env["LARP_REFLEX"] = "off";
            env["LARP_GAME_DIR"] = config.GameFolder;
            env["LARP_XESS_PATH"] = Path.Combine(bin, "xess");
            env["LARP_MNK_BINDINGS"] = BindingPath(azerty);
            env["LARP_MNK"] = input.Mode == "pad" ? "0" : "1";
            env["LARP_TEXTURE_BIAS"] = "off";
            env["LARP_DSTORAGE_CACHE_GB"] = new DriveInfo(Path.GetPathRoot(cache)!).AvailableFreeSpace > (40L<<30) ? "15" : "2";
            env["LARP_TEXTURE_DETAIL"] = "full";
            env["LARP_DRAW_SCALE"] = enhanced || config.DrawDistance150 ? "150%" : "100%";
            // Avoid oversubscribing six cores alongside streaming and game workers.
            if (Environment.ProcessorCount == 12) env["LARP_SUBRENDER_WORKERS"] = "6";
            env["LARP_ANTILAG2"] = config.XeFg ? "0" : "1";
            env["LARP_XINPUT_RUMBLE_PERCENT"] = "45";
            env["LARP_UPSCALER"] = "fsr";
            env["LARP_FSR_VERSION"] = "4.1.2";
            env["LARP_SHARPENING"] = "0";
            env["LARP_FRAME_GENERATOR"] = config.XeFg ? "xess" : "off";
            env["LARP_FRAME_GENERATION"] = config.XeFg ? (triple ? "3x" : "2x") : "off";
            env["LARP_MOUSE_RAW_THREAD"] = "1";
        }
        else
        {
            env["LARP_GAME_DIR"] = config.GameFolder;
            env["LARP_SHADER_REPLACE"] = Path.Combine(bin, "shader-replace");
            env["LARP_MNK_BINDINGS"] = BindingPath(azerty);
            if (input.Mode == "pad") env["LARP_MNK"] = "0";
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
                env["LARP_FRAME_GENERATION"] = triple ? "3x" : config.XeFgFor(gpu) ? "2x" : "off";
                if (config.XeFgFor(gpu))
                {
                    env["LARP_FRAME_GENERATOR"] = "xess";
                    env["LARP_XESS_FG"] = triple ? "3" : "2";
                    env["LARP_REFLEX"] = "off";
                }
            }
        }

        if (config.PadOnly) env["LARP_MNK"]="0";
        if ((!env.TryGetValue("LARP_MNK",out var mnk) || mnk != "0")) {
            string path=BindingPath(azerty);
            if (!File.Exists(path)) WriteLayoutCopy(path,BindingDefaults(azerty));
        }
        if (!nvidia) return info;
        if(native) Tequila.Configure(info,gpu,config,cache);
        string console = config.SeriesX ? "series-x" : "series-s";
        foreach (string arg in new[] { "run", Path.Combine(config.GameFolder, GameName), "--execute", "--console", console, "--" })
            info.ArgumentList.Add(arg);
        return info;
    }

    private static void WriteLayoutCopy(string path, string contents)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, contents);
            File.Move(temp, path, false);
        }
        catch (IOException) when (File.Exists(path)) { }
        finally { File.Delete(temp); }
    }

    // Translate the physical WASD layout once. Keep custom movement sets intact.
    internal static string BindingPath(bool azerty) => Path.Combine(Root, azerty ? "bindings-092.azerty.ini" : "bindings-092.ini");

    internal static string BindingDefaults(bool azerty)
    {
        using var reader=new StreamReader(typeof(LauncherFiles).Assembly.GetManifestResourceStream("bindings-092.ini")!);
        string template=reader.ReadToEnd();
        return azerty ? template.Replace("MoveUp = W","MoveUp = Z").Replace("MoveLeft = A","MoveLeft = Q")
            .Replace("AircraftYawLeft = Q","AircraftYawLeft = A").Replace("RB = Q,","RB = A,") : template;
    }

    private static string AzertyKeys(string text)
    {
        var assignment = new System.Text.RegularExpressions.Regex(
            @"(?m)^([ \t]*)(\w+)([ \t]*=)([^;#\r\n]*)");
        var keys = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match m in assignment.Matches(text))
            keys[m.Groups[2].Value.Replace("_","")] = m.Groups[4].Value.Trim().ToUpperInvariant();
        if (keys.GetValueOrDefault("MoveUp") != "W" || keys.GetValueOrDefault("MoveLeft") != "A" ||
            keys.GetValueOrDefault("MoveDown") != "S" || keys.GetValueOrDefault("MoveRight") != "D") return text;
        return assignment.Replace(text, m =>
        {
            string[] values = m.Groups[4].Value.Split(',');
            for (int i = 0; i < values.Length; i++)
            {
                string token = values[i].Trim();
                string? mapped = token.ToUpperInvariant() switch
                {
                    "W" => "Z", "Z" => "W", "A" => "Q", "Q" => "A", _ => null
                };
                if (mapped != null) values[i] = values[i].Replace(token, mapped);
            }
            return m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + string.Join(",", values);
        });
    }

}
