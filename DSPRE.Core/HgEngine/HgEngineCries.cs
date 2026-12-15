using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DSPRE.HgEngine
{
    public static class HgEngineCries
    {
        public const string RelPath = "src/pokemon.c";
        private const string SpeciesHeader = "include/constants/species.h";

        private sealed record Case(string Condition, string Value);

        private sealed class Rules
        {
            public HgEngineSymbolTable Names;
            public Dictionary<int, List<Case>> BySpecies = new Dictionary<int, List<Case>>();
        }

        private static string _readFrom;
        private static Rules _rules;

        /// <summary>Forms can have a separate cry entry.</summary>
        public static int CryNumber(int species)
        {
            Rules rules = Load();
            if (rules == null) return species;
            int Name(string n) => rules.Names.TryGetValue(n, out int v) ? v : -1;
            if (species > Name("SPECIES_ARCEUS") && species < Name("SPECIES_VICTINI")) return Name("SPECIES_BULBASAUR");
            if (species <= Name("SPECIES_MAX_MON_NUM") || !HgEngineFormRegistry.TryGetBaseAndForm(species, out int baseSpecies, out int form)) return species;
            if (species >= Name("SPECIES_MEGA_START") && species <= Name("MAX_MEGA_NUM"))
                return species - Name("SPECIES_MEGA_START") + Name("CRY_SPECIES_BASE_VENUSAUR");
            int? Lookup(string n) => n == "form" ? form : n == "species" ? baseSpecies : rules.Names.TryGetValue(n, out int v) ? v : null;
            foreach (Case c in rules.BySpecies.GetValueOrDefault(baseSpecies) ?? new List<Case>())
                if ((c.Condition == null || HgEngineSourceExpression.TryEvaluate(c.Condition, Lookup, out int holds) && holds != 0)
                    && HgEngineSourceExpression.TryEvaluate(c.Value, Lookup, out int cry))
                    return cry;
            return baseSpecies;
        }

        public static bool HasOwnCry(int species)
        {
            int cry = CryNumber(species);
            return cry == species || Load()?.Names.TryGetValue("SPECIES_MAX_MON_NUM", out int last) == true && cry > last;
        }

        private static Rules Load()
        {
            if (!HgEngineProject.IsActive) return null;
            string path = Path.Combine(HgEngineProject.RepoPathUnc, RelPath.Replace('/', Path.DirectorySeparatorChar));
            string header = Path.Combine(HgEngineProject.RepoPathUnc, SpeciesHeader.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path) || !File.Exists(header)) return null;
            string text = HgEngineFileCache.GetText(path);
            if (!ReferenceEquals(text, _readFrom)) { _rules = Parse(text, HgEngineFileCache.GetText(header)); _readFrom = text; }
            return _rules;
        }

        private static Rules Parse(string text, string speciesHeader)
        {
            StringBuilder defines = new StringBuilder(speciesHeader).Append('\n');
            foreach (string line in text.Split('\n'))
                if (line.TrimStart().StartsWith("#define CRY_SPECIES_", StringComparison.Ordinal)) defines.Append(line).Append('\n');
            Rules rules = new Rules { Names = HgEngineSymbolTable.Parse(defines.ToString()) };

            int body = text.IndexOf("GrabCryNumSpeciesForm(u32 species, u32 form)", StringComparison.Ordinal);
            int sw = body < 0 ? -1 : text.IndexOf("switch (species)", body, StringComparison.Ordinal);
            if (sw < 0) return rules;
            List<CToken> tokens = CLexer.Tokenize(text, sw, text.Length).Where(t => t.Kind != CTokenKind.Comment).ToList();
            int depth = 0, at = 0;
            for (; at < tokens.Count; at++)
            {
                if (tokens[at].Is(text, "{")) depth++;
                else if (tokens[at].Is(text, "}") && --depth == 0) break;
                if (depth != 1 || !tokens[at].Is(text, "case") || at + 2 >= tokens.Count) continue;
                if (!rules.Names.TryGetValue(tokens[at + 1].Text(text), out int species)) continue;
                rules.BySpecies[species] = Cases(text, tokens, at + 3);
            }
            return rules;
        }

        // "return X;" or "if (C) { return X; }", up to the next case or break.
        private static List<Case> Cases(string text, List<CToken> tokens, int from)
        {
            List<Case> cases = new List<Case>();
            string condition = null;
            for (int i = from; i < tokens.Count; i++)
            {
                if (tokens[i].Is(text, "case") || tokens[i].Is(text, "default") || tokens[i].Is(text, "break")) break;
                if (tokens[i].Is(text, "if") && i + 1 < tokens.Count && tokens[i + 1].Is(text, "("))
                {
                    int close = Matching(text, tokens, i + 1);
                    condition = Span(text, tokens, i + 2, close);
                    i = close;
                }
                else if (tokens[i].Is(text, "return"))
                {
                    int end = i;
                    while (end < tokens.Count && !tokens[end].Is(text, ";")) end++;
                    cases.Add(new Case(condition, Span(text, tokens, i + 1, end)));
                    if (condition == null) break;
                    condition = null;
                    i = end;
                }
            }
            return cases;
        }

        private static int Matching(string text, List<CToken> tokens, int open)
        {
            int depth = 0;
            for (int i = open; i < tokens.Count; i++)
            {
                if (tokens[i].Is(text, "(")) depth++;
                else if (tokens[i].Is(text, ")") && --depth == 0) return i;
            }
            return tokens.Count - 1;
        }

        private static string Span(string text, List<CToken> tokens, int from, int to) =>
            from >= to ? "" : text.Substring(tokens[from].Start, tokens[to - 1].End - tokens[from].Start);
    }
}
