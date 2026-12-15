using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.HgEngine
{
    /// <summary>The particle files an hg-engine move animation source loads.</summary>
    public static class HgEngineAnimParticles
    {
        public readonly record struct Load(int File, bool Orthographic, int Start, int End);

        /// <param name="value">Resolves names like constants. Null allows numbers only.</param>
        public static List<Load> Loads(string source, Func<string, int?> value = null)
        {
            List<Load> found = new List<Load>();
            string macros = HgEngineScriptCommands.AnimationMacroText();
            if (macros == null || string.IsNullOrEmpty(source)) return found;
            Dictionary<string, (int Slot, int File)> loaders = Loaders(macros, MacroFor("LoadParticleSystem"));
            string projectionMacro = MacroFor("SetCameraProjection");
            Dictionary<int, int> projection = new Dictionary<int, int>();
            AsmSourceFile file = AsmSourceFile.For(source);
            bool Read(CToken token, out int number)
            {
                if (Literal(source, token, out number)) return true;
                int? named = token.Length > 0 ? value?.Invoke(token.Text(source)) : null;
                number = named ?? 0;
                return named != null;
            }
            foreach (AsmLine line in file.Lines)
            {
                int at0 = file.CommandWord(line);
                if (at0 >= line.Words.Count || line.Words[at0].Kind != CTokenKind.Identifier) continue;
                string name = line.Words[at0].Text(source);
                List<CToken> args = Arguments(source, line, at0 + 1);
                if (name == projectionMacro && args.Count >= 2 && Read(args[0], out int slot) && Read(args[1], out int mode))
                    projection[slot] = mode;
                if (!loaders.TryGetValue(name, out (int Slot, int File) at) || at.File >= args.Count) continue;
                if (!Read(args[at.File], out int particleFile)) continue;
                bool perspective = at.Slot < args.Count && Read(args[at.Slot], out int loadSlot)
                    && projection.TryGetValue(loadSlot, out int p) && p == 0;
                found.Add(new Load(particleFile, !perspective, args[at.File].Start, args[at.File].End));
            }
            return found;
        }

        public static string Retarget(string source, int from, int to, out int changed, Func<string, int?> value = null)
        {
            List<Load> loads = Loads(source, value).Where(l => l.File == from).ToList();
            changed = loads.Count;
            for (int i = loads.Count - 1; i >= 0; i--)
                source = source.Remove(loads[i].Start, loads[i].End - loads[i].Start).Insert(loads[i].Start, to.ToString());
            return source;
        }

        private static string MacroFor(string command)
        {
            int op = BattleAnimCommands.Id(WazaSeqVersion.HGSS, command);
            return HgEngineScriptCommands.Animation().TryGetValue(op, out HgEngineScriptCommands.Command c) ? c.Name : null;
        }

        // Start with the load macro, then add macros that forward their parameters to a loader.
        private static Dictionary<string, (int Slot, int File)> Loaders(string macros, string loadMacro)
        {
            Dictionary<string, (int Slot, int File)> loaders = new Dictionary<string, (int Slot, int File)>();
            if (loadMacro == null) return loaders;
            loaders[loadMacro] = (0, 1);
            List<AsmMacro> all = AsmSourceFile.For(macros).Macros.ToList();
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (AsmMacro macro in all.Where(m => !loaders.ContainsKey(m.Name)))
                    foreach (AsmLine line in macro.Body)
                    {
                        if (!loaders.TryGetValue(line.Words[0].Text(macros), out (int Slot, int File) inner)) continue;
                        List<CToken> args = Arguments(macros, line);
                        int slot = inner.Slot < args.Count ? macro.Parameters.IndexOf(args[inner.Slot].Text(macros)) : -1;
                        int file = inner.File < args.Count ? macro.Parameters.IndexOf(args[inner.File].Text(macros)) : -1;
                        if (file < 0) continue;
                        loaders[macro.Name] = (slot < 0 ? int.MaxValue : slot, file);
                        grew = true;
                        break;
                    }
            }
            return loaders;
        }

        private static List<CToken> Arguments(string text, AsmLine line, int from = 1) =>
            CLexer.SplitOutsideBrackets(text, line.Words, from, line.Words.Count, ",")
                .Select(p => p.End - p.First == 1 ? line.Words[p.First] : new CToken(CTokenKind.Punct, line.Words[p.First].Start, 0))
                .ToList();

        private static bool Literal(string text, CToken token, out int value)
        {
            value = 0;
            return token.Length > 0 && CLexer.TryParseInt(token.Text(text), out value);
        }
    }
}
