using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.HgEngine
{
    /// <summary>Bug Contest encounters a checkout builds from C into mushi_encount.bin.</summary>
    public static class HgEngineBugContestEncounters
    {
        private const string Target = "$(FILESYS)/data/mushi/mushi_encount.bin";
        private const string HeaderRelPath = "include/bug_contest.h";
        private const string SpeciesH = "include/constants/species.h";
        private const string MakefileRelPath = "Makefile";
        private const int Sets = BugContestEncounterFile.SetCount, PerSet = BugContestEncounterFile.EncountersPerSet;

        // Struct order, also the order when fields have no names.
        private static readonly string[] Fields = { "species", "lvlmin", "lvlmax", "rate", "score", "padding" };
        private const int Padding = 5;

        private sealed class Parsed
        {
            public string Text;
            public BugContestEncounterFile File;
            public CInitItem[,,] Items = new CInitItem[Sets, PerSet, Fields.Length];
        }

        private static string FullPath(string relPath) =>
            Path.Combine(HgEngineProject.RepoPathUnc, relPath.Replace('/', Path.DirectorySeparatorChar));

        public static string SourceRelPath()
        {
            if (!HgEngineProject.IsActive) return null;
            string tables = FullPath(HgEngineSyntheticOverlay.CodeTablesRelPath);
            string makefile = FullPath(MakefileRelPath);
            if (!File.Exists(tables) || !File.Exists(makefile)) return null;
            string tablesText = HgEngineFileCache.GetText(tables);
            HgEngineMakeFile make = HgEngineMakeFile.For(tablesText);
            string[] words = HgEngineMakeFile.Words(tablesText + "\n" + HgEngineFileCache.GetText(makefile));
            foreach ((string stem, string target) in make.Suffixed("_TARGET"))
            {
                if (target != Target) continue;
                string source = make.Value(stem + "_DEPENDENCIES");
                if (source == null || !source.EndsWith(".c", StringComparison.Ordinal) || !File.Exists(FullPath(source))) continue;
                if (HgEngineMakeFile.HasRun(words, "cp", $"$({stem}_BIN)", $"$({stem}_TARGET)")) return source;
            }
            return null;
        }

        public static string WhyNot()
        {
            if (!HgEngineProject.IsActive) return "No hg-engine checkout is linked.";
            return SourceRelPath() == null ? "Update hg-engine to edit the Bug Contest encounters." : null;
        }

        public static string SourcePath() => SourceRelPath() is string rel ? FullPath(rel) : null;

        private static int Get(BugContestEncounter e, int field) => field switch
        {
            0 => e.Species, 1 => e.MinLevel, 2 => e.MaxLevel, 3 => e.Rate, 4 => e.Score, _ => e.Dummy,
        };

        private static void Put(BugContestEncounter e, int field, int value)
        {
            switch (field)
            {
                case 0: e.Species = (ushort)value; break;
                case 1: e.MinLevel = (byte)value; break;
                case 2: e.MaxLevel = (byte)value; break;
                case 3: e.Rate = (byte)value; break;
                case 4: e.Score = (byte)value; break;
                default: e.Dummy = (ushort)value; break;
            }
        }

        public static int[,,] Snapshot(BugContestEncounterFile file)
        {
            int[,,] values = new int[Sets, PerSet, Fields.Length];
            for (int s = 0; s < Sets; s++)
                for (int i = 0; i < PerSet; i++)
                    for (int f = 0; f < Fields.Length; f++)
                        values[s, i, f] = Get(file.Sets[s].Encounters[i], f);
            return values;
        }

        private static string Parse(string text, string relPath, out Parsed p)
        {
            p = new Parsed { Text = text, File = new BugContestEncounterFile() };
            foreach (BugContestEncounterSet set in p.File.Sets)
                for (int i = 0; i < PerSet; i++) set.Encounters.Add(new BugContestEncounter());

            HgEngineSymbolTable header = HgEngineSymbolTable.Load(HeaderRelPath);
            HgEngineSymbolTable species = HgEngineSymbolTable.Load(SpeciesH);
            if (species == null) return $"{SpeciesH} couldn't be read.";
            int? Eval(string expr, HgEngineSymbolTable table) =>
                HgEngineSourceExpression.TryEvaluate(expr, n => table != null && table.TryGetValue(n, out int v) ? v : null, out int r) ? r : null;

            CDeclaration data = CSourceFile.For(text).Find("__data");
            if (data?.Init == null) return $"{relPath} has no encounter table.";
            bool[] seen = new bool[Sets];
            int next = 0;
            foreach (CInitItem set in data.Init.Items)
            {
                string name = set.IndexText ?? (next + 1).ToString();
                // As in C, a set without an index follows the one before it, named or not.
                int index = set.IndexText == null ? next : set.Position >= 0 ? set.Position : Eval(set.IndexText, header) ?? -1;
                next = index + 1;
                if (set.IsConditional) return $"{relPath}: set {name} is under an #if.";
                if (index < 0 || index >= Sets) return $"{relPath}: set {name} isn't one of the game's {Sets} sets.";
                if (seen[index]) return $"{relPath}: set {name} is written twice.";
                seen[index] = true;
                if (set.List == null || set.List.Items.Count != PerSet)
                    return $"{relPath}: set {name} needs its {PerSet} entries written out.";

                for (int slot = 0; slot < PerSet; slot++)
                {
                    CInitItem entry = set.List.Items[slot];
                    string where = $"{relPath}: set {name}, entry {slot + 1}";
                    if (entry.List == null || entry.IsConditional || entry.Designators.Count > 0) return $"{where} isn't a plain {{ ... }} entry.";
                    List<CInitItem> parts = entry.List.Items;
                    bool named = parts.Any(i => i.FieldName != null);
                    if (named && parts.Any(i => i.FieldName == null)) return $"{where} mixes named and unnamed fields.";
                    for (int f = 0; f < Fields.Length; f++)
                    {
                        CInitItem item = named ? entry.List.Field(Fields[f]) : f < parts.Count ? parts[f] : null;
                        if (item == null && f == Padding) continue;
                        if (item == null || item.IsConditional) return $"{where} has no plain .{Fields[f]}.";
                        string written = item.ValueText(text);
                        if (Eval(written, f == 0 ? species : null) is not int value) return $"{where}: .{Fields[f]} {written} can't be read.";
                        int max = f == 0 || f == Padding ? ushort.MaxValue : byte.MaxValue;
                        if (value < 0 || value > max) return $"{where}: .{Fields[f]} {written} is out of range.";
                        Put(p.File.Sets[index].Encounters[slot], f, value);
                        p.Items[index, slot, f] = item;
                    }
                }
            }
            int missing = Array.IndexOf(seen, false);
            return missing < 0 ? null : $"{relPath} has no set {missing}.";
        }

        private static bool TryParse(out Parsed p, out string relPath, out string error)
        {
            p = null;
            relPath = SourceRelPath();
            if (relPath == null) { error = WhyNot(); return false; }
            error = Parse(HgEngineFileCache.GetText(FullPath(relPath)).Replace("\r\n", "\n"), relPath, out p);
            return error == null;
        }

        public static bool TryLoad(out BugContestEncounterFile file, out string error)
        {
            file = TryParse(out Parsed p, out _, out error) ? p.File : null;
            return file != null;
        }

        // Writes values changed since loaded; a value also changed in the file stops the save.
        public static bool TrySave(int[,,] loaded, BugContestEncounterFile edited, out string error)
        {
            if (!TryParse(out Parsed p, out string relPath, out error)) return false;
            error = edited.Problem();
            if (error != null) return false;
            HgEngineSymbolTable species = HgEngineSymbolTable.Load(SpeciesH);
            int[,,] want = Snapshot(edited), onDisk = Snapshot(p.File);
            string text = p.Text;

            List<(int Start, int End, string Text)> edits = new List<(int Start, int End, string Text)>();
            for (int s = 0; s < Sets; s++)
                for (int i = 0; i < PerSet; i++)
                    for (int f = 0; f < Fields.Length; f++)
                    {
                        int value = want[s, i, f];
                        if (value == loaded[s, i, f] || value == onDisk[s, i, f]) continue;
                        string where = $"{p.File.Sets[s].Name}, entry {i + 1}";
                        if (onDisk[s, i, f] != loaded[s, i, f])
                        { error = $"{where}: .{Fields[f]} was also changed in {relPath} since it was opened. Reopen the tab to see that change."; return false; }
                        CInitItem item = p.Items[s, i, f];
                        if (item == null) { error = $"{where} has no .{Fields[f]} in {relPath} to write {value} into."; return false; }
                        string literal = f == 0 && species != null && species.TryGetNameWithPrefix(value, "SPECIES_", out string n) ? n : value.ToString();
                        edits.Add((item.ValueStart, item.ValueEnd, literal));
                    }
            if (edits.Count == 0) return true;
            foreach ((int Start, int End, string Text) e in edits.OrderByDescending(e => e.Start))
                text = text.Substring(0, e.Start) + e.Text + text.Substring(e.End);

            return HgEngineVerifiedWrite.TryWrite(FullPath(relPath), relPath, text, written =>
            {
                string problem = Parse(written, relPath, out Parsed back);
                if (problem != null) return problem;
                int[,,] now = Snapshot(back.File);
                for (int s = 0; s < Sets; s++)
                    for (int i = 0; i < PerSet; i++)
                        for (int f = 0; f < Fields.Length; f++)
                        {
                            int expected = want[s, i, f] != loaded[s, i, f] ? want[s, i, f] : onDisk[s, i, f];
                            if (now[s, i, f] != expected) return $"set {s}, entry {i + 1} reads back differently";
                        }
                return null;
            }, out error);
        }
    }
}
