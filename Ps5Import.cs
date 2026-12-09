using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

// "Importer une sauvegarde PS5…": GarlicSaves sign-in, one-time pairing with the PS5, then for each import the
// download from the PS5, GarlicSaves decryption, PS5 -> Xbox/LARP conversion and installation through SaveImport.
// Nothing is installed before every slot is decrypted, converted and checked, and never while the game runs.
internal static class Ps5Import
{
    private const string User = "0009000000000001";
    private const string Service = "00000000-0000-0000-0000-00007952987a";
    private static readonly Regex Story = new(@"^SARC[0-9]{4}~[0-9a-f]{16}$", RegexOptions.IgnoreCase);
    private static string Folder => Path.Combine(LauncherFiles.Root, "ps5");
    private static string ConsoleFile => Path.Combine(Folder, "console.json");
    private static string GarlicFile => Path.Combine(Folder, "garlicsaves.bin");
    private static string KeysCache => Path.Combine(Folder, "gta6_save_tool.py");
    private static string PairingFile(Ps5Console c) => Path.Combine(Folder, $"pairing-{c.HostId}-{c.Firmware}.bin");

    // Test builds only: a profile set with LEONIDA_LAUNCHER_PROFILE may point GarlicSaves elsewhere.
    private static string Server => LauncherFiles.IsolatedProfile && Environment.GetEnvironmentVariable("LEONIDA_GARLIC_SERVER") is { Length: > 0 } s
        ? s : GarlicSaves.DefaultServer;

    // ------------------------------------------------------------ private files (DPAPI, current Windows user)
    private static void WritePrivate(string path, byte[] data)
    {
        Directory.CreateDirectory(Folder);
        string staged = path + $".{Guid.NewGuid():N}.tmp";
        File.WriteAllBytes(staged, ProtectedData.Protect(data, Encoding.ASCII.GetBytes("LeonidaLauncher.PS5"), DataProtectionScope.CurrentUser));
        File.Move(staged, path, true);
    }

    private static byte[]? ReadPrivate(string path)
    {
        try { return ProtectedData.Unprotect(File.ReadAllBytes(path), Encoding.ASCII.GetBytes("LeonidaLauncher.PS5"), DataProtectionScope.CurrentUser); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException) { return null; }
    }

    internal sealed record Account(string WorkerKey, string Username);

    public static Account? GarlicAccount()
    {
        try { return ReadPrivate(GarlicFile) is { } b ? JsonSerializer.Deserialize<Account>(b) is { } a && GarlicSaves.ValidKey(a.WorkerKey) ? a : null : null; }
        catch (JsonException) { return null; }
    }

    public static void SignOut() => File.Delete(GarlicFile);

    public static Ps5Console? SavedConsole()
    {
        try { return JsonSerializer.Deserialize<Ps5Console>(File.ReadAllText(ConsoleFile)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static void SaveConsole(Ps5Console c)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(ConsoleFile + ".new", JsonSerializer.Serialize(c));
        File.Move(ConsoleFile + ".new", ConsoleFile, true);
    }

    public static void ForgetPairing(Ps5Console c) => File.Delete(PairingFile(c));

    public static bool Paired(Ps5Console? c) => c is not null && ReadPrivate(PairingFile(c)) is { Length: 32 };

    // ------------------------------------------------------------ where the import goes
    internal sealed record Target(bool First, string Path, bool Replaces, string Name);

    private static bool HasStory(string slotRoot)
    {
        string containers = System.IO.Path.Combine(slotRoot, User, Service);
        return Directory.Exists(containers) && Directory.EnumerateDirectories(containers).Any(d => Story.IsMatch(System.IO.Path.GetFileName(d)));
    }

    // No story save at all (first slot empty, no second slot with one): the first slot. Otherwise the second.
    public static Target ChooseTarget()
    {
        var slots = SaveSlots.Load();
        bool secondHasSave = slots.SecondName is not null && HasStory(SaveSlots.SecondPath);
        if (!HasStory(LauncherFiles.Saves) && !secondHasSave) return new(true, LauncherFiles.Saves, false, slots.FirstName);
        string name = slots.SecondName ?? (slots.FirstName.Equals("Sauvegarde PS5", StringComparison.OrdinalIgnoreCase) ? "Sauvegarde PS5 (2)" : "Sauvegarde PS5");
        return new(false, SaveSlots.SecondPath, HasStory(SaveSlots.SecondPath) || Directory.Exists(SaveSlots.SecondPath) && Directory.EnumerateFileSystemEntries(SaveSlots.SecondPath).Any(), name);
    }

    // ------------------------------------------------------------ steps
    public static async Task<Account> SignIn(Action<string, string> showCode, CancellationToken cancel)
    {
        var result = await new GarlicSaves(Server, null).SignInAsync(showCode, cancel);
        var account = new Account(result.WorkerKey, result.Username);
        WritePrivate(GarlicFile, JsonSerializer.SerializeToUtf8Bytes(account));
        return account;
    }

    private static GarlicSaves Garlic() => new(Server, GarlicAccount()?.WorkerKey ?? throw new GarlicException("Connecte d’abord le lanceur à ton compte GarlicSaves."));

    private static KeyOracle Oracle(GarlicSaves garlic) => (client, server, cancel) => garlic.Derive(client, server, cancel);

    // The PS5 to use now: the saved one at its address (its system version refreshed), else the one on the network.
    public static async Task<Ps5Console> FindConsole(Action<string> status, CancellationToken cancel)
    {
        status("Recherche de la PS5 sur le réseau…");
        var saved = SavedConsole();
        if (saved is not null)
        {
            var again = (await Ps5Transfer.Discover(saved.Host, TimeSpan.FromSeconds(3), cancel)).FirstOrDefault();
            if (again is not null && again.HostId == saved.HostId) { SaveConsole(again); return again; }
        }
        var all = await Ps5Transfer.Discover(null, TimeSpan.FromSeconds(4), cancel);
        var found = all.FirstOrDefault(c => c.HostId == saved?.HostId) ?? (all.Count == 1 ? all[0] : null);
        if (found is null)
            throw new IOException(all.Count == 0
                ? "Aucune PS5 trouvée. Allume-la (écran d’accueil) et branche-la au même réseau que le PC."
                : "Plusieurs PS5 répondent sur le réseau. Éteins celles que tu n’utilises pas puis recommence.");
        SaveConsole(found);
        return found;
    }

    public static async Task Pair(Ps5Console console, Action<string> status, CancellationToken cancel)
    {
        await EnsureFirewall(status, cancel);
        byte[] prefix = await Ps5Transfer.Pair(console, Oracle(Garlic()), status, TimeSpan.FromMinutes(5), cancel);
        WritePrivate(PairingFile(console), prefix);
    }

    internal sealed record Outcome(Target Target, IReadOnlyList<string> Slots, bool BackupKept, bool Activated);

    public static async Task<Outcome> Import(Ps5Console console, Target target, Action<Ps5Transfer.Progress> report, CancellationToken cancel)
    {
        if (LauncherFiles.GameRunning()) throw new InvalidOperationException("Ferme le jeu avant d’importer une sauvegarde.");
        byte[] prefix = ReadPrivate(PairingFile(console)) is { Length: 32 } p ? p : throw new Ps5PairingExpiredException();
        var garlic = Garlic();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GTA-VI-Launcher");
        var keysTask = SaveConvert.LoadKeys(KeysCache, http, cancel);

        foreach (string stale in Directory.Exists(Folder) ? Directory.GetDirectories(Folder, "work-*") : [])
            try { Directory.Delete(stale, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        string work = Path.Combine(Folder, "work-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var images = await Ps5Transfer.Download(console, prefix, Oracle(garlic), Path.Combine(work, "ps5"), report, cancel);
            string decrypted = Path.Combine(work, "decrypted");
            await garlic.DecryptAll(images, decrypted, m => report(new(m)), cancel);
            report(new("Conversion de la sauvegarde pour le PC…"));
            var keys = await keysTask;
            string stage = Path.Combine(work, "stage");
            Directory.CreateDirectory(stage);
            var slots = ConvertAll(images, decrypted, keys, stage);
            if (target.First) KeepOtherContainers(target.Path, stage);

            report(new("Installation de la sauvegarde…"));
            cancel.ThrowIfCancellationRequested();
            bool backup = await Task.Run(() => SaveImport.Install(stage, false, target.Path), CancellationToken.None);
            bool activated = true;
            try
            {
                var current = SaveSlots.Load();
                var updated = target.First ? current with { UseSecond = false }
                    : current.WithNames(current.FirstName, current.SecondName ?? target.Name) with { UseSecond = true };
                if (updated != current) updated.Save();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { activated = false; }
            return new Outcome(target, slots, backup, activated);
        }
        finally
        {
            _ = keysTask.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
            try { Directory.Delete(work, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // Each decrypted slot -> the game's own PS5 container (from chives.dat), converted to Xbox and checked against the
    // save GarlicSaves decrypted. An Autosave slot the game never wrote is left out.
    internal static List<string> ConvertAll(IEnumerable<string> images, string decrypted, SaveConvert.Keys keys, string stage)
    {
        var slots = new List<string>();
        foreach (string image in images.OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(image);
            string folder = Path.Combine(decrypted, name);
            string inner = Path.Combine(folder, name == "sdimg_sce_sdmemory" ? "memory.dat" : name["sdimg_SAVEDATA".Length..]);
            string chives = Path.Combine(folder, "chives.dat");
            if (!File.Exists(inner)) throw new InvalidDataException($"GarlicSaves n’a pas renvoyé l’emplacement {name}.");
            byte[] jsav = File.ReadAllBytes(inner);
            if (jsav.Length >= SaveConvert.Hdr && jsav.AsSpan(0, SaveConvert.Hdr).IndexOfAnyExcept((byte)0) < 0) continue;
            byte[] container = (File.Exists(chives) ? SaveConvert.UnwrapSlayer(File.ReadAllBytes(chives)) : null)
                ?? throw new InvalidDataException($"GarlicSaves n’a pas renvoyé le conteneur de l’emplacement {name}.");
            byte[] xbox = SaveConvert.ToVersion(container, keys, SaveConvert.Xbox, jsav);
            slots.Add(SaveConvert.WriteSlot(xbox, stage));
        }
        if (slots.Count == 0) throw new InvalidDataException("La PS5 n’a envoyé aucune sauvegarde d’histoire GTA VI.");
        return slots;
    }

    // Importing into the first slot keeps what it already holds besides story saves (the player profile, settings).
    private static void KeepOtherContainers(string target, string stage)
    {
        string containers = Path.Combine(target, User, Service);
        if (!Directory.Exists(containers)) return;
        foreach (string dir in Directory.EnumerateDirectories(containers))
        {
            string name = Path.GetFileName(dir);
            if (Story.IsMatch(name) || Directory.Exists(Path.Combine(stage, name))) continue;
            foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(stage, name, Path.GetRelativePath(dir, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
        }
    }

    // ------------------------------------------------------------ Windows Firewall (pairing only: the PS5 connects to the PC)
    private const string RuleTcp = "GTA VI Launcher PS5 TCP 1004", RuleUdp = "GTA VI Launcher PS5 UDP 1006";

    private static async Task<bool> RuleExists(string name, CancellationToken cancel)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "netsh.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in new[] { "advfirewall", "firewall", "show", "rule", "name=" + name }) start.ArgumentList.Add(a);
        using var p = Process.Start(start)!;
        string output = await p.StandardOutput.ReadToEndAsync(cancel);
        await p.WaitForExitAsync(cancel);
        return p.ExitCode == 0 && output.Contains(Environment.ProcessPath ?? "\0", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task EnsureFirewall(Action<string> status, CancellationToken cancel)
    {
        if (LauncherFiles.IsolatedProfile || Environment.ProcessPath is not { } exe) return;
        if (await RuleExists(RuleTcp, cancel) && await RuleExists(RuleUdp, cancel)) return;
        status("Autorisation du pare-feu Windows (une seule fois)…");
        string Rule(string name, string protocol, int port) =>
            $"netsh advfirewall firewall delete rule name=\"{name}\" >nul 2>&1 & netsh advfirewall firewall add rule name=\"{name}\" dir=in action=allow " +
            $"program=\"{exe}\" protocol={protocol} localport={port} remoteip=localsubnet profile=any";
        try
        {
            using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c {Rule(RuleTcp, "TCP", Ps5Transfer.CommandPort)} & {Rule(RuleUdp, "UDP", Ps5Transfer.DiscoveryPort)}")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            if (p is not null) await p.WaitForExitAsync(cancel);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            status("Pare-feu non modifié. Si Windows le demande, autorise le lanceur sur les réseaux privés.");
            await Task.Delay(2500, cancel);
        }
    }
}
