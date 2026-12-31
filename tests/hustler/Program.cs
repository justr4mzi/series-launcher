using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Windows.Forms;

if(Path.GetFileName(Environment.ProcessPath)=="tequila.exe" && Environment.GetEnvironmentVariable("TEQUILA_NATIVE_EMBED_DIR") is string embed)
{
    if(args.Length!=6 || args[0]!="run" || Environment.CurrentDirectory!=Path.GetDirectoryName(Environment.ProcessPath)) Environment.Exit(8);
    int exit=int.Parse(Environment.GetEnvironmentVariable("TEST_EXIT")!);
    if(exit==76) Console.WriteLine("engine         native: not used: memory, Resizable BAR");
    File.WriteAllText(Path.Combine(embed,"state.json"),"""{"stepLine":"Step 2 of 2","countLine":"1 of 5","doingLine":"Building pipelines","percent":20,"indeterminate":false,"canPlayNow":true,"playLabel":"Play now"}""");
    Thread.Sleep(700);
    Environment.Exit(exit);
}
if(Path.GetFileName(Environment.ProcessPath)=="hustler.exe" && Environment.GetEnvironmentVariable("LEONIDA_LAUNCHER_PROFILE") is string mock)
{
    if(args.Length!=0 || Environment.CurrentDirectory!=Path.Combine(mock,"data")) Environment.Exit(8);
    if(Environment.GetEnvironmentVariable("TEST_AMD_LINE") is string line)
    {
        Console.Error.WriteLine(line);
        Console.Error.WriteLine("engine shutdown");
        Environment.Exit(1);
    }
    Thread.Sleep(Environment.GetEnvironmentVariable("HUSTLER_STARTS_AGAIN")=="0"?3000:1100);
    Environment.Exit(Environment.GetEnvironmentVariable("HUSTLER_STARTS_AGAIN")=="1"?75:0);
}
var lab=Directory.CreateTempSubdirectory("launcher-smoke-");
Environment.SetEnvironmentVariable("LEONIDA_LAUNCHER_PROFILE",lab.FullName);
Environment.SetEnvironmentVariable("LARP_ALIAS_TEST","1");
Environment.SetEnvironmentVariable("LARP_SHARPENING","1");
var assembly=Assembly.LoadFrom(Path.GetFullPath(args[0]));
Type T(string name)=>assembly.GetType("LeonidaLauncher."+name,true)!;
object Call(string type,string method,params object[] args)=>T(type).GetMethod(method,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.Invoke(null,args)!;
void Require(bool test,string name) { if(!test) throw new Exception(name); }
try
{
    var display=Activator.CreateInstance(T("Display"),Screen.PrimaryScreen,null)!;
    using var manifest=JsonDocument.Parse(assembly.GetManifestResourceStream("moteurs.json")!);
    foreach(string name in new[]{"amd","nvidia"})
    {
        Require(assembly.GetManifestResourceInfo(name+".zip")==null,"engine embedded: "+name);
        var entry=manifest.RootElement.GetProperty(name);
        string hash=entry.GetProperty("sha256").GetString()!;
        long length=entry.GetProperty("octets").GetInt64();
        string source=Path.Combine(Environment.GetEnvironmentVariable("SERIES_TEST_PACKAGES")??".","moteur-"+name+".zip");
        using var package=File.OpenRead(source);
        Require(package.Length==length && Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(package))
            .Equals(hash,StringComparison.OrdinalIgnoreCase),name);
        File.Copy(source,Path.Combine(lab.CreateSubdirectory("packages").FullName,name+"-"+hash[..32]+".zip"));
    }
    var size=Activator.CreateInstance(T("SizeChoice"),1920,1080)!;
    foreach(uint vendor in new uint[]{0x1002,0x10de})
    foreach(bool x in new[]{true,false})
    foreach(int mode in new[]{0,1,2})
    foreach(int fg in new[]{0,2,3})
    {
        var gpu=Activator.CreateInstance(T("GraphicsCard"),0u,vendor,0x73dfu,0u,vendor==0x1002?"AMD Radeon RX 6700 XT":"NVIDIA GeForce RTX 4070",12UL<<30)!;
        var settings=JsonSerializer.Deserialize(JsonSerializer.Serialize(new{GameFolder=lab.FullName,SeriesX=x,Native1080p=true,
            MaxGraphics=mode==1,MaximumQuality=mode==2,XeFg=fg!=0,NvidiaXeFg=fg!=0,FramePlus=fg==3,CarLogosEnabled=x}),T("Preferences"))!;
        var p=(ProcessStartInfo)Call("LauncherFiles","GameStart",lab.FullName,gpu,display,size,settings);
        var e=p.Environment;
        Require(vendor==0x1002 ? e["LARP_SHARPENING"]=="0" : !e.ContainsKey("LARP_SHARPENING"),"sharpening");
        Require(!new[]{"LARP_PC_RENDER_TIMES","LARP_PC_RENDER_SPANS","LARP_HOLD_TRACE"}.Any(e.ContainsKey),"diagnostic flags");
        Require(e["LARP_RENDER_1080P"]=="1" && e["LARP_FRAME_GENERATION"]==(fg==0?"off":fg+"x"),"1080p / FG");
        Require(e.ContainsKey("LARP_NO_MODS")!=x && e.ContainsKey("LARP_SERIES_MAXIMUM")==(mode==2),"mods / maximum");
        if(vendor==0x1002)
        {
            Require(p.ArgumentList.Count==0 && p.WorkingDirectory==Path.Combine(lab.FullName,"data") && p.FileName.EndsWith("hustler.exe"),"Hustler");
            Require(e["LARP_CONSOLE"]==(x?"series-x":"series-s") && e["HUSTLER_STARTS_AGAIN"]=="1","console");
            Require(e["LARP_XINPUT_RUMBLE_PERCENT"]=="45" && e["LARP_DS_TRIGGERS"]=="1","Xbox vibration / adaptive triggers");
            Require(!e.Keys.Any(k=>k.StartsWith("LARP_ALIAS_") || (k.StartsWith("LARP_SERIES_") && k!="LARP_SERIES_MAXIMUM") || k.Contains("LARGE_PAGES") || k=="LARP_HEAT_HAZE"),"obsolete flags");
            Require(e["LARP_CACHE_DIR"]!.EndsWith("amd-hustler-1.1") &&
                e["LARP_PC_RENDER_PACK"]!.EndsWith("render-hustler11-1.pack"),"dedicated cache and pack");
        }
        else
        {
            Require(p.ArgumentList.Contains("run") && p.ArgumentList.Contains(x?"series-x":"series-s"),"NVIDIA");
            if(fg==3) Require(e["LARP_HEAT_HAZE"]=="off" && p.FileName.EndsWith("SeriesLauncher.Vodka.exe") && !e.ContainsKey("SERIES_NATIVE_ONLY"),"legacy 3x");
            else Require(p.FileName.EndsWith("tequila.exe") && e["LARP_ENGINE"]=="native" && e["SERIES_NATIVE_ONLY"]=="76" &&
                e["LARP_CVV"]=="1" && e["LARP_XINPUT_RUMBLE_PERCENT"]=="45" && e["LARP_DS_TRIGGERS"]=="1" &&
                e["LARP_DSTORAGE_CACHE_GB"] is "15" or "2" && e["LARP_UPSCALER"]=="dlss" &&
                e["LARP_FRAME_GENERATOR"]==(fg==0?"off":"dlss") && !e.ContainsKey("LARP_ALIAS_TEST"),"native");
        }
    }
    var keys=new HashSet<string>();
    foreach(string family in new[]{"rdna2","rdna3","rdna4","amd"})
    {
        string detected=(string)Call("Hustler","Family"," "+family+"\r");
        var tool=(ProcessStartInfo)Call("Hustler","Make",lab.FullName,detected,"game dir","new.pack");
        Require(tool.ArgumentList.SequenceEqual(new[]{"--card",family,"--choice",Path.Combine(lab.FullName,"amd-choice.txt"),
            "--game","game dir","--list",Path.Combine(lab.FullName,"pipelines.bin"),"new.pack"}),"make-pack");
        bool fold=family is "rdna2" or "rdna3";
        string? Value(string k)=>tool.Environment.TryGetValue(k,out var v)?v:null;
        Require(Value("LARP_AMD_FAST_FP")=="1" && Value("LARP_LOOP_FOLD")== (fold?"all":null) &&
            Value("LARP_JOIN_EDGES")== (fold?"1":null) && Value("LARP_KILLS_GO_ON")== (family=="rdna2"?"all":null),"options");
        Require(keys.Add((string)Call("Hustler","Options",tool)),"card key");
        tool.Environment["LARP_AMD_FAST_FP"]="0";
        Require(!keys.Contains((string)Call("Hustler","Options",tool)),"options key");
    }
    double? percent=null;
    Action<int,string,double?> progress=(step,text,value)=>percent=value;
    int stage=0;
    foreach(string name in new[]{"the game's shaders","programs","pairs","pipelines"})
        Require((bool)Call("Hustler","Progress",name+": 500 of 1000",progress) && percent==12.5+25*stage++,"stage "+name);
    Require(!(bool)Call("Hustler","Progress","programs: 1 of 999",progress),"small batches");
    foreach(string path in args.Skip(1))
    foreach(string location in new[]{"","native"})
    {
        string previous=lab.CreateSubdirectory(Guid.NewGuid().ToString("N")).FullName;
        string plugins=Directory.CreateDirectory(Path.Combine(previous,location,"plugins")).FullName;
        File.Copy(path,Path.Combine(plugins,"spotify_radio.asi"));
        File.WriteAllText(Path.Combine(plugins,"spotify_radio.ini"),"test=123");
        var services=new[]{"spotify","apple-music","deezer"};
        foreach(string service in services)
        {
            string account=Directory.CreateDirectory(Path.Combine(plugins,"spotify_radio",service)).FullName;
            File.WriteAllText(Path.Combine(account,"session.test"),"mock-"+service);
        }
        string staged=previous+"-new";
        Call("MusicRadio","CopySettings",previous,staged);
        Require(File.ReadAllText(Path.Combine(staged,"plugins","spotify_radio.ini"))=="test=123","migration");
        foreach(string service in services)
        foreach(string folder in new[]{plugins,Path.Combine(staged,"plugins")})
            Require(File.ReadAllText(Path.Combine(folder,"spotify_radio",service,"session.test"))=="mock-"+service,service);
    }
    foreach(var (vendor,oldProfile,location) in new[]{
        ("amd","amd-hustler-1.1-r1",""),
        ("nvidia","nvidia-tequila-v3","native")})
    {
        string previous=lab.CreateSubdirectory("engines-v1/series-202/"+oldProfile+"-radio-vise-0.9.5-602").FullName;
        string plugins=Directory.CreateDirectory(Path.Combine(previous,location,"plugins")).FullName;
        using(var plugin=assembly.GetManifestResourceStream("spotify_radio.asi")!)
        using(var target=File.Create(Path.Combine(plugins,"spotify_radio.asi"))) plugin.CopyTo(target);
        File.WriteAllText(Path.Combine(plugins,"spotify_radio.ini"),"spotify_gain=-3");
        string[] services={"spotify","apple-music","deezer"};
        foreach(string service in services)
        {
            string data=Directory.CreateDirectory(Path.Combine(plugins,"spotify_radio",service)).FullName;
            File.WriteAllText(Path.Combine(data,"session.test"),vendor+service);
        }
        string installed=(string)Call("LauncherFiles","EnginePath",vendor,false,false,false,false,"spotify",false);
        Require(Path.GetFileName(installed).StartsWith(vendor=="amd"?"amd-hustler-1.1-r1-radio-vise-1.2.2-":"nvidia-tequila-v4-radio-vise-1.2.2-"),"engine profile");
        foreach(string path in new[]{plugins,Path.Combine(installed,location,"plugins")})
        {
            Require(File.ReadAllText(Path.Combine(path,"spotify_radio.ini"))=="spotify_gain=-3","radio settings");
            foreach(string service in services)
                Require(File.ReadAllText(Path.Combine(path,"spotify_radio",service,"session.test"))==vendor+service,"radio "+service);
        }
    }
    string[] slots={"saves","saves-slot2"};
    foreach(string slot in slots)
    {
        string folder=lab.CreateSubdirectory(Path.Combine("data","7952987A",slot)).FullName;
        File.WriteAllText(Path.Combine(folder,"slot.test"),"602-"+slot);
    }
    foreach(string backup in new[]{"avant-hustler11","avant-tequila"})
    {
        Call("Hustler","Backup",CancellationToken.None,backup);
        Call("Hustler","Backup",CancellationToken.None,backup);
        foreach(string slot in slots)
        foreach(string folder in new[]{"data",Path.Combine("auto-backups",backup)})
            Require(File.ReadAllText(Path.Combine(lab.FullName,folder,"7952987A",slot,"slot.test"))=="602-"+slot,slot);
    }
    var bin=lab.CreateSubdirectory("engines-v1/series-202/mock");
    string exe=Path.Combine(bin.FullName,"hustler.exe");
    foreach(var file in Directory.GetFiles(AppContext.BaseDirectory,"Smoke.*"))
        File.Copy(file,Path.GetExtension(file)==".exe"?exe:Path.Combine(bin.FullName,Path.GetFileName(file)));
    File.Copy(exe,Path.Combine(lab.FullName,"game_scarlett_master.exe"));
    var card=Activator.CreateInstance(T("GraphicsCard"),0u,0x1002u,0x73dfu,0u,"AMD Radeon RX 6700 XT",12UL<<30)!;
    var config=JsonSerializer.Deserialize(JsonSerializer.Serialize(new{GameFolder=lab.FullName}),T("Preferences"))!;
    object Gpu(string name,int gb)=>Activator.CreateInstance(T("GraphicsCard"),0u,0x10deu,1u,0u,"NVIDIA GeForce "+name,(ulong)gb<<30)!;
    foreach(var model in new[]{"GTX 1660","RTX 2060","RTX 3070","RTX 4060 Ti","RTX 5080"})
    foreach(int gb in new[]{8,12,16})
    foreach(var (ram,mobile) in new[]{(32768UL,false),(16384UL,false),(32768UL,true)})
    {
        var gpu=Gpu(model,gb);
        var pref=Call("Tequila","Defaults",gpu,config,ram,mobile);
        Require(ReferenceEquals(pref,Call("Tequila","Defaults",gpu,pref,8192UL,true)),"one time");
        var cmd=(ProcessStartInfo)Call("LauncherFiles","GameStart",bin.FullName,gpu,display,size,pref);
        var env=cmd.Environment;
        bool low=gb<9 || mobile || ram<=16384;
        Require(env["LARP_UPSCALER_SCALE"]==(low?"0.5":"0.67") && env["LARP_RENDER_1080P"]=="0" &&
            cmd.ArgumentList[4]==(!low && gb>14?"series-x":"series-s") &&
            env["LARP_UPSCALER"]==(model.StartsWith("RTX")?"dlss":"fsr") &&
            env["LARP_FRAME_GENERATION"]==(!low && model is "RTX 4060 Ti" or "RTX 5080"?"2x":"off"),"defaults "+model);
    }
    string nv=Path.Combine(bin.FullName,"tequila.exe");
    foreach(string model in new[]{"GTX 1660","RTX 2060","RTX 3080","RTX 4080","RTX 5090"})
    {
        var pref=JsonSerializer.Deserialize("""{"NvidiaXeFg":true,"DlssTriple":true}""",T("Preferences"))!;
        var start=(ProcessStartInfo)Call("LauncherFiles","GameStart",bin.FullName,Gpu(model,16),display,size,pref);
        Require(start.Environment["LARP_FRAME_GENERATOR"]==(model is "RTX 4080" or "RTX 5090"?"dlss":"xess") &&
            start.Environment["LARP_FRAME_GENERATION"]==(model=="RTX 5090"?"3x":"2x"),model);
    }
    var before=lab.CreateSubdirectory("engines-v1/series-202/nvidia-old/native");
    foreach(string n in new[]{"render.pack","render.pipelines"}) File.WriteAllText(Path.Combine(before.FullName,n),"previous");
    string native=(string)Call("Tequila","PrepareFolder",bin.FullName,false);
    foreach(string n in new[]{"render.pack","render.pipelines"}) Require(!File.Exists(Path.Combine(native,n)),"no old pack");
    File.Copy(exe,nv);
    var nvidia=Gpu("RTX 4060 Ti",12);
    foreach(int exit in new[]{0,76,9})
    {
        var start=(ProcessStartInfo)Call("LauncherFiles","GameStart",bin.FullName,nvidia,display,size,config);
        string dir=Directory.CreateDirectory(start.Environment["TEQUILA_NATIVE_EMBED_DIR"]!).FullName;
        start.Environment["TEST_EXIT"]=exit.ToString();
        File.WriteAllText(Path.Combine(dir,"state.json"),"""{"stepLine":"Step 1 of 2","countLine":"0","doingLine":"Reading what is already made","percent":0,"indeterminate":true,"canPlayNow":false}""");
        Require(!(bool)Call("Tequila","Action",dir,true),"premature play");
        File.WriteAllText(Path.Combine(dir,"state.json"),"""{"stepLine":"Step 1 of 2","countLine":"0","doingLine":"Counting","percent":0,"indeterminate":true,"canPlayNow":true,"playLabel":"Start classic"}""");
        Require(!(bool)Call("Tequila","Action",dir,true) && !File.Exists(Path.Combine(dir,"action.txt")),"classic rejected");
        var task=(Task)Call("CrashMonitor","StartGameAsync",start,nvidia,config);
        await task;
        var result=task.GetType().GetProperty("Result")!.GetValue(task)!;
        using var proc=(Process?)result.GetType().GetProperty("Process")!.GetValue(result);
        if(proc!=null) await proc.WaitForExitAsync();
        Require((proc?.ExitCode??(int)result.GetType().GetProperty("ExitCode")!.GetValue(result)!)==exit,"Tequila exit");
        var state=Call("Tequila","Read",dir);
        Require(state.ToString()!.Contains("Étape 2 sur 2") && (bool)Call("Tequila","Action",dir,exit!=0),"progress");
        Require(File.ReadAllText(Path.Combine(dir,"action.txt"))==(exit==0?"quit":"play"),"action");
        if(exit==76)
        {
            var message=await (Task<string>)Call("Tequila","Fallback",dir,Path.Combine(dir,"fallback.log"));
            Require(message.Contains("Resizable BAR"),"fallback");
            var legacy=JsonSerializer.Deserialize(JsonSerializer.Serialize(new{LegacyNvidia=true,GameFolder=lab.FullName}),T("Preferences"))!;
            var old=(ProcessStartInfo)Call("LauncherFiles","GameStart",bin.FullName,nvidia,display,size,legacy);
            Require(old.FileName.EndsWith("SeriesLauncher.Vodka.exe") && !old.Environment.ContainsKey("LARP_ENGINE"),"legacy");
        }
        Console.WriteLine("Tequila: "+exit);
    }
    foreach(int attempt in new[]{1,0})
    {
        var start=(ProcessStartInfo)Call("LauncherFiles","GameStart",bin.FullName,card,display,size,config);
        start.Environment["HUSTLER_STARTS_AGAIN"]=attempt.ToString();
        var task=(Task)Call("CrashMonitor","StartGameAsync",start,card,config);
        await task;
        var result=task.GetType().GetProperty("Result")!.GetValue(task)!;
        using var process=(Process?)result.GetType().GetProperty("Process")!.GetValue(result);
        if(attempt==0)
        {
            await Task.Delay(1500);
            Require(process is { HasExited:false } && process.MainWindowHandle==IntPtr.Zero && (bool)Call("LauncherFiles","GameRunning"),"headless shutdown guard");
        }
        while(process!=null && !process.HasExited) { process.Refresh(); _=process.MainWindowHandle; await Task.Delay(150); }
        // Windows can still enumerate the terminated mock while its handles close.
        int retries=0;
        while((bool)Call("LauncherFiles","GameRunning") && retries++<20) await Task.Delay(50);
        Require(!(bool)Call("LauncherFiles","GameRunning"),"released on exit: "+string.Join(", ",
            Process.GetProcesses().Select(p=>p.ProcessName).Where(n=>System.Text.RegularExpressions.Regex.IsMatch(n,
                "^(hustler|tequila|vodka|larp|victory|clancy|jaxe|game_scarlett|SeriesLauncher|Grand Theft Auto)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))));
        int code=process?.ExitCode??(int)result.GetType().GetProperty("ExitCode")!.GetValue(result)!;
        Console.WriteLine($"Observer: attempt {attempt}, exit {code}");
        Require(code==attempt*75,"exit code");
    }
    await Task.Delay(1200);
    var files=Directory.GetFiles(Path.Combine(lab.FullName,"crash-reports"));
    Console.WriteLine(string.Join(", ",files.Select(Path.GetFileName)));
    Require(files.Any(f=>f.EndsWith(".exe")) && files.Count(f=>f.EndsWith(".report"))==1,"one real error");
    const string bar="PC renderer: AMD Radeon RX 7900 XT does not have memory the processor writes in place (is Resizable BAR on in the computer's firmware?)";
    Directory.CreateDirectory(Path.Combine(lab.FullName,"logs"));
    foreach(var (reason,expected) in new[]{
        (bar,"Resizable BAR est désactivé sur ce PC. Active-le dans le BIOS (Above 4G Decoding + Re-Size BAR), puis relance."),
        (bar+" Developer Mode","Mets Windows 11 à jour (24H2 ou plus récent), ou active le Mode développeur de Windows, puis relance. Vérifie aussi que Resizable BAR est activé dans le BIOS."),
        ("PC renderer: unsupported driver","PC renderer: unsupported driver")})
    {
        var start=(ProcessStartInfo)Call("LauncherFiles","GameStart",bin.FullName,card,display,size,config);
        Require((string)Call("Hustler","StartFailure","ERROR hustler_pc: the game cannot start: "+reason+"\u001b[0m")==expected,"diagnostic");
        start.Environment["TEST_AMD_LINE"]="the game cannot start: "+reason;
        var task=(Task)Call("CrashMonitor","StartGameAsync",start,card,config);
        await task;
        var result=task.GetType().GetProperty("Result")!.GetValue(task)!;
        using var process=(Process?)result.GetType().GetProperty("Process")!.GetValue(result);
        if(process!=null) await process.WaitForExitAsync();
        Require(await (Task<string?>)Call("Hustler","LaunchFailure",result)==expected,"observer "+reason);
        var direct=Call("CrashMonitor","StartDirect",start);
        using var child=(Process)direct.GetType().GetProperty("Process")!.GetValue(direct)!;
        await child.WaitForExitAsync();
        Require(await (Task<string?>)Call("Hustler","LaunchFailure",direct)==expected,"direct "+reason);
    }
    Console.WriteLine($"OK: 36 configurations, 4 familles, {2*(args.Length-1)} migrations radio, 4 étapes, 3 diagnostics AMD.");
}
finally
{
    // The observer can still be writing a report after the engine exits.
    for(int i=0;;i++)
    {
        try { lab.Delete(true); break; }
        catch(Exception ex) when(i<100 && ex is UnauthorizedAccessException or IOException)
        {
            await Task.Delay(150);
        }
    }
}
