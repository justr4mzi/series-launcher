using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class HustlerDownload
{
    const string Url="https://github.com/codyrainy-bit/hustler-by-cointoss/releases/download/v1.0.0/hustler-by-cointoss-avx2.zip";
    const string Digest="0AE62B6735B84465282FBAFB515E10FE21E22C3280A9D770FE9DAE5E759B61F1";
    const long Length=681880858;
    static readonly HttpClient Client=new() { Timeout=Timeout.InfiniteTimeSpan };
    static readonly (string Name,long Length,string Hash)[] Entries=[
        ("render.pack",813766781,"4245edeb9486e5569f6f8b2c75e678e1c222ee46899ccc6121fbe31421d97778"),
        ("render.pipelines",60791143,"8ff909cad88be9e1843682a17255a9dccb167bb0e82a3690272e033b648aaf77")];

    internal static async Task<string> Hash(string path,CancellationToken token)
    {
        await using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,262144,true);
        return Convert.ToHexString(await SHA256.HashDataAsync(file,token)).ToLowerInvariant();
    }

    internal static async Task Ensure(string folder,Action<string,double?> show,CancellationToken token)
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
        await Download(part,show,token);
        using(var archive=ZipFile.OpenRead(part))
        foreach(var entry in Entries)
        {
            var source=archive.GetEntry("bin/"+entry.Name);
            if(source==null || source.Length!=entry.Length) throw new InvalidDataException("Archive CoinToss incompatible.");
            show("Extraction de "+entry.Name+"…",null);
            string path=Path.Combine(folder,entry.Name),temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                using(var input=source.Open())
                await using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,262144,true))
                    await input.CopyToAsync(output,262144,token);
                if(await Hash(temp,token)!=entry.Hash) throw new InvalidDataException("Fichier CoinToss incorrect : "+entry.Name);
                File.Move(temp,path,true);
            }
            finally { File.Delete(temp); }
        }
        File.Delete(part);
    }

    private static async Task Download(string part,Action<string,double?> show,CancellationToken token)
    {
        for(int attempt=0;attempt<3;attempt++)
        {
            token.ThrowIfCancellationRequested();
            var file=new FileInfo(part);
            long start=file.Exists?file.Length:0;
            if(start>Length) { file.Delete(); start=0; }
            try
            {
                if(start<Length)
                {
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(90));
                    using var req=new HttpRequestMessage(HttpMethod.Get,Url);
                    req.Headers.UserAgent.ParseAdd("SeriesLauncher/6.0");
                    if(start>0) req.Headers.Range=new RangeHeaderValue(start,null);
                    using var response=await Client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
                    if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable) { File.Delete(part); continue; }
                    response.EnsureSuccessStatusCode();
                    if(response.StatusCode==HttpStatusCode.OK) start=0;
                    else if(response.StatusCode!=HttpStatusCode.PartialContent ||
                        response.Content.Headers.ContentRange is not {Length:Length} range || range.From!=start)
                        throw new InvalidDataException("Réponse de reprise CoinToss invalide.");
                    using var input=await response.Content.ReadAsStreamAsync(timeout.Token);
                    await using var output=new FileStream(part,start==0?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.None,262144,true);
                    if(output.Position!=start) throw new IOException("Le téléchargement a changé.");
                    byte[] buffer=new byte[262144];
                    long next=0;
                    while(true)
                    {
                        timeout.CancelAfter(TimeSpan.FromSeconds(90));
                        int n=await input.ReadAsync(buffer,timeout.Token);
                        if(n==0) break;
                        if(output.Position+n>Length) throw new InvalidDataException("Archive CoinToss trop grande.");
                        await output.WriteAsync(buffer.AsMemory(0,n),token);
                        if(output.Position>=next || output.Position==Length)
                        {
                            show($"CoinToss · {output.Position/1e6:N1} / {Length/1e6:N1} Mo",100d*output.Position/Length);
                            next=output.Position+1048576;
                        }
                    }
                    if(output.Position!=Length) throw new IOException("Téléchargement interrompu.");
                }
                show("Contrôle SHA-256 de l’archive CoinToss…",null);
                if((await Hash(part,token)).Equals(Digest,StringComparison.OrdinalIgnoreCase)) return;
                File.Delete(part);
            }
            catch(Exception e) when(!token.IsCancellationRequested && e is HttpRequestException or IOException or OperationCanceledException)
            {
                if(attempt==2) throw new IOException("Téléchargement CoinToss interrompu. Relance pour reprendre.",e);
                await Task.Delay(1500,token);
            }
        }
        throw new InvalidDataException("L’archive CoinToss ne correspond pas à la version attendue.");
    }
}
