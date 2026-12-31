using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// ExtendedShops keeps the look a character wears ("worn") and the one another outfit took the place of ("before").
/// When it takes a favourite or a reload for a change of clothes, "worn" is left with a piece or two of the same look,
/// and the rest is not put on again. Then the look in "before" is the one to wear.
internal static class KeptOutfit
{
    static readonly Regex Line=new(@"\A(worn|before) ([0-9A-F]{8}) ([0-9A-F]{8})\s*\z",RegexOptions.CultureInvariant);

    /// The characters whose look was put back. Only while no game runs: the mod writes the file itself.
    internal static IReadOnlyList<string> Repair(string file)
    {
        if(!File.Exists(file)) return Array.Empty<string>();
        var lines=File.ReadAllLines(file).ToList();
        var fixedOnes=new List<string>();
        foreach(string who in lines.Select(l=>Line.Match(l)).Where(m=>m.Success).Select(m=>m.Groups[2].Value).Distinct().ToArray())
        {
            string[] Of(string kind)=>lines.Select(l=>Line.Match(l)).Where(m=>m.Success && m.Groups[1].Value==kind && m.Groups[2].Value==who)
                .Select(m=>m.Groups[3].Value).Distinct().ToArray();
            string[] worn=Of("worn"),before=Of("before");
            // Any piece of another look: the player changed clothes. Two pieces less at least: one alone may have been taken off.
            if(worn.Length==0 || before.Length<worn.Length+2 || worn.Except(before).Any()) continue;
            int at=lines.FindIndex(l=>l.StartsWith("worn "+who+" ",StringComparison.Ordinal));
            lines.InsertRange(at,before.Select(p=>$"worn {who} {p}"));
            int skip=at+before.Length;
            lines=lines.Where((l,i)=>i>=at && i<skip || !(l.StartsWith("worn "+who+" ",StringComparison.Ordinal) || l.StartsWith("before "+who+" ",StringComparison.Ordinal))).ToList();
            fixedOnes.Add(who);
        }
        if(fixedOnes.Count==0) return fixedOnes;
        File.Copy(file,Path.ChangeExtension(file,".avant-reparation.txt"),true);
        string tmp=file+".tmp";
        File.WriteAllText(tmp,string.Join("\n",lines)+"\n",new UTF8Encoding(false));
        File.Move(tmp,file,true);
        return fixedOnes;
    }
}
