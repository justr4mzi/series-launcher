using System.Security.Cryptography;
using LeonidaLauncher;

var dir = Directory.CreateTempSubdirectory("delta-tests-");
try
{
    string PathIn(string name)=>Path.Combine(dir.FullName,name);
    string output=PathIn("new");
    string digest(byte[] data)=>Convert.ToHexString(SHA256.HashData(data));
    byte[] original="abcdefghijklmnop"u8.ToArray();
    byte[] expected="mnoXYZabcd"u8.ToArray();
    File.WriteAllBytes(PathIn("old"),original);
    using(var file=new BinaryWriter(File.Create(PathIn("patch"))))
    {
        file.Write("SLD1"u8);
        file.Write(SHA256.HashData(original));
        file.Write(12);file.Write(3);
        file.Write(-1);file.Write(3);file.Write("XYZ"u8);
        file.Write(0);file.Write(4);
    }
    void Apply()=>UpdateDelta.Apply(PathIn("old"),PathIn("patch"),output,expected.Length,digest(expected),default);
    Apply();
    if (!File.ReadAllBytes(output).SequenceEqual(expected)) throw new Exception();
    var valid=File.ReadAllBytes(PathIn("patch"));
    foreach(int pos in new[]{0,6,36,40,44,52,valid.Length-1,valid.Length,valid.Length+1})
    {
        File.Delete(output);
        var damaged=valid.ToArray();
        if(pos<valid.Length) damaged[pos]^=0xff;
        else if(pos==valid.Length) damaged=valid[..^1];
        else damaged=[..valid,0];
        File.WriteAllBytes(PathIn("patch"),damaged);
        try { Apply(); throw new Exception("Corrupt patch accepted"); }
        catch(Exception ex) when(ex is IOException or InvalidDataException) {}
    }
    Console.WriteLine("Delta copy, insert, corruption, bounds, truncation, source and target digests OK");
    if(args.Length==3)
    {
        File.Delete(output);
        using var target=File.OpenRead(args[2]);
        var sha=Convert.ToHexString(SHA256.HashData(target));
        UpdateDelta.Apply(args[0],args[1],output,target.Length,sha,default);
        using var rebuilt=File.OpenRead(output);
        if(Convert.ToHexString(SHA256.HashData(rebuilt))!=sha) throw new Exception();
        Console.WriteLine($"Rebuilt {rebuilt.Length} bytes from {new FileInfo(args[1]).Length} delta bytes: {sha}");
    }
}
finally { dir.Delete(true); }
