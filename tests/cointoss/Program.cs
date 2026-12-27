using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using LeonidaLauncher;

static void Check(bool ok,string detail)
{
    if(!ok) throw new Exception(detail);
}
string[] names=["render.pack","render.pipelines"];
if(args is ["--live",var empty])
{
    Check(!Directory.Exists(empty),"Choose a fresh profile");
    Directory.CreateDirectory(empty);
    string folder=Path.Combine(empty,"cache","amd-hustler-beta7","base");
    int last=-1;
    await HustlerDownload.Ensure(folder,(text,percent)=>{
        int step=(int)(percent??-10)/10;
        if(percent==null || step!=last) Console.WriteLine(text);
        last=step;
    },default);
    foreach(string name in names)
    {
        string path=Path.Combine(folder,name);
        Console.WriteLine($"{name} {new FileInfo(path).Length} {await HustlerDownload.Hash(path,default)}");
    }
    Check(Directory.GetFiles(folder).Length==2,"leftover download");
    return;
}
if(args.Length!=1) throw new ArgumentException("Expected path to verified base files or --live NEW_PROFILE");
var root=Directory.CreateTempSubdirectory("coin-test-");
try
{
    string archive=Path.Combine(root.FullName,"different.zip");
    using(var zip=ZipFile.Open(archive,ZipArchiveMode.Create))
    {
        zip.CreateEntry("unused.txt");
        foreach(string name in names) zip.CreateEntryFromFile(Path.Combine(args[0],name),"bin/"+name,CompressionLevel.NoCompression);
    }
    long length=new FileInfo(archive).Length;
    Console.WriteLine($"Repacked: {length} bytes");
    HttpResponseMessage Reply(string tag,long offset=0,long? total=null)
    {
        var stream=File.OpenRead(archive);
        stream.Position=offset;
        var response=new HttpResponseMessage(offset==0?HttpStatusCode.OK:HttpStatusCode.PartialContent) { Content=new StreamContent(stream) };
        response.Headers.ETag=new EntityTagHeaderValue(tag);
        response.Content.Headers.ContentLength=(total??length)-offset;
        if(offset>0) response.Content.Headers.ContentRange=new ContentRangeHeaderValue(offset,(total??length)-1,total??length);
        return response;
    }
    foreach(string mode in new[]{"resume","changed-200","changed-206","size-206"})
    {
        string dir=root.CreateSubdirectory(mode).FullName;
        string part=Path.Combine(dir,"coin.part");
        int count=0;
        using var client=new HttpClient(new Handler(req=>{
            count++;
            if(count==2)
            {
                long offset=new FileInfo(part).Length;
                Check(req.Headers.IfRange?.EntityTag?.Tag=="\"first\"" && req.Headers.Range?.Ranges.Single().From==offset && offset>0,"If-Range");
                return mode switch {
                    "resume"=>Reply("\"first\"",offset),
                    "changed-200"=>Reply("\"second\""),
                    "changed-206"=>Reply("\"second\"",offset),
                    _=>Reply("\"first\"",offset,length+1) };
            }
            Check(req.Headers.Range==null && req.Headers.IfRange==null && !File.Exists(part),"restart from zero");
            return Reply(count==1?"\"first\"":"\"second\"");
        }));
        using var stop=new CancellationTokenSource();
        try { await HustlerDownload.EnsureWith(client,dir,(_,p)=>{ if(p>0) stop.Cancel(); },stop.Token); throw new Exception("cancel"); }
        catch(OperationCanceledException) { }
        Check(File.Exists(part+".json") && File.Exists(part),"resume metadata");
        if(mode!="resume") { using var f=File.OpenWrite(part); f.WriteByte(0); }
        await HustlerDownload.EnsureWith(client,dir,(_,_)=>{},default);
        await HustlerDownload.EnsureWith(client,dir,(_,_)=>{},default);
        Check(count==(mode.EndsWith("206")?3:2) && Directory.GetFiles(dir).Length==2,mode);
        Console.WriteLine(mode+" OK");
        Directory.Delete(dir,true);
    }
    // Flip a byte inside the second stored entry, preserving its declared length.
    using(var f=File.Open(archive,FileMode.Open,FileAccess.ReadWrite))
    {
        f.Position=length-4096;
        int b=f.ReadByte();
        f.Position--;
        f.WriteByte((byte)(b^1));
    }
    foreach(string mode in new[]{"modified","unreadable","oversized"})
    {
        int count=0;
        string dir=root.CreateSubdirectory(mode).FullName;
        using var client=new HttpClient(new Handler(req=>{
            count++;
            Check(req.Headers.Range==null,"corruption must restart");
            return mode switch {
                "modified"=>Reply("\"changed\""),
                "oversized"=>Reply("\"huge\"",0,1_500_000_001),
                _=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent([1,2,3])} };
        }));
        try { await HustlerDownload.EnsureWith(client,dir,(_,_)=>{},default); throw new Exception(mode+" accepted"); }
        catch(InvalidDataException ex)
        {
            Check(mode=="oversized"?count==1:count==2 && ex.Message=="Le fichier de base AMD a changé en ligne. Une mise à jour du launcher est nécessaire.",mode);
            Check(!Directory.EnumerateFileSystemEntries(dir).Any(),"partial files");
            Console.WriteLine($"{mode}: rejected after {count} request(s), OK");
        }
    }
}
finally { root.Delete(true); }

sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token) =>
        Task.FromResult(respond(req));
}
