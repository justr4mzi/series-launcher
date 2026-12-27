using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class HustlerDownload
{
    const string Url="https://github.com/codyrainy1/hustler-by-cointoss/releases/download/v1.0.0/hustler-by-cointoss-avx2.zip";
    const long MaxBytes=1_500_000_000;
    const string Changed="Le fichier de base AMD a changé en ligne. Une mise à jour du launcher est nécessaire.";
    sealed record Resume(string? ETag,long Total);
    static readonly HttpClient Client=new() { Timeout=Timeout.InfiniteTimeSpan };
    static readonly (string Name,long Length,string Hash)[] Entries=[
        ("render.pack",813766781,"4245edeb9486e5569f6f8b2c75e678e1c222ee46899ccc6121fbe31421d97778"),
        ("render.pipelines",60791143,"8ff909cad88be9e1843682a17255a9dccb167bb0e82a3690272e033b648aaf77")];

    internal static async Task<string> Hash(string path,CancellationToken token)
    {
        await using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,262144,true);
        return Convert.ToHexString(await SHA256.HashDataAsync(file,token)).ToLowerInvariant();
    }

    internal static Task Ensure(string folder,Action<string,double?> show,CancellationToken token) =>
        EnsureWith(Client,folder,show,token);

    internal static async Task EnsureWith(HttpClient client,string folder,Action<string,double?> show,CancellationToken token)
    {
        Directory.CreateDirectory(folder);
        string part=Path.Combine(folder,"coin.part");
        show("Vérification des fichiers de base…",null);
        bool ready=true;
        foreach(var entry in Entries)
        {
            var file=new FileInfo(Path.Combine(folder,entry.Name));
            if(!file.Exists || file.Length!=entry.Length || await Hash(file.FullName,token)!=entry.Hash) { ready=false; break; }
        }
        if(ready) return;
        for(int attempt=0;attempt<2;attempt++)
        {
            await Download(client,part,show,token);
            string stage=Directory.CreateDirectory(Path.Combine(folder,Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                using(var archive=ZipFile.OpenRead(part))
                foreach(var entry in Entries)
                {
                    var source=archive.GetEntry("bin/"+entry.Name);
                    if(source==null || source.Length!=entry.Length) throw new InvalidDataException(entry.Name);
                    show("Extraction de "+entry.Name+"…",null);
                    string temp=Path.Combine(stage,entry.Name);
                    using(var input=source.Open())
                    await using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,262144,true))
                    {
                        byte[] buffer=new byte[262144];
                        int n;
                        while((n=await input.ReadAsync(buffer,token))!=0)
                        {
                            if(output.Position+n>entry.Length) throw new InvalidDataException(entry.Name);
                            await output.WriteAsync(buffer.AsMemory(0,n),token);
                        }
                    }
                    show("Vérification SHA-256 de "+entry.Name+"…",null);
                    if(await Hash(temp,token)!=entry.Hash) throw new InvalidDataException(entry.Name);
                }
                token.ThrowIfCancellationRequested();
                foreach(var entry in Entries)
                    File.Move(Path.Combine(stage,entry.Name),Path.Combine(folder,entry.Name),true);
                Reset(part);
                return;
            }
            catch(Exception e) when(e is InvalidDataException or EndOfStreamException or NotSupportedException)
            {
                Reset(part);
                if(attempt!=0) throw new InvalidDataException(Changed,e);
                show("Archive illisible ou fichier incorrect. Nouvel essai…",null);
            }
            finally { Directory.Delete(stage,true); }
        }
    }

    static void Reset(string part)
    {
        File.Delete(part);
        File.Delete(part+".json");
    }

    static Resume? ReadResume(string part)
    {
        var metadata=new FileInfo(part+".json");
        if(!metadata.Exists || metadata.Length>4096) return null;
        try { return JsonSerializer.Deserialize<Resume>(File.ReadAllText(metadata.FullName)); }
        catch(JsonException) { return null; }
    }

    private static async Task Download(HttpClient client,string part,Action<string,double?> show,CancellationToken token)
    {
        for(int attempt=0;attempt<3;attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var previous=ReadResume(part);
                long start=File.Exists(part)?new FileInfo(part).Length:0;
                using var req=new HttpRequestMessage(HttpMethod.Get,Url);
                req.Headers.UserAgent.ParseAdd("SeriesLauncher/6.0.2");
                if(start>0 && previous is {Total:>0 and <=MaxBytes} && start<=previous.Total)
                {
                    if(start==previous.Total) return; // Extraction interrupted; both hashes are still mandatory.
                    if(EntityTagHeaderValue.TryParse(previous.ETag,out var tag) && !tag.IsWeak && tag.Tag!="*")
                    {
                        req.Headers.Range=new RangeHeaderValue(start,null);
                        req.Headers.IfRange=new RangeConditionHeaderValue(tag);
                    }
                }
                if(req.Headers.Range==null) { Reset(part); start=0; }
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(90));
                using var response=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
                if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable) { Reset(part); continue; }
                response.EnsureSuccessStatusCode();
                var headers=response.Content.Headers;
                string? etag=response.Headers.ETag?.ToString();
                long total;
                if(response.StatusCode==HttpStatusCode.OK)
                {
                    // If-Range mismatch: this response already contains the new full archive.
                    Reset(part);
                    start=0;
                    total=headers.ContentLength??0;
                }
                else if(response.StatusCode==HttpStatusCode.PartialContent && start>0 &&
                        headers.ContentRange is {Unit:"bytes",Length:long size} range)
                {
                    total=size;
                    if(total>MaxBytes) { Reset(part); throw new InvalidDataException("Archive CoinToss trop grande."); }
                    if(previous!.Total!=total || previous.ETag!=etag || range.From!=start || range.To!=total-1 ||
                        (headers.ContentLength is long length && length!=total-start))
                    { Reset(part); continue; }
                }
                else { Reset(part); throw new InvalidDataException("Réponse de reprise CoinToss invalide."); }
                if(total<=0 || total>MaxBytes) throw new InvalidDataException("Taille de l’archive CoinToss absente ou supérieure à 1,5 Go.");
                if(start==0) File.WriteAllText(part+".json",JsonSerializer.Serialize(new Resume(etag,total)));
                using var input=await response.Content.ReadAsStreamAsync(timeout.Token);
                await using var output=new FileStream(part,start==0?FileMode.CreateNew:FileMode.Append,FileAccess.Write,FileShare.None,262144,true);
                if(output.Position!=start) throw new IOException("Le téléchargement a changé.");
                byte[] buffer=new byte[262144];
                long next=0;
                while(true)
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(90));
                    int n=await input.ReadAsync(buffer,timeout.Token);
                    if(n==0) break;
                    if(output.Position+n>total) throw new InvalidDataException("Archive CoinToss trop grande.");
                    await output.WriteAsync(buffer.AsMemory(0,n),token);
                    if(output.Position>=next || output.Position==total)
                    {
                        show($"CoinToss · {output.Position/1e6:N1} / {total/1e6:N1} Mo",100d*output.Position/total);
                        next=output.Position+1048576;
                    }
                }
                if(output.Position!=total) throw new IOException("Téléchargement interrompu.");
                return;
            }
            catch(Exception e) when(!token.IsCancellationRequested && e is HttpRequestException or IOException or OperationCanceledException)
            {
                if(attempt==2) throw new IOException("Téléchargement CoinToss interrompu. Relance pour reprendre.",e);
                await Task.Delay(1500,token);
            }
        }
        throw new IOException("Réponse de reprise CoinToss invalide. Relance le téléchargement.");
    }
}
