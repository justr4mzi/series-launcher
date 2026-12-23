using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class Menyoo
{
    public const string Version = "3.3.4";
    private const string Bundle = $"Menyoo-DX12-v{Version}-Windows-x64";
    private const string TrainerHash = "389DDB07B1C9CFAD5CF89703CE6B650D0B030F78E5FC4159381F5F22B0FC3CC9";
    private static readonly ModArchive Archive = new("Menyoo DX12",
        $"https://github.com/joeplenty/menyoo-dx12/releases/download/v{Version}/{Bundle}.zip",
        8_746_561, "c84394f38b7ec7e4d5e1700618b7cecb8c2395ec965f81950ac3aa70aa6036a0");

    private static string? SelectFile(string name)
    {
        if (!name.StartsWith(Bundle + "/", StringComparison.Ordinal)) return null;
        string file = name[(Bundle.Length + 1)..];
        // 3.3.4 ships the trainer at the root. Skip the installer and preview.
        return file switch
        {
            "dxgi.dll" => "dxgi.dll",
            "LICENSE" => "licenses/Menyoo.txt",
            _ when file.StartsWith("menyooStuff/", StringComparison.Ordinal) => file,
            _ => null
        };
    }

    public static bool UsesF7(string bin)
    {
        string config = Path.Combine(bin, "menyooStuff", "menyooConfig.ini");
        if (!File.Exists(config)) return true;
        foreach (string line in File.ReadLines(config))
        {
            string[] parts = line.Split('=', 2);
            if (parts.Length != 2 || !parts[0].Trim().Equals("open_key", StringComparison.OrdinalIgnoreCase)) continue;
            string key = parts[1].Split(';', '#')[0].Trim();
            return key == "118" || key.Equals("0x76", StringComparison.OrdinalIgnoreCase);
        }
        return true;
    }

    public static Task PrepareAsync(string bin) => PrepareWithProgress(bin, null);
    public static async Task PrepareWithProgress(string bin, IProgress<string>? progress)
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
        await Archive.InstallAsync(bin, SelectFile, progress);
        if (!IsTrainer()) throw new InvalidDataException("Le module Menyoo DX12 est invalide.");
        // The upstream example uses F7 (118). Keep later user changes.
        if (!File.Exists(config)) throw new InvalidDataException("Configuration Menyoo 3.3.4 absente.");
        File.WriteAllText(marker, Version);
    }
}
