using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class Menyoo
{
    public const string Version = "4.3.1";
    private const string Bundle = $"Menyoo-DX12-v{Version}-Windows-x64";
    private const string TrainerHash = "60C57A7C3075DF2C975A546E279A7E7F3089B0475B1690529ED62A7E8AF83F4E";
    private static readonly ModArchive Archive = new("Menyoo DX12",
        $"https://github.com/joeplenty/menyoo-dx12/releases/download/v{Version}/{Bundle}.zip",
        92_133_489, "b10c54a61245d25622aab6ddca90e62f3e88004e08f414527b92a77dfb0a797e");

    private static string? SelectFile(string name)
    {
        if (!name.StartsWith(Bundle + "/", StringComparison.Ordinal)) return null;
        string file = name[(Bundle.Length + 1)..];
        // The archive also contains online and combined builds. Only install the trainer.
        return file switch
        {
            "bins/trainer/dxgi.dll" => "dxgi.dll",
            "LICENSE" => "licenses/Menyoo.txt",
            _ when file.StartsWith("menyooStuff/", StringComparison.Ordinal) => file,
            _ => null
        };
    }

    public static async Task PrepareAsync(string bin)
    {
        string dll = Path.Combine(bin, "dxgi.dll");
        string config = Path.Combine(bin, "menyooStuff", "menyooConfig.ini");
        string marker = Path.Combine(bin, ".menyoo-ready");
        bool IsTrainer()
        {
            using var stream = File.OpenRead(dll);
            return Convert.ToHexString(SHA256.HashData(stream)) == TrainerHash;
        }
        if (File.Exists(dll))
        {
            if (!IsTrainer()) throw new IOException("Un autre dxgi.dll est déjà installé dans ce profil.");
            if (File.Exists(marker) && File.Exists(config)) return;
        }
        File.Delete(marker);
        await Archive.InstallAsync(bin, SelectFile);
        if (!IsTrainer()) throw new InvalidDataException("Le module Menyoo DX12 est invalide.");
        // The upstream example uses F7 (118). Keep later user changes.
        if (!File.Exists(config)) File.Copy(Path.ChangeExtension(config, "example.ini"), config);
        File.WriteAllText(marker, Version);
    }
}
