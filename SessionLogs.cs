using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal sealed record SessionLogs(byte[] Zip, IReadOnlyList<string> Labels)
{
    const int MaxZip = 8 * 1024 * 1024;
    const int MaxRaw = 64 * 1024 * 1024;
    static void CheckPath(FileSystemInfo item)
    {
        if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Lien dans le dossier des journaux.");
    }

    internal static SessionLogs Capture(string logs)
    {
        var folder = new DirectoryInfo(Path.Combine(logs, Diagnostics.CrashProtocol.DiagnosticFolder));
        if (!folder.Exists) throw new InvalidDataException("Aucun journal de partie disponible.");
        CheckPath(folder.Parent!);
        CheckPath(folder);
        var files = folder.EnumerateFiles("*.log")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name), "N", out _) && f.Length > 0)
            .OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.Name).Take(3).ToArray();
        if (files.Length == 0) throw new InvalidDataException("Aucun journal de partie disponible.");
        var labels = new List<string>();
        using var buffer = new MemoryStream();
        long total = 0;
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            foreach (var file in files)
            {
                file.Refresh();
                CheckPath(file);
                using var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
                long length = input.Length;
                if (length <= 0 || length > MaxRaw - total)
                    throw new InvalidDataException("Journaux vides ou trop volumineux (64 Mio maximum). Aucun envoi.");
                total += length;
                string name = $"partie-{labels.Count + 1}.log";
                labels.Add($"{name}   ·   {file.LastWriteTime:dd/MM/yyyy HH:mm:ss}   ·   {length:N0} octets");
                var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = file.LastWriteTime;
                using var output = entry.Open();
                input.CopyTo(output);
                if (input.Position != length) throw new IOException();
            }
        }
        if (buffer.Length > MaxZip)
            throw new InvalidDataException("Le ZIP dépasse 8 Mio. Aucun journal n’a été tronqué ni envoyé.");
        return new(buffer.ToArray(), labels);
    }

    internal async Task<string> UploadAsync(Uri endpoint, CancellationToken cancel)
    {
        if (endpoint.Scheme != Uri.UriSchemeHttps && !(endpoint.IsLoopback && endpoint.Scheme == Uri.UriSchemeHttp))
            throw new InvalidOperationException();
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { Timeout = TimeSpan.FromSeconds(90), MaxResponseContentBufferSize = 4096 };
        using var body = new ByteArrayContent(Zip);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        using var response = await http.PostAsync(endpoint, body, cancel);
        if (response.StatusCode != HttpStatusCode.Created) throw new HttpRequestException();
        using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancel));
        if (result.RootElement.ValueKind != JsonValueKind.Object ||
            !result.RootElement.TryGetProperty("code",out var field) || field.ValueKind != JsonValueKind.String ||
            field.GetString() is not string code || !Regex.IsMatch(code, @"\A[A-F0-9]{12}\z"))
            throw new InvalidDataException();
        return code;
    }
}
