using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LeonidaLauncher;

// Usage : dotnet run -c Release -- <dossier moteurs-6.3.1> <dossier de travail vide>
Console.OutputEncoding = Encoding.UTF8;
string source = args[0], work = args[1];
Directory.CreateDirectory(work);
if (Directory.EnumerateFileSystemEntries(work).Any()) throw new Exception("Le dossier de travail doit être vide.");
int port = 18631, cut = 0; bool ranges = true, spoil = false, hang = false;
var asked = new List<string>();
using var server = new HttpListener();
server.Prefixes.Add($"http://127.0.0.1:{port}/");
server.Start();
_ = Task.Run(async () =>
{
    while (server.IsListening)
    {
        HttpListenerContext c;
        try { c = await server.GetContextAsync(); } catch { return; }
        _ = Task.Run(async () =>
        {
            try
            {
                string name = Path.GetFileName(c.Request.Url!.AbsolutePath), range = c.Request.Headers["Range"] ?? "";
                lock (asked) asked.Add(name + " " + range);
                if (name is not ("moteur-amd.zip" or "moteur-nvidia.zip")) { c.Response.StatusCode=404; c.Response.Close(); return; }
                using var f = new FileStream(Path.Combine(source, name), FileMode.Open, FileAccess.Read, FileShare.Read);
                long from = ranges && range != "" ? long.Parse(range["bytes=".Length..^1]) : 0;
                if (from > 0) { c.Response.StatusCode = 206; c.Response.Headers["Content-Range"] = $"bytes {from}-{f.Length - 1}/{f.Length}"; }
                f.Position = from;
                c.Response.ContentLength64 = f.Length - from;
                var b = new byte[1 << 16]; long sent = 0; int n;
                while ((n = f.Read(b)) > 0)
                {
                    if (spoil && sent == 0) b[1000] ^= 1;
                    await c.Response.OutputStream.WriteAsync(b.AsMemory(0, n)); sent += n;
                    if (cut > 0 && sent >= cut) { if (hang) await Task.Delay(5000); c.Response.Abort(); return; }
                }
                c.Response.Close();
            }
            catch { }
        });
    }
});
string json = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Path.Combine(source, "moteurs.json")),
    @"https://github\.com/justr4mzi/series-launcher/releases/download/v[0-9.]+/", $"http://127.0.0.1:{port}/");
EnginePackages New(string dir) => new(Path.Combine(work, dir), new MemoryStream(Encoding.UTF8.GetBytes(json))) { Stalled = TimeSpan.FromSeconds(1) };
void Check(string what, bool ok) { Console.WriteLine((ok ? "OK    " : "ECHEC ") + what); if (!ok) Environment.ExitCode = 1; }
async Task<Exception?> Try(EnginePackages p, string e, CancellationToken t = default) { try { await p.EnsureAsync(e, null, t); return null; } catch (Exception x) { return x; } }
string[] Files(string dir) => Directory.Exists(Path.Combine(work, dir)) ? Directory.GetFiles(Path.Combine(work, dir)).Select(f => Path.GetFileName(f)!).ToArray() : [];

foreach (string e in new[] { "amd", "nvidia" })
{
    asked.Clear();
    var p = New(e); long last = 0;
    Check($"{e} : absent au départ", p.Open(e) == null);
    await p.EnsureAsync(e, new Now(v => last = v.Done), default);
    using (var z = p.Open(e)) using (var a = new ZipArchive(z!, ZipArchiveMode.Read)) Check($"{e} : reçu, vérifié, lisible ({a.Entries.Count} fichiers)", last == p.Info(e).Size);
    Check($"{e} : seul ce moteur est demandé", asked.Count == 1 && asked[0].StartsWith($"moteur-{e}.zip"));
    await New(e).EnsureAsync(e, null, default);
    Check($"{e} : déjà là, rien n'est redemandé", asked.Count == 1);
}
{
    asked.Clear(); cut = 30_000_000; var p = New("coupure");
    var x = await Try(p, "amd"); cut = 0;
    long part = new FileInfo(Directory.GetFiles(Path.Combine(work, "coupure")).Single()).Length;
    Check($"coupure : erreur claire, {part} octets gardés ({x?.GetType().Name})", x != null && part > 0 && p.Open("amd") == null);
    Check("coupure : reprise au même endroit", await Try(New("coupure"), "amd") == null && asked[1] == $"moteur-amd.zip bytes={part}-");
    Check("coupure : plus de fichier partiel", Files("coupure").Length == 1);
}
{
    asked.Clear(); cut = 10_000_000; hang = true; var w = Stopwatch.StartNew(); var x = await Try(New("fige"), "amd"); cut = 0; hang = false;
    Check($"connexion figée : arrêt après {w.Elapsed.TotalSeconds:N1} s ({x?.Message})", x is IOException && w.Elapsed.TotalSeconds < 4);
    ranges = false; Check("serveur sans reprise : repart du début", await Try(New("fige"), "amd") == null); ranges = true;
}
{
    spoil = true; var p = New("abime"); var x = await Try(p, "amd"); spoil = false;
    Check("fichier abîmé : refusé", x is InvalidDataException && p.Open("amd") == null);
    Check("fichier abîmé : l'essai suivant réussit", await Try(p, "amd") == null);
    string f = Directory.GetFiles(Path.Combine(work, "abime")).Single();
    using (var s = File.OpenWrite(f)) { s.Position = 5000; s.WriteByte(0xAA); s.WriteByte(0x55); }
    Check("paquet modifié sur le disque : refusé au lancement suivant", New("abime").Open("amd") == null);
    Check("paquet modifié : refusé dans la même session", p.Open("amd") == null);
    Check("paquet modifié : remplacé", await Try(New("abime"), "amd") == null);
}
{
    using var stop = new CancellationTokenSource(); stop.Cancel();
    Check("annulation", await Try(New("annule"), "amd", stop.Token) is OperationCanceledException);
    var p = New("change"); await p.EnsureAsync("amd", null, default); await p.EnsureAsync("nvidia", null, default);
    File.WriteAllText(Path.Combine(work, "change", "amd-ancien.zip"), "x"); File.WriteAllText(Path.Combine(work, "change", "note-du-joueur.txt"), "x");
    long freed = p.Clean("nvidia"); var left = Files("change");
    Check($"changement de carte : {freed} octets libérés, le reste intact", left.Length == 2 && left.Contains("note-du-joueur.txt") && left.Any(n => n.StartsWith("nvidia-")));
    asked.Clear(); var two = New("double"); await Task.WhenAll(two.EnsureAsync("amd", null, default), two.EnsureAsync("amd", null, default));
    Check("deux demandes en même temps : un seul téléchargement", asked.Count == 1);
}
server.Stop();
{
    var x = await Try(new EnginePackages(Path.Combine(work, "horsligne"), new MemoryStream(Encoding.UTF8.GetBytes(json))), "amd");
    Check($"sans Internet : erreur, rien de cassé ({x?.GetType().Name})", x is System.Net.Http.HttpRequestException);
    x = await Try(New("horsligne"), "amd"); Check($"sans Internet, délai court ({x?.GetType().Name})", x is System.Net.Http.HttpRequestException or IOException);
    Check("sans Internet : moteur déjà là, tout marche", await Try(New("amd"), "amd") == null);
}
Console.WriteLine(Environment.ExitCode == 0 ? "Tout est bon." : "Il y a des échecs.");
class Now(Action<(long Done, long Total)> f) : IProgress<(long Done, long Total)> { public void Report((long Done, long Total) v) => f(v); }
