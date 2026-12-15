using System.Collections.Generic;
using System.IO;

namespace DSPRE.HgEngine
{
    /// <summary>Mega Evolution and Primal Reversion forms, and the animation they play.</summary>
    public static class HgEngineFormChanges
    {
        public const string MegaRelPath = "src/battle/mega.c", PrimalRelPath = "src/battle/other_battle_calculators.c";
        private const string AnimationMove = "MOVE_470", PrimalCheck = "CanUndergoPrimalReversion";
        private const int PrimalForm = 1;
        private const string MegaScriptRelPath = "data/battle_scripts/subscripts/subscript_0297_HANDLE_MEGA_EVOLUTION.s";
        private const int OpponentLineOffset = 2;

        private static string _megaFrom, _primalFrom;
        private static Dictionary<int, int> _forms = new Dictionary<int, int>(), _stones = new Dictionary<int, int>();

        // Both play this animation with the Pokémon as attacker and defender.
        public static bool IsAnimation(int moveId) =>
            HgEngineProject.IsActive && HgEngineSymbolTable.Load("include/constants/moves.h") is { } moves
            && moves.TryGetValue(AnimationMove, out int id) && id == moveId;

        public static int FormAfter(int species) => Read() && _forms.TryGetValue(species, out int form) ? form : -1;

        public static int MegaStone(int species) => Read() && _stones.TryGetValue(species, out int item) ? item : -1;

        // The line the Mega script prints while the stone reacts. The opponent's version is two lines on.
        public static int ReactingMessage(bool opponent)
        {
            string text = HgEngineProject.IsActive ? Text(MegaScriptRelPath) : null;
            if (text == null) return -1;
            List<CToken> tokens = CLexer.Tokenize(text);
            for (int i = 0; i + 1 < tokens.Count; i++)
                if (tokens[i].Is(text, "PrintMessage") && int.TryParse(tokens[i + 1].Text(text), out int message))
                    return message + (opponent ? OpponentLineOffset : 0);
            return -1;
        }

        public static int KeyStone =>
            HgEngineSymbolTable.Load("include/constants/item.h") is { } items && items.TryGetValue("ITEM_KEY_STONE", out int id) ? id : -1;

        private static bool Read()
        {
            if (!HgEngineProject.IsActive) return false;
            string mega = Text(MegaRelPath), primal = Text(PrimalRelPath);
            if (!ReferenceEquals(mega, _megaFrom) || !ReferenceEquals(primal, _primalFrom))
            {
                (_forms, _stones) = Parse(mega, primal);
                _megaFrom = mega;
                _primalFrom = primal;
            }
            return true;
        }

        private static string Text(string relPath)
        {
            string path = Path.Combine(HgEngineProject.RepoPathUnc, relPath.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) ? HgEngineFileCache.GetText(path) : null;
        }

        private static (Dictionary<int, int> Forms, Dictionary<int, int> Stones) Parse(string mega, string primal)
        {
            Dictionary<int, int> forms = new Dictionary<int, int>(), stones = new Dictionary<int, int>();
            HgEngineSymbolTable species = HgEngineSymbolTable.Load("include/constants/species.h");
            HgEngineSymbolTable items = HgEngineSymbolTable.Load("include/constants/item.h");
            if (species == null) return (forms, stones);
            int? Value(string expression) => HgEngineSourceExpression.TryEvaluate(expression,
                n => species.TryGetValue(n, out int v) || items != null && items.TryGetValue(n, out v) ? v : null, out int r) ? r : null;
            if (mega != null)
            {
                CSourceFile file = CSourceFile.For(mega);
                foreach (string table in new[] { "sMegaTable", "sMegaMoveTable" })
                    foreach (CInitItem item in file.Find(table)?.Init?.Items ?? new List<CInitItem>())
                    {
                        if (item.List == null || Value(item.List.Field("baseForm")?.ValueText(mega) ?? "0") != 0) continue;
                        if (Value(item.List.Field("monindex")?.ValueText(mega)) is not int mon
                            || Value(item.List.Field("targetForm")?.ValueText(mega)) is not int form) continue;
                        forms.TryAdd(mon, form);
                        if (Value(item.List.Field("itemindex")?.ValueText(mega) ?? "") is int stone) stones.TryAdd(mon, stone);
                    }
            }
            if (primal != null && CSourceFile.For(primal).FunctionBody(PrimalCheck) is (int open, int close))
            {
                List<CToken> tokens = CLexer.Tokenize(primal, open, close);
                for (int i = 0; i + 2 < tokens.Count; i++)
                    if (tokens[i].Is(primal, "species") && tokens[i + 1].Is(primal, "==")
                        && species.TryGetValue(tokens[i + 2].Text(primal), out int mon))
                        forms.TryAdd(mon, PrimalForm);
            }
            return (forms, stones);
        }
    }
}
