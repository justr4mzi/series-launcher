using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

/// Les moteurs ne sont plus dans l'EXE : seul celui de la carte est téléchargé, puis vérifié (taille et SHA-256).
internal sealed class EnginePackages
{
    internal sealed record Package(
        [property: JsonPropertyName("nom")] string Name,
        [property: JsonPropertyName("adresse")] string Url,
        [property: JsonPropertyName("octets")] long Size,
        [property: JsonPropertyName("sha256")] string Digest);

    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly string folder;
    private readonly IReadOnlyDictionary<string, Package> packages;
    private readonly SemaphoreSlim gate = new(1, 1);
    /// Sans aucune donnée reçue pendant ce temps, le téléchargement s'arrête ; il reprendra où il en était.
    internal TimeSpan Stalled { get; init; } = TimeSpan.FromSeconds(60);

    internal EnginePackages(string folder, Stream manifest)
    {
        this.folder = folder;
        packages = JsonSerializer.Deserialize<Dictionary<string, Package>>(manifest) ?? throw new InvalidDataException("Fiche des moteurs illisible.");
    }

    internal EnginePackages(string folder,string key,Package package)
    {
        this.folder=folder;
        packages=new Dictionary<string,Package>{{key,package}};
    }

    internal Package Info(string engine) => packages.TryGetValue(engine, out var p) ? p : throw new ArgumentOutOfRangeException(nameof(engine));
    private string FilePath(string engine) => Path.Combine(folder, $"{engine}-{Info(engine).Digest[..32]}.zip");

    /// Le paquet vérifié, ou null s'il faut le télécharger.
    internal FileStream? Open(string engine)
    {
        var info = Info(engine);
        string path = FilePath(engine);
        if (!File.Exists(path)) return null;
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (stream.Length == info.Size && Matches(stream, info.Digest)) { stream.Position = 0; return stream; }
        }
        catch { stream.Dispose(); throw; }
        stream.Dispose();
        return null;
    }

    private static bool Matches(Stream stream, string digest)
    {
        stream.Position = 0;
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(digest, StringComparison.OrdinalIgnoreCase);
    }

    /// Télécharge le paquet s'il manque. `progress` : octets reçus, taille totale.
    internal async Task EnsureAsync(string engine, IProgress<(long Done, long Total)>? progress, CancellationToken cancel)
    {
        await gate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            using (var ready = await Task.Run(() => Open(engine), cancel).ConfigureAwait(false)) if (ready != null) return;
            var info = Info(engine);
            Directory.CreateDirectory(folder);
            string path = FilePath(engine), part = path + ".part";
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (have > info.Size) { File.Delete(part); have = 0; }
            long free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace;
            long needed=info.Size-have+(engine=="textures" ? 1536L<<20 : 1L<<30);
            if (free < needed) throw new IOException($"Il faut {needed / (double)(1L << 30):N1} Gio libres pour {info.Name}.");
            await using (var output = new FileStream(part, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1 << 16, true))
            {
                output.Position = output.Length;
                if (output.Length < info.Size) await Receive(info, output, progress, cancel).ConfigureAwait(false);
                await output.FlushAsync(cancel).ConfigureAwait(false);
                if (output.Length != info.Size) throw new IOException("Téléchargement interrompu. Il reprendra au prochain essai.");
                if (!await Task.Run(() => Matches(output, info.Digest), cancel).ConfigureAwait(false))
                {
                    output.SetLength(0);
                    throw new InvalidDataException($"Moteur {info.Name} abîmé pendant le téléchargement. Réessaie.");
                }
            }
            cancel.ThrowIfCancellationRequested();
            File.Move(part, path, true);
        }
        finally { gate.Release(); }
    }

    private async Task Receive(Package info, FileStream output, IProgress<(long, long)>? progress, CancellationToken cancel)
    {
        using var stalled = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stalled.CancelAfter(Stalled);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, info.Url);
            if (output.Length > 0) request.Headers.Range = new RangeHeaderValue(output.Length, null);
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stalled.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            // Le serveur renvoie tout, ou une autre partie que celle demandée : on repart du début.
            if (output.Length > 0 && response.StatusCode is not HttpStatusCode.PartialContent) output.SetLength(0);
            else if (output.Length > 0 && response.Content.Headers.ContentRange?.From != output.Length)
            {
                output.SetLength(0);
                throw new IOException("Reprise refusée par le serveur. Réessaie.");
            }
            await using var input = await response.Content.ReadAsStreamAsync(stalled.Token).ConfigureAwait(false);
            var buffer = new byte[1 << 16];
            long told = 0;
            int count;
            while ((count = await input.ReadAsync(buffer, stalled.Token).ConfigureAwait(false)) > 0)
            {
                stalled.CancelAfter(Stalled);
                if (output.Length + count > info.Size) { output.SetLength(0); throw new InvalidDataException($"Taille incorrecte : {info.Name}."); }
                await output.WriteAsync(buffer.AsMemory(0, count), stalled.Token).ConfigureAwait(false);
                if (Environment.TickCount64 - told < 100 && output.Position != info.Size) continue;
                told = Environment.TickCount64;
                progress?.Report((output.Position, info.Size));
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new IOException("Connexion trop lente ou coupée. Le téléchargement reprendra au prochain essai.");
        }
    }

    /// À appeler après un démarrage réussi : retire les paquets de l'autre carte et des anciennes versions.
    internal long Clean(string engine)
    {
        if (!Directory.Exists(folder)) return 0;
        string keep = Path.GetFileName(FilePath(engine));
        long freed = 0;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
        {
            if (file.Name.Equals(keep, StringComparison.OrdinalIgnoreCase) || file.Name.Equals(keep + ".part", StringComparison.OrdinalIgnoreCase) ||
                file.Attributes.HasFlag(FileAttributes.ReparsePoint) || !IsOurs(file.Name)) continue;
            try { long size = file.Length; file.Delete(); freed += size; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return freed;
    }

    private bool IsOurs(string name) => packages.Keys.Any(k => name.StartsWith(k + "-", StringComparison.OrdinalIgnoreCase)) &&
        (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".zip.part", StringComparison.OrdinalIgnoreCase));
}
