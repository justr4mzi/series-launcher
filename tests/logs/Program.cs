using System.IO.Compression;
using LeonidaLauncher;

var root = Directory.CreateTempSubdirectory("series-test-");
try
{
    var folder = root.CreateSubdirectory("crash-reports");
    File.WriteAllText(Path.Combine(folder.FullName,"crashes.log"),"not a session");
    void Reject()
    {
        try { SessionLogs.Capture(root.FullName); throw new Exception("Invalid selection"); }
        catch (InvalidDataException) {}
    }
    Reject();
    var content = new List<byte[]>();
    var paths = new List<string>();
    for (int i=0;i<4;i++)
    {
        var path = Path.Combine(folder.FullName,Guid.NewGuid().ToString("N")+".log");
        paths.Add(path);
        var bytes = new byte[128000+i];
        new Random(i).NextBytes(bytes);
        content.Add(bytes);
        File.WriteAllBytes(path,bytes);
        File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddMinutes(i-5));
        if(SessionLogs.Capture(root.FullName).Labels.Count!=Math.Min(i+1,3)) throw new Exception("Count");
    }
    var logs = SessionLogs.Capture(root.FullName);
    File.WriteAllText(paths[3],"changed after preview");
    using (var writer=File.Open(paths[3],FileMode.Open,FileAccess.Write,FileShare.Read))
    {
        try { SessionLogs.Capture(root.FullName); throw new Exception("Active writer"); }
        catch(IOException) {}
    }
    using var archive = new ZipArchive(new MemoryStream(logs.Zip));
    if(archive.Entries.Count!=3)throw new Exception("Count");
    for(int i=0;i<3;i++)
    {
        using var entry=archive.GetEntry($"partie-{i+1}.log")!.Open();
        using var bytes=new MemoryStream();
        entry.CopyTo(bytes);
        if(!bytes.ToArray().SequenceEqual(content[3-i]))throw new Exception("Changed bytes");
    }
    using(var file=File.Create(paths[3]))file.SetLength(64L*1024*1024+1);
    Reject();
    var large=new byte[9*1024*1024];
    new Random(7).NextBytes(large);
    File.WriteAllBytes(paths[3],large);
    Reject();
    if(args.Length==1)
    {
        var url=new Uri(args[0]);
        if(!url.IsLoopback)throw new Exception("Local tests only");
        try { await logs.UploadAsync(new Uri(url,"/unavailable"),CancellationToken.None); throw new Exception("Missing HTTP failure"); }
        catch(HttpRequestException) {}
        var code=await logs.UploadAsync(url,CancellationToken.None);
        if(await logs.UploadAsync(url,CancellationToken.None)!=code)throw new Exception("Duplicate");
        foreach(var bytes in content.Skip(1).Reverse())
            Console.WriteLine(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        Console.WriteLine(code);
    }
    Console.WriteLine("Raw bytes, snapshot, ordering, one to three logs, exclusions and size limit OK");
}
finally {root.Delete(true);}
