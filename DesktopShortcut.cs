using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace LeonidaLauncher;

internal static class DesktopShortcut
{
    private const string Title = "Raccourci du lanceur";
    private const string LinkName = "Grand Theft Auto VI - Lanceur";
    private const string ProgramName = "Grand Theft Auto VI.exe";
    private static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    private static string ProgramRoot => Path.Combine(LauncherFiles.Root, "program");
    private static string Dismissal => Path.Combine(LauncherFiles.Root, "desktop-shortcut-declined");

    public static async Task<bool> Offer(string executable)
    {
        string desktop = Desktop;
        if (desktop.Length == 0 || File.Exists(Dismissal)) return false;
        try
        {
            if (HasLink(desktop, executable, allowOtherVersions: true) ||
                HasLink(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), executable, allowOtherVersions: true))
                return false;
            bool move = IsDirectChild(executable, desktop);
            string question = move
                ? "Mettre un raccourci sur le Bureau ? Le lanceur sera déplacé dans ton dossier d’applications local, puis rouvert depuis cet emplacement."
                : "Créer un raccourci sur le Bureau pour ouvrir ce lanceur ?";
            if (LauncherDialog.ShowPrompt(question, Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                Directory.CreateDirectory(LauncherFiles.Root);
                File.WriteAllText(Dismissal, "");
                return false;
            }

            if (!move)
            {
                CreateLink(desktop, executable);
                return false;
            }

            var staged = await Task.Run(() => PrepareCopy(executable, ProgramRoot));
            CreateLink(desktop, staged.Path);
            LauncherUpdate.Start(staged.Path, "--finish-desktop-shortcut", executable, staged.Digest,
                Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            return true;
        }
        catch (Exception ex) when (LocalFailure(ex))
        {
            LauncherDialog.ShowPrompt("Le déplacement ou le raccourci n’a pas pu être terminé. L’EXE d’origine a été conservé.", Title);
            return false;
        }
    }

    public static bool IsFinishRequest(string executable, string original, string digest) =>
        digest.Length == 64 && digest.All(Uri.IsHexDigit) &&
        IsDirectChild(original, Desktop) && IsProgramCopy(executable, ProgramRoot);

    public static async Task Finish(string executable, string original, string digest)
    {
        try
        {
            if (!IsFinishRequest(executable, original, digest) || !HasLink(Desktop, executable, allowOtherVersions: false)) return;
            await Task.Run(() => RemoveOriginal(executable, original, digest));
        }
        catch (Exception ex) when (LocalFailure(ex))
        {
            LauncherDialog.ShowPrompt("Le raccourci fonctionne. L’ancien EXE n’a pas pu être retiré du Bureau.", Title);
        }
    }

    public static async Task WaitForParent(int pid)
    {
        try
        {
            using var parent = Process.GetProcessById(pid);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await parent.WaitForExitAsync(timeout.Token);
        }
        catch (ArgumentException) { }
    }

    internal static (string Path, string Digest) PrepareCopy(string source, string root)
    {
        if (!LauncherUpdate.IsLauncher(source)) throw new InvalidOperationException("Ce fichier n’est pas le lanceur.");
        string digest = Hash(source);
        string directory = Path.Combine(root, digest[..16]);
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, ProgramName);
        if (File.Exists(target))
        {
            if (!Hash(target).Equals(digest, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Un fichier différent existe à l’emplacement d’installation.");
            return (target, digest);
        }

        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".part");
        try
        {
            using (var input = File.OpenRead(source))
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
            }
            if (!Hash(temporary).Equals(digest, StringComparison.OrdinalIgnoreCase)) throw new IOException("Copie incomplète.");
            File.Move(temporary, target);
            return (target, digest);
        }
        finally { File.Delete(temporary); }
    }

    internal static void RemoveOriginal(string executable, string original, string digest)
    {
        if (!File.Exists(original) || !LauncherUpdate.IsLauncher(original) ||
            !Hash(executable).Equals(digest, StringComparison.OrdinalIgnoreCase) ||
            !Hash(original).Equals(digest, StringComparison.OrdinalIgnoreCase)) return;

        // Move to a sibling first so a different file cannot be deleted if the source changed while restarting.
        string staged = original + $".{Guid.NewGuid():N}.ancien.exe";
        File.Move(original, staged);
        try
        {
            if (Hash(staged).Equals(digest, StringComparison.OrdinalIgnoreCase)) File.Delete(staged);
        }
        finally
        {
            if (File.Exists(staged) && !File.Exists(original)) File.Move(staged, original);
        }
    }

    internal static void CreateLink(string desktop, string target)
    {
        Directory.CreateDirectory(desktop);
        string temporary = Path.Combine(desktop, "." + Guid.NewGuid().ToString("N") + ".lnk");
        object shell = CreateShell();
        try
        {
            object link = ((dynamic)shell).CreateShortcut(temporary);
            try
            {
                dynamic shortcut = link;
                shortcut.TargetPath = target;
                shortcut.WorkingDirectory = Path.GetDirectoryName(target)!;
                shortcut.IconLocation = target + ",0";
                shortcut.Description = LinkName;
                shortcut.Save();
            }
            finally { Marshal.FinalReleaseComObject(link); }

            for (int i = 1; i <= 100; i++)
            {
                string path = Path.Combine(desktop, i == 1 ? LinkName + ".lnk" : $"{LinkName} ({i}).lnk");
                if (File.Exists(path)) continue;
                try { File.Move(temporary, path); return; }
                catch (IOException) when (File.Exists(path)) { }
            }
            throw new IOException("Aucun nom de raccourci disponible.");
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
            File.Delete(temporary);
        }
    }

    internal static bool HasLink(string desktop, string executable, bool allowOtherVersions)
    {
        if (!Directory.Exists(desktop)) return false;
        object shell = CreateShell();
        try
        {
            foreach (string path in Directory.EnumerateFiles(desktop, "*.lnk"))
            {
                object? link = null;
                try
                {
                    link = ((dynamic)shell).CreateShortcut(path);
                    string? target = ((dynamic)link).TargetPath;
                    if (target is not null && (string.Equals(target, executable, StringComparison.OrdinalIgnoreCase) ||
                        (allowOtherVersions && (LauncherUpdate.IsLauncher(target) || IsEngineLink(target))))) return true;
                }
                catch (Exception ex) when (LocalFailure(ex)) { }
                finally { if (link is not null) Marshal.FinalReleaseComObject(link); }
            }
            return false;
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    internal static bool IsEngineLink(string target) =>
        Path.IsPathFullyQualified(target) && File.Exists(target) &&
        Path.GetFullPath(target).StartsWith(Path.Combine(LauncherFiles.Root,"engines-v1")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) &&
        (Diagnostics.CrashProtocol.IsTequila(target) ||
         Path.GetFileName(target).Equals(LauncherFiles.EngineName("amd"),StringComparison.OrdinalIgnoreCase) ||
         Path.GetFileName(target).Equals(LauncherFiles.EngineName("nvidia"),StringComparison.OrdinalIgnoreCase));

    private static object CreateShell()
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Raccourcis indisponibles.");
        return Activator.CreateInstance(type) ?? throw new InvalidOperationException("Raccourcis indisponibles.");
    }

    private static bool IsProgramCopy(string path, string root) =>
        Path.GetFileName(path).Equals(ProgramName, StringComparison.OrdinalIgnoreCase) &&
        Path.GetDirectoryName(path) is { } folder && IsDirectChild(folder, root);

    private static bool IsDirectChild(string path, string directory) =>
        directory.Length != 0 && Path.IsPathFullyQualified(path) &&
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.TrimEndingDirectorySeparator(directory), StringComparison.OrdinalIgnoreCase);

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static bool LocalFailure(Exception ex) => ex is IOException or UnauthorizedAccessException or COMException or
        InvalidOperationException or Win32Exception or ArgumentException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException;
}
