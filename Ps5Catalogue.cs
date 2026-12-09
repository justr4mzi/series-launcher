using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace LeonidaLauncher;

// The PS5's transfer catalogue (metadata.db): which GTA VI save folder belongs to the paired PSN account.
internal static class Ps5Catalogue
{
    private static readonly Regex SavePath = new(@"^/user/home/([0-9a-fA-F]{8})/savedata_prospero/(PPSA[0-9]{5})/?$");

    internal sealed record Entry(long Id, string Owner, string Title, long Size);

    public static Entry ChooseSave(string metadataFile, byte[] prefix)
    {
        var owners = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var saves = new List<Entry>();
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = metadataFile, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using (var users = db.CreateCommand())
            {
                users.CommandText = "SELECT user_id, account_id FROM user_info_tbl";
                using var r = users.ExecuteReader();
                while (r.Read())
                {
                    if (r.IsDBNull(0) || r.IsDBNull(1)) continue;
                    var account = new byte[8];
                    BinaryPrimitives.WriteInt64BigEndian(account, r.GetInt64(1));
                    owners[$"{(uint)r.GetInt64(0):x8}"] = SHA256.HashData(account);
                }
            }
            using var entries = db.CreateCommand();
            entries.CommandText = "SELECT id, path, actual_size FROM dir_entry_info_tbl WHERE target_type = 3 ORDER BY id";
            using var e = entries.ExecuteReader();
            while (e.Read())
            {
                if (e.IsDBNull(1)) continue;
                var m = SavePath.Match(e.GetString(1));
                if (m.Success && Ps5Transfer.GtaTitles.Contains(m.Groups[2].Value))
                    saves.Add(new Entry(e.GetInt64(0), m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value, e.IsDBNull(2) ? 0 : e.GetInt64(2)));
            }
        }
        catch (SqliteException) { throw new InvalidDataException("La liste des sauvegardes envoyée par la PS5 est illisible."); }
        finally { SqliteConnection.ClearAllPools(); }

        var mine = saves.Where(s => owners.TryGetValue(s.Owner, out var hash) && hash.AsSpan().SequenceEqual(prefix)).ToList();
        if (mine.Count == 0)
            throw new InvalidDataException(saves.Count == 0
                ? "Aucune sauvegarde GTA VI n’a été trouvée sur la PS5."
                : "Aucune sauvegarde GTA VI n’a été trouvée pour le compte PSN associé. Refais l’association avec le bon compte.");
        // An account that owns GTA VI from two store regions has two save folders: the larger one is taken.
        return mine.OrderByDescending(s => s.Size).First();
    }
}
