using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.HgEngine
{
    /// <summary>Bug Contest prizes in hg-engine's hooked copy of BugContest_Judge.</summary>
    public static class HgEngineBugContestPrizes
    {
        public const string Function = "BugContest_Judge";
        private const int JudgeOverlay = 24;
        private const string ItemH = "include/constants/item.h";
        private const string Prize = "prize";

        private sealed class Span { public int Start, End; }

        private sealed class Parsed
        {
            public string RelPath;
            public string Text;
            // BugContestPrizes.Values order, then the count the second group subtracts.
            public Span[] Spans = new Span[8];
            public int[] Values = new int[8];
        }

        private sealed class Body
        {
            public string Text;
            public List<CToken> T;
            public bool Is(int i, string s) => i >= 0 && i < T.Count && T[i].Is(Text, s);
            public Span Between(int from, int to) => from < to ? new Span { Start = T[from].Start, End = T[to - 1].End } : null;
            public int Next(int from, string s) { for (int i = from; i < T.Count; i++) if (Is(i, s)) return i; return T.Count; }

            public int? Eval(Span s, HgEngineSymbolTable table) =>
                s != null && HgEngineSourceExpression.TryEvaluate(Text.Substring(s.Start, s.End - s.Start),
                    n => table != null && table.TryGetValue(n, out int v) ? v : null, out int r) ? r : null;

            public List<(int From, int To)> PrizeValues(int from, int to)
            {
                List<(int From, int To)> found = new List<(int From, int To)>();
                for (int i = from; i + 1 < to; i++)
                    if (T[i].Kind == CTokenKind.Identifier && Is(i, Prize) && Is(i + 1, "=")) found.Add((i + 2, Next(i + 2, ";")));
                return found;
            }
        }

        private static string FullPath(string relPath) =>
            Path.Combine(HgEngineProject.RepoPathUnc, relPath.Replace('/', Path.DirectorySeparatorChar));

        private static bool Hooked() =>
            HgEngineHookList.ReadAll().Where(l => l.Kind == HgEngineHookKind.Hook)
                .Any(l => l.Entries.Any(e => e.Parsed && e.Symbol == Function && e.OverlayNumber == JudgeOverlay));

        // bug_contest.c first, as hg-engine names it, then any other C file under src.
        private static string FindSource()
        {
            string src = FullPath("src");
            if (!Directory.Exists(src)) return null;
            IEnumerable<string> files = Directory.EnumerateFiles(src, "bug_contest.c", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(src, "*.c", SearchOption.AllDirectories));
            foreach (string path in files)
            {
                string text = HgEngineFileCache.GetText(path);
                if (text.Contains(Function, StringComparison.Ordinal) && CSourceFile.For(text).FunctionBody(Function) != null)
                    return Path.GetRelativePath(HgEngineProject.RepoPathUnc, path).Replace('\\', '/');
            }
            return null;
        }

        private static List<(int Label, int From, int To)> Labels(Body b)
        {
            List<(int Label, int From, int To)> labels = new List<(int Label, int From, int To)>();
            int open = b.Next(b.Next(0, "switch"), "{");
            for (int i = open + 1, depth = 0; i < b.T.Count; i++)
            {
                if (b.Is(i, "{")) depth++;
                if (b.Is(i, "}") && depth-- == 0) break;
                if (depth != 0 || !b.Is(i, "case") && !b.Is(i, "default")) continue;
                int colon = b.Next(i, ":");
                int label = b.Is(i, "default") ? -1 : b.Eval(b.Between(i + 1, colon), null) ?? -2;
                if (labels.Count > 0) labels[^1] = (labels[^1].Label, labels[^1].From, i);
                labels.Add((label, colon + 1, b.T.Count));
            }
            return labels;
        }

        // Expects a random roll, 0 before the National Dex, then two groups counting up from an item.
        private static string ParseFirstPlace(Body b, (int Label, int From, int To) first, Parsed p)
        {
            string rand = null;
            bool zeroed = false;
            for (int i = first.From; i + 2 < first.To; i++)
            {
                if (b.T[i].Kind != CTokenKind.Identifier || !b.Is(i + 1, "=")) continue;
                int end = b.Next(i + 2, ";");
                int mod = b.Next(i + 2, "%");
                if (mod < end && rand == null) { rand = b.T[i].Text(b.Text); p.Spans[0] = b.Between(mod + 1, end); }
                else if (rand != null && b.Is(i, rand) && end == i + 3 && b.Is(i + 2, "0")) zeroed = true;
            }
            if (rand == null || !zeroed) return "first place doesn't roll a random prize";
            int test = b.Next(first.From, "if");
            while (test < first.To && !(b.Is(test + 1, "(") && b.Is(test + 2, rand) && b.Is(test + 3, "<"))) test = b.Next(test + 1, "if");
            if (test >= first.To) return "first place doesn't check the roll against the first group";
            p.Spans[1] = b.Between(test + 4, b.Next(test + 4, ")"));
            List<(int From, int To)> groups = b.PrizeValues(first.From, first.To);
            if (groups.Count != 2) return "first place doesn't set two prizes";
            int plus = b.Next(groups[0].From, "+");
            if (plus != groups[0].To - 2 || !b.Is(plus + 1, rand)) return "the first group doesn't count up from an item";
            p.Spans[2] = b.Between(groups[0].From, plus);
            plus = b.Next(groups[1].From, "+");
            if (plus >= groups[1].To || !b.Is(plus + 1, rand) || !b.Is(plus + 2, "-")) return "the second group doesn't count up from an item";
            p.Spans[3] = b.Between(groups[1].From, plus);
            p.Spans[7] = b.Between(plus + 3, groups[1].To);
            return null;
        }

        private static string Parse(string text, string relPath, out Parsed p)
        {
            p = new Parsed { RelPath = relPath, Text = text };
            string shape = $"DSPRE can't read the prizes in {Function} in {relPath}, so edit them in that file";
            HgEngineSymbolTable items = HgEngineSymbolTable.Load(ItemH);
            if (items == null) return $"{ItemH} couldn't be read.";
            CSourceFile file = CSourceFile.For(text);
            (int Open, int Close)? body = file.FunctionBody(Function);
            if (body == null) return $"{relPath} has no {Function}.";
            Body b = new Body { Text = text, T = file.Tokens.Where(k => k.Start > body.Value.Open && k.Start < body.Value.Close).ToList() };

            List<(int Label, int From, int To)> labels = Labels(b);
            foreach ((int label, int slot, string place) in new[] { (1, 4, "second place"), (2, 5, "third place"), (-1, 6, "everyone else") })
            {
                (int Label, int From, int To) c = labels.FirstOrDefault(l => l.Label == label);
                List<(int From, int To)> v = c.From == 0 ? new List<(int From, int To)>() : b.PrizeValues(c.From, c.To);
                if (v.Count != 1) return $"{shape}: {place} doesn't get one prize.";
                p.Spans[slot] = b.Between(v[0].From, v[0].To);
            }
            (int Label, int From, int To) first = labels.FirstOrDefault(l => l.Label == 0);
            if (first.From == 0) return shape + ": first place is missing.";
            if (ParseFirstPlace(b, first, p) is string wrong) return $"{shape}: {wrong}.";

            for (int k = 0; k < p.Spans.Length; k++)
            {
                if (b.Eval(p.Spans[k], k >= 2 && k <= 6 ? items : null) is not int value) return shape + ": a prize isn't a number or item DSPRE knows.";
                p.Values[k] = value;
            }
            if (p.Values[7] != p.Values[1]) return shape + ": the two groups don't agree on how many slots the first fills.";
            return null;
        }

        private static bool TryParse(out Parsed p, out string error)
        {
            p = null;
            if (!HgEngineProject.IsActive) { error = "No hg-engine checkout is linked."; return false; }
            string relPath = Hooked() ? FindSource() : null;
            if (relPath == null) { error = "Update hg-engine to edit the Bug Contest prizes."; return false; }
            error = Parse(HgEngineFileCache.GetText(FullPath(relPath)).Replace("\r\n", "\n"), relPath, out p);
            return error == null;
        }

        public static BugContestPrizes TryRead(out string why)
        {
            if (!TryParse(out Parsed p, out why)) return null;
            BugContestPrizes prizes = new BugContestPrizes
            {
                RollCount = p.Values[0], FirstRunLength = p.Values[1], FirstStart = p.Values[2], SecondStart = p.Values[3],
                Second = p.Values[4], Third = p.Values[5], Consolation = p.Values[6], FromSource = true,
            };
            prizes.SourceLoaded = prizes.Values();
            return prizes;
        }

        // Writes values changed since loaded; a value also changed in the file stops the save.
        public static bool TryWrite(int[] loaded, BugContestPrizes edited, out string error)
        {
            if (!TryParse(out Parsed p, out error)) return false;
            HgEngineSymbolTable items = HgEngineSymbolTable.Load(ItemH);
            int[] want = edited.Values().Append(edited.FirstRunLength).ToArray();
            int[] before = loaded.Append(loaded[1]).ToArray();
            List<(Span At, string Text)> edits = new List<(Span At, string Text)>();
            for (int k = 0; k < want.Length; k++)
            {
                if (want[k] == before[k] || want[k] == p.Values[k]) continue;
                if (p.Values[k] != before[k]) { error = $"{p.RelPath} was also changed since the prizes were opened. Discard to see that change."; return false; }
                bool item = k >= 2 && k <= 6;
                edits.Add((p.Spans[k], item && items.TryGetNameWithPrefix(want[k], "ITEM_", out string name) ? name : want[k].ToString()));
            }
            if (edits.Count == 0) return true;
            string text = p.Text;
            foreach ((Span at, string value) in edits.OrderByDescending(e => e.At.Start))
                text = text.Substring(0, at.Start) + value + text.Substring(at.End);

            string relPath = p.RelPath;
            return HgEngineVerifiedWrite.TryWrite(FullPath(relPath), relPath, text, written =>
            {
                string problem = Parse(written, relPath, out Parsed back);
                if (problem != null) return problem;
                for (int k = 0; k < want.Length; k++)
                    if (back.Values[k] != (want[k] != before[k] ? want[k] : p.Values[k])) return "a prize reads back differently";
                return null;
            }, out error);
        }
    }
}
