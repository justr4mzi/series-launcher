using System;
using System.IO;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class ViEmotes
{
    public const string Version = "1.1";
    public const string ViseVersion = "0.6.2";
    private const string Bundle = $"VISE-Runner-Bundle-{ViseVersion}-windows-x64";
    private static readonly ModArchive Vise = new("VISE",
        $"https://github.com/letilav0/VISE/releases/download/v{ViseVersion}/{Bundle}.zip",
        6_045_432, "55b56d9967b983a8c5e0f09a433e051b9914887eb33e6e427603b5f421fc5cb2");
    private static readonly ModArchive Emotes = new("VI Emotes",
        $"https://github.com/skicarver522/VI-Emotes/releases/download/v{Version}/VI-Emotes-v{Version}.zip",
        500_746_862, "1aeb3dfdce356a8cc108028ee96cc2d1e1f8b7a4cb4a4d5d15dae911e80430d9");

    // Keep Series' own keyboard/mouse handling. Do not install sample scripts or the VISE input plugin.
    private static string? SelectVise(string name)
    {
        if (!name.StartsWith(Bundle + "/", StringComparison.Ordinal)) return null;
        string file = name[(Bundle.Length + 1)..];
        return file is "xinput1_4.dll" or "vise_core.dll" or "vise.ini" or "ViceHook.dll"
            or "plugins/vise-luau.asi" or "plugins/vise-menu.asi" or "profiles/1.0.2.1.json"
            or "profiles/natives.1.0.2.1.json" || file.StartsWith("licenses/", StringComparison.Ordinal) ? file : null;
    }

    private static string? SelectEmotes(string file) => file switch
    {
        "LICENSE" => "licenses/VI-Emotes.txt",
        "plugins/vi-emotes-pose.asi" or "scripts/vi_emotes.luau" or "scripts/lib/vi_emotes_rdr.luau"
            or "scripts/lib/vi_emotes_list.luau" => file,
        _ when file.StartsWith("scripts/vi_emotes/", StringComparison.Ordinal) => file,
        _ => null
    };

    public static async Task PrepareAsync(string bin, IProgress<string>? progress)
    {
        string marker = Path.Combine(bin, ".vi-emotes-ready");
        bool Ready() => File.Exists(Path.Combine(bin, "xinput1_4.dll")) &&
            File.Exists(Path.Combine(bin, "vise_core.dll")) && File.Exists(Path.Combine(bin, "plugins/vise-luau.asi")) &&
            File.Exists(Path.Combine(bin, "plugins/vi-emotes-pose.asi")) && File.Exists(Path.Combine(bin, "scripts/vi_emotes.luau")) &&
            File.Exists(Path.Combine(bin, "scripts/lib/vi_emotes_list.luau")) && File.Exists(Path.Combine(bin, "scripts/lib/vi_emotes_rdr.luau")) &&
            File.Exists(Path.Combine(bin, "scripts/vi_emotes/poses/pekorap_move.vian"));
        if (File.Exists(marker) && File.ReadAllText(marker) == Version && Ready()) return;
        File.Delete(marker);
        await Vise.InstallAsync(bin, SelectVise, progress);
        await Emotes.InstallAsync(bin, SelectEmotes, progress);
        if (!Ready()) throw new InvalidDataException("Installation de VI Emotes incomplète.");
        File.WriteAllText(marker, Version);
    }
}
