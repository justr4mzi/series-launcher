using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal sealed class GarlicException(string message) : Exception(message);

// GarlicSaves client: device sign-in, PS5 Data Transfer key derivation and PS5 save decryption.
// Adapted from Save Garage v1.55.0 engine/garlic.py, copyright (C) 2026 CoreyLyu76 and NotHGM
// (GPL-3.0 with additional terms for NotHGM's contributions; see licenses/), itself after GarlicTransfer 0.4.0. Requests go
// through Windows' own curl.exe, as Save Garage does (GarlicSaves' Cloudflare refuses some HTTP clients); the worker
// key and request bodies go to curl on its standard input, never on its command line.
internal sealed class GarlicSaves(string server, string? key)
{
    public const string DefaultServer = "https://garlicsaves.com";
    private const string DeviceName = "GTA VI Launcher";
    private static readonly Regex TokenRe = new(@"^[!#-\[\]-~]{16,512}$");
    private static readonly Regex DeviceCodeRe = new(@"^[!#-\[\]-~]{1,512}$");
    private static readonly Regex UserCodeRe = new(@"^[A-Za-z0-9](?:[A-Za-z0-9 -]{0,30}[A-Za-z0-9])?$");
    private static readonly Regex HeadRe = new(@"^HTTP/[^\r\n]*\r?\n(?:[^\r\n]+\r?\n)*\r?\n");

    public string Server { get; } = server.TrimEnd('/');
    public string? Key { get; set; } = key;

    public static bool ValidKey(string? value) => value is not null && TokenRe.IsMatch(value);

    private sealed record Answer(int Status, Dictionary<string, string> Headers, byte[] Body);

    private static string CurlPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe");

    private async Task<Answer> Curl(IEnumerable<string> args, CancellationToken cancel, int timeout = 60, bool withKey = true, string? data = null, string? output = null)
    {
        var config = new StringBuilder();
        if (withKey)
        {
            if (!ValidKey(Key)) throw new GarlicException("Connecte d’abord le lanceur à ton compte GarlicSaves.");
            config.Append($"header = \"X-Worker-Key: {Key}\"\n");
        }
        if (data is not null) config.Append($"data-raw = \"{data.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n")}\"\n");
        var start = new ProcessStartInfo(CurlPath)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string a in new[] { "-q", "-sS", "-m", timeout.ToString(), "--connect-timeout", "15", "-D", "-", "-w", @"\n%{http_code}", "-K", "-" }) start.ArgumentList.Add(a);
        if (output is not null) { start.ArgumentList.Add("-o"); start.ArgumentList.Add(output); }
        foreach (string a in args) start.ArgumentList.Add(a);
        using var process = Process.Start(start) ?? throw new GarlicException("Impossible de joindre GarlicSaves.");
        await process.StandardInput.WriteAsync(config.ToString());
        process.StandardInput.Close();
        using var stdout = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(stdout, cancel);
        var errors = process.StandardError.ReadToEndAsync(cancel);
        try { await process.WaitForExitAsync(cancel); await copy; await errors; }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch (InvalidOperationException) { }
            throw;
        }
        if (process.ExitCode != 0) throw new GarlicException("Impossible de joindre GarlicSaves. Vérifie la connexion Internet.");
        byte[] all = stdout.ToArray();
        int newline = Array.LastIndexOf(all, (byte)'\n');
        string code = Encoding.ASCII.GetString(all, newline + 1, all.Length - newline - 1).Trim();
        byte[] rest = newline < 0 ? [] : all[..newline];
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string text = Encoding.Latin1.GetString(rest);
        int consumed = 0;
        for (Match m = HeadRe.Match(text); m.Success; m = HeadRe.Match(text[consumed..]))
        {
            headers.Clear();
            foreach (string line in m.Value.Split('\n').Skip(1))
            {
                int colon = line.IndexOf(':');
                if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }
            consumed += m.Length;
        }
        return new Answer(int.TryParse(code, out int status) ? status : 0, headers, rest[consumed..]);
    }

    private static JsonElement? Object(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
        }
        catch (JsonException) { return null; }
    }

    private static string? Text(JsonElement? e, string name) =>
        e is { } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private async Task<JsonElement> Json(IEnumerable<string> args, CancellationToken cancel, int timeout = 60)
    {
        var a = await Curl(args, cancel, timeout);
        if (a.Status == 429) throw new GarlicException("GarlicSaves limite les demandes pour le moment. Réessaie dans quelques minutes.");
        if (a.Status is 401 or 403) throw new GarlicException("GarlicSaves a refusé la connexion du lanceur. Reconnecte ton compte GarlicSaves.");
        if (a.Status is < 200 or >= 300) throw new GarlicException($"GarlicSaves ne répond pas correctement (HTTP {a.Status}).");
        return Object(a.Body) ?? throw new GarlicException("Réponse de GarlicSaves invalide.");
    }

    // ------------------------------------------------------------ sign-in (device authorisation)
    public sealed record SignIn(string WorkerKey, string Username);

    public async Task<SignIn> SignInAsync(Action<string, string> showCode, CancellationToken cancel)
    {
        var code = await Curl(["-X", "POST", "-H", "Content-Type: application/json", "-H", "Accept: application/json", Server + "/api/v1/device/code"],
            cancel, 40, withKey: false, data: JsonSerializer.Serialize(new { name = DeviceName }));
        var a = Object(code.Body);
        string? deviceCode = Text(a, "device_code"), userCode = Text(a, "user_code"), link = Text(a, "verification_uri");
        if (code.Status is < 200 or >= 300 || deviceCode is null || !DeviceCodeRe.IsMatch(deviceCode) || userCode is null ||
            !UserCodeRe.IsMatch(userCode) || !Uri.TryCreate(link, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http") || !string.IsNullOrEmpty(uri.UserInfo))
            throw new GarlicException("GarlicSaves n’a pas pu démarrer la connexion.");
        double Seconds(string name, double fallback) =>
            a is { } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : fallback;
        var deadline = DateTime.UtcNow.AddSeconds(Math.Clamp(Seconds("expires_in", 600), 1, 600));
        double interval = Math.Max(3, Seconds("interval", 3));
        showCode(userCode, uri.AbsoluteUri);
        int misses = 0;
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(interval), cancel);
            if (DateTime.UtcNow >= deadline) throw new GarlicException("Le code de connexion GarlicSaves a expiré. Recommence.");
            Answer token;
            try
            {
                token = await Curl(["-X", "POST", "-H", "Content-Type: application/json", "-H", "Accept: application/json", Server + "/api/v1/device/token"],
                    cancel, 40, withKey: false, data: JsonSerializer.Serialize(new { device_code = deviceCode }));
            }
            catch (GarlicException) when (++misses < 3) { continue; }
            var t = Object(token.Body);
            string word = (Text(t, "error") ?? Text(t, "status") ?? "").Trim().ToLowerInvariant();
            if (token.Status == 429 || word == "slow_down") { interval += 5; continue; }
            if (token.Status >= 500) { if (++misses >= 3) throw new GarlicException("GarlicSaves est indisponible."); continue; }
            misses = 0;
            if (word is "authorization_pending" or "pending") continue;
            if (token.Status is >= 200 and < 300 && word == "authorized")
            {
                string? workerKey = Text(t, "worker_key");
                if (!ValidKey(workerKey)) throw new GarlicException("Réponse de GarlicSaves invalide.");
                string user = new((Text(t, "username") ?? "").Where(c => c == ' ' || !char.IsControl(c)).Take(64).ToArray());
                return new SignIn(workerKey!, user.Trim());
            }
            if (word.Contains("expired") || token.Status == 410) throw new GarlicException("Le code de connexion GarlicSaves a expiré. Recommence.");
            if (word.Contains("denied") || word is "rejected" or "declined") throw new GarlicException("La connexion à GarlicSaves a été refusée.");
            throw new GarlicException("Réponse de GarlicSaves invalide.");
        }
    }

    // ------------------------------------------------------------ jobs
    private async Task<string> Submit(List<string> args, CancellationToken cancel, int timeout)
    {
        args.InsertRange(0, ["-X", "POST"]);
        args.Add(Server + "/api/v1/jobs");
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                var j = await Json(args, cancel, timeout);
                if (Text(j, "job_id") is { Length: > 0 and < 200 } id && Regex.IsMatch(id, "^[A-Za-z0-9._-]+$")) return id;
                throw new GarlicException(Text(j, "error") is { } e ? "GarlicSaves : " + e[..Math.Min(e.Length, 120)] : "Réponse de GarlicSaves invalide.");
            }
            catch (GarlicException) when (attempt < 3) { await Task.Delay(TimeSpan.FromSeconds(3 * attempt), cancel); }
        }
    }

    private async Task<JsonElement> WaitDone(string job, TimeSpan limit, CancellationToken cancel, double every = 1)
    {
        var deadline = DateTime.UtcNow + limit;
        int down = 0;
        while (DateTime.UtcNow < deadline)
        {
            JsonElement j;
            try { j = await Json([Server + "/api/v1/jobs/" + job], cancel, 15); down = 0; }
            catch (GarlicException) when (++down < 4) { await Task.Delay(TimeSpan.FromSeconds(3 * down), cancel); continue; }
            string? status = Text(j, "status");
            if (status == "done") return j;
            if (status == "failed") throw new GarlicException("GarlicSaves n’a pas pu traiter la sauvegarde" + (Text(j, "error") is { } e ? " : " + e[..Math.Min(e.Length, 120)] : "."));
            await Task.Delay(TimeSpan.FromSeconds(every), cancel);
        }
        throw new GarlicException("GarlicSaves n’a pas répondu à temps.");
    }

    // 40 bytes for the transfer code (two AES keys, two nonce prefixes), from the 16-byte client and server values of
    // a PS5 Data Transfer handshake. Up to three requests are sent when GarlicSaves is slow, the first keys win.
    public async Task<byte[]> Derive(byte[] client, byte[] server, CancellationToken cancel)
    {
        using var all = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        all.CancelAfter(TimeSpan.FromSeconds(90));
        async Task<byte[]> One()
        {
            string job = await Submit(["-F", "operation=ppr_derive", "-F", "client_value=" + Convert.ToHexString(client).ToLowerInvariant(),
                "-F", "server_value=" + Convert.ToHexString(server).ToLowerInvariant()], all.Token, 30);
            await WaitDone(job, TimeSpan.FromSeconds(90), all.Token);
            for (int i = 0; i < 30; i++)
            {
                var r = await Json([Server + "/api/v1/jobs/" + job + "/result"], all.Token, 15);
                if (Text(r, "key1") is { } k1 && Text(r, "key2") is { } k2 && Text(r, "nonce1") is { } n1 && Text(r, "nonce2") is { } n2)
                {
                    byte[] keys = Convert.FromHexString(k1 + k2 + n1 + n2);
                    return keys.Length == 40 ? keys : throw new GarlicException("Clés de transfert invalides.");
                }
                await Task.Delay(1000, all.Token);
            }
            throw new GarlicException("GarlicSaves n’a pas fourni les clés de transfert.");
        }
        var running = new List<Task<byte[]>> { One() };
        int sent = 1;
        GarlicException last = new("GarlicSaves n’a pas fourni les clés de transfert à temps.");
        try
        {
            while (true)
            {
                var wait = Task.Delay(TimeSpan.FromSeconds(7), all.Token);
                var done = await Task.WhenAny(running.Cast<Task>().Append(wait));
                cancel.ThrowIfCancellationRequested();
                if (done is Task<byte[]> finished)
                {
                    running.Remove(finished);
                    try { return await finished; }
                    catch (GarlicException ex)
                    {
                        last = ex;
                        if (ex.Message.Contains("Reconnecte") || ex.Message.Contains("limite")) throw;
                    }
                    catch (FormatException) { last = new GarlicException("Clés de transfert invalides."); }
                    catch (OperationCanceledException) { }
                }
                if (all.IsCancellationRequested) throw last;
                if (sent < 3 && (done == wait || running.Count == 0)) { running.Add(One()); sent++; }
                else if (running.Count == 0) throw last;
            }
        }
        finally { all.Cancel(); }
    }

    // Decrypts PS5 save images in one GarlicSaves job; the result is unpacked into output, one folder per image.
    public async Task DecryptAll(IReadOnlyList<string> images, string output, Action<string> status, CancellationToken cancel)
    {
        var args = new List<string> { "--form-string", "operation=decrypt", "--form-string", "include_sce_sys=true", "--form-string", "platform=ps5" };
        foreach (string image in images) args.AddRange(["-F", $"files=@{image.Replace('\\', '/')};filename={Path.GetFileName(image)};type=application/octet-stream"]);
        status("Envoi de la sauvegarde chiffrée à GarlicSaves…");
        string job = await Submit(args, cancel, 320);
        status("Déchiffrement par GarlicSaves…");
        await WaitDone(job, TimeSpan.FromMinutes(20), cancel, 2);
        status("Récupération de la sauvegarde déchiffrée…");
        Directory.CreateDirectory(output);
        string zip = Path.Combine(output, "result.zip");
        for (int attempt = 1; ; attempt++)
        {
            var a = await Curl([Server + "/api/v1/jobs/" + job + "/result"], cancel, 320, output: zip);
            if (a.Status is >= 200 and < 300) break;
            File.Delete(zip);
            if (attempt >= 3 || a.Status is >= 400 and < 500) throw new GarlicException($"Impossible de récupérer la sauvegarde déchiffrée (HTTP {a.Status}).");
            await Task.Delay(TimeSpan.FromSeconds(3 * attempt), cancel);
        }
        var names = images.Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
        long total = 0;
        try
        {
            ZipArchive archive;
            try { archive = ZipFile.OpenRead(zip); }
            catch (InvalidDataException) { throw new InvalidDataException("La réponse de GarlicSaves n’est pas une archive valide."); }
            using var _ = archive;
            foreach (var entry in archive.Entries)
            {
                string[] parts = entry.FullName.TrimEnd('/').Split('/');
                if (entry.FullName.Contains('\\') || entry.FullName.Contains(':') || parts.Any(p => p is "" or "." or ".."))
                    throw new InvalidDataException("La réponse de GarlicSaves contient un chemin non valide.");
                if (!names.Contains(parts[0]) || entry.FullName.EndsWith('/')) continue;
                total += entry.Length;
                if (entry.Length > 256L * 1024 * 1024 || total > 1024L * 1024 * 1024) throw new InvalidDataException("La réponse de GarlicSaves est trop grande.");
                string target = Path.Combine([output, .. parts]);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target);
            }
        }
        finally { File.Delete(zip); }
    }
}
