using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LeonidaLauncher;

internal sealed record SaveSlots(string FirstName = "Sauvegarde 1", string? SecondName = null, bool UseSecond = false)
{
    private static readonly string FilePath = Path.Combine(LauncherFiles.Root, "save-slots.json");
    public static readonly string SecondPath = Path.Combine(LauncherFiles.TitleData, "saves-slot2");
    [JsonIgnore]
    public string ActiveName => UseSecond ? SecondName! : FirstName;
    [JsonIgnore]
    public string ActivePath => UseSecond ? SecondPath : LauncherFiles.Saves;

    public static SaveSlots Load()
    {
        try
        {
            var slots = JsonSerializer.Deserialize<SaveSlots>(File.ReadAllText(FilePath));
            if (slots is null || string.IsNullOrWhiteSpace(slots.FirstName) ||
                (slots.SecondName is null ? slots.UseSecond : string.IsNullOrWhiteSpace(slots.SecondName)))
                throw new JsonException();
            return slots;
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        catch (JsonException ex) { throw new IOException("Impossible de lire la sélection de sauvegarde.", ex); }
    }

    public SaveSlots WithNames(string first, string? second)
    {
        first = first.Trim();
        second = second?.Trim();
        if (first.Length == 0 || second is { Length: 0 })
            throw new InvalidOperationException("Donne un nom à chaque sauvegarde.");
        if (string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choisis un nom différent pour chaque sauvegarde.");
        return this with { FirstName = first, SecondName = second };
    }

    public void Save()
    {
        Directory.CreateDirectory(LauncherFiles.Root);
        string staged = FilePath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(staged, JsonSerializer.Serialize(this));
            File.Move(staged, FilePath, overwrite: true);
        }
        finally { File.Delete(staged); }
    }
}
