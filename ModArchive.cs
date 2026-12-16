using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal sealed record ModArchive(string Name, string Url, long Size, string Digest)
{
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    private bool Verified(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != Size) return false;
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(Digest, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> DownloadAsync(IProgress<string>? progress)
    {
        string folder = Path.Combine(LauncherFiles.Root, "updates");
        Directory.CreateDirectory(folder);
        string archive = Path.Combine(folder, Path.GetFileName(Url));
        if (Verified(archive)) return archive;
        string temp = archive + $".{Guid.NewGuid():N}.part";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            using var response = await Client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                var buffer = new byte[65536];
                int last = -1;
                int count;
                while ((count = await input.ReadAsync(buffer, timeout.Token)) > 0)
                {
                    if (output.Position + count > Size) throw new InvalidDataException($"Taille incorrecte : {Name}.");
                    await output.WriteAsync(buffer.AsMemory(0, count), timeout.Token);
                    int percent = (int)(100 * output.Position / Size);
                    if (last != percent) progress?.Report($"Téléchargement de {Name} : {percent} %");
                    last = percent;
                }
            }
            if (!Verified(temp)) throw new InvalidDataException($"Archive invalide : {Name}.");
            File.Move(temp, archive, true);
            return archive;
        }
        finally { File.Delete(temp); }
    }

    public async Task InstallAsync(string bin, Func<string, string?> select, IProgress<string>? progress = null)
    {
        string path = await DownloadAsync(progress);
        progress?.Report($"Installation de {Name}…");
        using var zip = ZipFile.OpenRead(path);
        string root = Path.GetFullPath(bin) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/') || select(name) is not string relative) continue;
            string target = Path.GetFullPath(Path.Combine(bin, relative));
            if (relative.Contains(':') || !target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Chemin invalide : {Name}.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target) && relative.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) continue;
            string temp = target + $".{Guid.NewGuid():N}.tmp";
            try
            {
                entry.ExtractToFile(temp);
                File.Move(temp, target, true);
            }
            finally { File.Delete(temp); }
        }
    }
}
