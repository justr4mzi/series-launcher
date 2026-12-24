using System.Diagnostics;
using LeonidaLauncher;

using var lab = new Sandbox();
LauncherFiles.Cache = Path.Combine(lab.Root, "cache");
LauncherFiles.Root = lab.Root;
string PathIn(string relative) => Path.Combine(LauncherFiles.Cache, relative);
string Write(string relative, int bytes = 7)
{
    string file = PathIn(relative);
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    File.WriteAllBytes(file, new byte[bytes]);
    return file;
}
void Check(bool ok, string detail)
{
    if (!ok) throw new Exception(detail);
}
EngineCache.Inventory Scan() => EngineCache.Scan(default);
EngineCache.Result Remove(EngineCache.Inventory preview, CancellationToken token = default) =>
    EngineCache.Remove(preview, new Progress<double>(), token);
Check(Scan().Entries.Count == 0 && !Directory.Exists(LauncherFiles.Cache), "missing cache");
var keep = new[] { "amd-rdna-500", "amd-fusion-202", "nvidia-vodka-090", "intel-vodka", "amd-before-201", "amd-copy", "other", "qbittorrent" }
    .Select(x => Write(x + "/dstorage/data.bin")).ToList();
keep.Add(Write("qbittorrent/file.fastresume"));
keep.Add(Write("verified-resume.txt"));
keep.Add(Write("../data/saves/save.bin"));
keep.Add(Write("../updates/archive.zip"));
keep.Add(Write("../engines-v1/mods/carswap.dll"));
Check(EngineCache.Current(0x1002) == "amd-rdna-500" && EngineCache.Current(0x8086) == "intel-vodka" &&
    EngineCache.Current(0x10de) == "nvidia-vodka-090", "current paths");
string blobs = "pipelines/blobs-windows-v1-" + new string('a',64) + "-002000005235714b-plain/";
string[] legacy = { "amd", "amd-before-200", "nvidia-vodka" };
foreach (string folder in legacy)
{
    foreach (string entry in new[] { "dstorage/data.bin", "dstorage/index.bin", "dstorage/series-ranges-v1.bin",
        "images/larp-image-2d3fbea0ca5034e7.dll", "pipelines/created-pipelines.bin", "pipelines/created-shaders.bin",
        "pipelines/drawn-pipelines.txt", "pipelines/quad-pipelines.txt", blobs + "warm-manifest-v1.bin",
        blobs + "01/" + new string('c',30), "shaders/89/" + new string('f',62) }) Write(folder + "/" + entry);
}
Directory.CreateDirectory(PathIn("nvidia"));
var plan = Scan();
Check(plan.Entries.Count == 4 && plan.Bytes == 3 * 11 * 7 && plan.Skipped == 0, "inventory");
LauncherFiles.Running = true;
Check(Scan().Running && Remove(plan).Running, "game guard");
LauncherFiles.Running = false;
Check(Remove(plan, new CancellationToken(true)).Removed == 0 && Scan().Bytes == plan.Bytes, "cancel");
var result = Remove(plan);
Check(result.Removed == 4 && result.Bytes == plan.Bytes && Scan().Entries.Count == 0 &&
    legacy.All(x => !Directory.Exists(PathIn(x))) && !Directory.Exists(PathIn("nvidia")), "clean and rescan");
Console.WriteLine("Sizes, current paths, game guard, cancel, empty folders, deletion and rescan OK");

string known = Write("amd/dstorage/data.bin");
var before = Scan();
File.AppendAllText(known, "changed");
Check(Remove(before).Removed == 0 && File.Exists(known), "changed file");
using (File.Open(known, FileMode.Open, FileAccess.Read, FileShare.None))
    Check(Remove(Scan()).Skipped == 1 && File.Exists(known), "locked file");
var fresh = Scan();
keep.Add(Write("amd/notes.txt"));
keep.Add(known);
keep.Add(Write("amd-before-200/dstorage/verified-resume.txt"));
keep.Add(Write("nvidia/shaders/ff/file.fastresume"));
Check(Remove(fresh).Skipped == 1 && Scan() is { Skipped: 3, Entries.Count: 0 }, "mixed or changed folder");
Console.WriteLine("Changed, locked, unknown and protected files OK");

void Junction(string link, string target, string kind = "/J")
{
    Directory.CreateDirectory(Path.GetDirectoryName(link)!);
    var psi = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true };
    psi.ArgumentList.Add("/c"); psi.ArgumentList.Add("mklink"); psi.ArgumentList.Add(kind);
    psi.ArgumentList.Add(Path.GetFullPath(link)); psi.ArgumentList.Add(Path.GetFullPath(target));
    using var p = Process.Start(psi)!;
    p.WaitForExit();
    Check(p.ExitCode == 0, "test junction");
}
string target = PathIn("amd-fusion-202");
string candidate = PathIn("nvidia-vodka");
Write("nvidia-vodka/dstorage/data.bin");
var initial = Scan();
Directory.Move(candidate, PathIn("before-swap"));
Junction(candidate, target);
Check(Remove(initial).Removed == 0 && Scan().Skipped == 4, "swapped junction");
Directory.Delete(candidate);
Junction(Path.Combine(candidate, "dstorage"), Path.Combine(target, "dstorage"));
Check(Scan().Skipped == 4, "nested junction");
Directory.Delete(Path.Combine(candidate, "dstorage"));
string real = LauncherFiles.Cache;
LauncherFiles.Cache = Path.Combine(lab.Root, "redirect");
Junction(LauncherFiles.Cache, real);
Check(Scan().Entries.Count == 0 && Scan().Skipped == 4, "root junction");
Directory.Delete(LauncherFiles.Cache);
Check(keep.All(File.Exists), "preserve controls");
Console.WriteLine("Junctions before/after scan, active caches, saves, updates and downloads preserved OK");

LauncherFiles.Cache = real;
Directory.Delete(candidate, false); // Empty parent left by the junction test.
string Engine(string name)
{
    string path = "../engines-v1/" + name + "/";
    for (int i=0; i<85; i++) Write(path + $"shader-replace/{i:x16}.compute.dxil");
    Write(path + "xess/LICENSE.txt");
    return Write(path + "SDL3.dll");
}
foreach (string name in new[]{"series-202/amd-131-149004823","amd-131-menyoo-3.3.4-149004823",
    "amd-lab202-session","nvidia-vodka-090-180920427","intel-vodka-075-180920427","amd-131-native-x3-v2-149004823"})
    keep.Add(Engine(name));
keep.Add(Engine("amd-100862893"));
keep.Add(Write("../engines-v1/amd-100862893/custom.ini"));
keep.Add(Write("../engines-v1/amd-131.txt"));
var amd = Engine("amd-131-149004823");
var nv = Engine("nvidia-vodka-075-180920427");
var engines = Scan();
Check(engines.Entries.Count==2 && engines.Bytes==2*87*7 && engines.Entries.All(e=>e.Engine),"engine inventory");
LauncherFiles.Running = true;
Check(Remove(engines).Running, "engine game guard");
LauncherFiles.Running = false;
Check(Remove(engines,new CancellationToken(true)).Removed==0,"engine cancel");
File.AppendAllText(amd,"changed");
using(File.Open(nv,FileMode.Open,FileAccess.Read,FileShare.None))
    Check(Remove(engines).Removed==0 && File.Exists(amd),"changed and locked engines");
var ready=Scan();
var redirect=Path.Combine(Path.GetDirectoryName(amd)!,"source");
Junction(redirect,target);
Check(Remove(ready).Removed==1 && File.Exists(amd) && !File.Exists(nv),"nested junction and clean engine");
Directory.Delete(redirect);
Check(Remove(Scan()).Removed==1 && !File.Exists(amd) && keep.All(File.Exists),"protected profiles");
var linked = Engine("nvidia-156700972");
var stale = Scan();
File.Delete(linked);
Junction(linked, keep[0], "/H");
Check(Remove(stale).Removed==0 && Scan().Entries.Count==0 && File.Exists(linked) && File.Exists(keep[0]),"shared files protected");
Console.WriteLine("Legacy engines, locks, cancellation, changes, redirects and protected profiles OK");

sealed class Sandbox : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("cache-test-").FullName;
    public void Dispose() => Directory.Delete(Root, recursive: true);
}

namespace LeonidaLauncher
{
    internal static class LauncherFiles
    {
        public static string Cache = "";
        public static string Root = "";
        public static bool Running;
        public static bool GameRunning() => Running;
    }
}
