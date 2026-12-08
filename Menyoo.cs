using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace LeonidaLauncher;

internal static class Menyoo
{
    public const string Version = "3.3.4";
    private const string AssetUrl = "https://github.com/joeplenty/menyoo-dx12/releases/download/v3.3.4/Menyoo-DX12-v3.3.4-Windows-x64.zip";
    private const long AssetSize = 8_746_561;
    private const string AssetSha256 = "C84394F38B7EC7E4D5E1700618B7CECB8C2395EC965F81950AC3AA70AA6036A0";
    private const string MenyooDllSha256 = "389DDB07B1C9CFAD5CF89703CE6B650D0B030F78E5FC4159381F5F22B0FC3CC9";
    private const string DllName = "dxgi.dll";
    private const string ChainName = "dxgi_chain.dll";
    private static readonly HttpClient Client = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static async Task PrepareAsync(string engineFolder)
    {
        string archive = Path.Combine(LauncherFiles.Root, "updates", "menyoo-dx12-v3.3.4.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
        if (!IsValidArchive(archive))
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            using var response = await Client.GetAsync(AssetUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token))
            await using (var output = new FileStream(archive, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
                await input.CopyToAsync(output, timeout.Token);
            if (!IsValidArchive(archive))
            {
                TryDelete(archive);
                throw new InvalidDataException("L’archive Menyoo téléchargée est invalide.");
            }
        }

        string stage = Path.Combine(LauncherFiles.Root, "updates", $"menyoo-{Guid.NewGuid():N}");
        try
        {
            ExtractMod(archive, stage);
            InstallFiles(stage, engineFolder);
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }

    private static void ExtractMod(string archive, string stage)
    {
        Directory.CreateDirectory(stage);
        using var zip = ZipFile.OpenRead(archive);
        ZipArchiveEntry? dll = null;
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith("/dxgi.dll", StringComparison.OrdinalIgnoreCase))
            {
                dll = entry;
                continue;
            }
            int marker = name.IndexOf("/menyooStuff/", StringComparison.OrdinalIgnoreCase);
            if (marker < 0 || string.IsNullOrEmpty(Path.GetFileName(name))) continue;
            string relative = name[(marker + 1)..];
            string target = SafePath(stage, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
        }
        if (dll is null) throw new InvalidDataException("L’archive Menyoo ne contient pas dxgi.dll.");
        dll.ExtractToFile(Path.Combine(stage, DllName), true);
    }

    private static void InstallFiles(string stage, string engineFolder)
    {
        string sourceDll = Path.Combine(stage, DllName);
        string targetDll = Path.Combine(engineFolder, DllName);
        Directory.CreateDirectory(engineFolder);
        if (File.Exists(targetDll) && !IsMenyooDll(targetDll))
        {
            string chain = Path.Combine(engineFolder, ChainName);
            if (!File.Exists(chain)) File.Move(targetDll, chain);
            else if (!FilesEqual(targetDll, chain))
                throw new IOException("Un autre dxgi.dll est déjà installé dans le moteur.");
        }
        File.Copy(sourceDll, targetDll, true);
        string sourceData = Path.Combine(stage, "menyooStuff");
        if (Directory.Exists(sourceData)) CopyDirectory(sourceData, Path.Combine(engineFolder, "menyooStuff"));
        SetF7(Path.Combine(engineFolder, "menyooStuff", "menyooConfig.ini"));
    }

    private static void SetF7(string config)
    {
        if (!File.Exists(config)) return;
        string[] lines = File.ReadAllLines(config);
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].TrimStart().StartsWith("open_key", StringComparison.OrdinalIgnoreCase)) lines[i] = "open_key = 118";
        File.WriteAllLines(config, lines);
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        foreach (string directory in Directory.GetDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }

    private static string SafePath(string root, string relative)
    {
        string full = Path.GetFullPath(Path.Combine(root, relative));
        string prefix = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("L’archive Menyoo contient un chemin invalide.");
        return full;
    }

    private static bool IsValidArchive(string path)
    {
        try
        {
            return new FileInfo(path).Length == AssetSize &&
                   Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).Equals(AssetSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool IsMenyooDll(string path)
    {
        try { return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).Equals(MenyooDllSha256, StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool FilesEqual(string first, string second)
    {
        try
        {
            FileInfo left = new(first);
            FileInfo right = new(second);
            return left.Length == right.Length &&
                   Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(first))) ==
                   Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(second)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

}
