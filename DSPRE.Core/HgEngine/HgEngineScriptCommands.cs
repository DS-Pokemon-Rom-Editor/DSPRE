using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;

namespace DSPRE.HgEngine
{
    /// <summary>
    /// The move-animation and battle-script commands a checkout defines, read from its own macros: armips/include/
    /// animscriptcmd.s (".word 0xNN, args") and asm/include/battle_commands.inc (".long NN" then one ".long" per
    /// argument). hg-engine adds commands past the game's own, which readers that only know the retail tables stop at.
    /// </summary>
    public static class HgEngineScriptCommands
    {
        public const string AnimMacrosRelPath = "armips/include/animscriptcmd.s";
        public const string BattleMacrosRelPath = "asm/include/battle_commands.inc";

        public readonly record struct Command(string Name, int ArgCount);

        private static readonly Dictionary<string, (DateTime Stamp, Dictionary<int, Command> Commands)> Cache = new();

        /// <summary>Animation commands by opcode, or an empty map when no checkout is open or the file is missing.</summary>
        public static IReadOnlyDictionary<int, Command> Animation() => Load(AnimMacrosRelPath, text => WithHandlerNames(ReadAnimation(text)));

        public const string AnimHandlersRelPath = "src/battle/anim.c";

        // Added commands are named after their anim.c handler, not their macro.
        private static Dictionary<int, Command> WithHandlerNames(Dictionary<int, Command> commands)
        {
            string path = MacroPath(AnimHandlersRelPath);
            HgEngineSymbolTable battle = HgEngineSymbolTable.Load("include/battle.h");
            if (path == null || battle == null || !battle.TryGetValue("NUM_VANILLA_ANIM_SCRIPT_COMMANDS", out int vanilla)) return commands;
            string text = HgEngineFileCache.GetText(path);
            foreach (CInitItem item in CSourceFile.For(text).Find("gNewAnimScrTable")?.Init?.Items ?? new List<CInitItem>())
            {
                if (item.IsConditional || item.IndexText == null) continue;
                if (!HgEngineSourceExpression.TryEvaluate(item.IndexText, n => battle.TryGetValue(n, out int v) ? v : null, out int index)) continue;
                string handler = item.ValueText(text).Trim();
                if (commands.TryGetValue(vanilla + index, out Command c))
                    commands[vanilla + index] = c with { Name = handler.StartsWith("AnimScrCmd_", StringComparison.Ordinal) ? handler.Substring(11) : handler };
            }
            return commands;
        }

        /// <summary>Battle-script commands by opcode, or an empty map when no checkout is open or the file is missing.</summary>
        public static IReadOnlyDictionary<int, Command> Battle() => Load(BattleMacrosRelPath, ReadBattle);

        public static string AnimationMacroText()
        {
            string path = MacroPath(AnimMacrosRelPath);
            return path == null ? null : HgEngineFileCache.GetText(path);
        }

        private static string MacroPath(string rel)
        {
            if (!HgEngineProject.IsActive) return null;
            string path = Path.Combine(HgEngineProject.RepoPathUnc, rel.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) ? path : null;
        }

        private static Dictionary<int, Command> Load(string rel, Func<string, Dictionary<int, Command>> read)
        {
            string path = MacroPath(rel);
            if (path == null) return new Dictionary<int, Command>();
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            string key = path;
            lock (Cache)
            {
                if (Cache.TryGetValue(key, out (DateTime Stamp, Dictionary<int, Command> Commands) hit) && hit.Stamp == stamp) return hit.Commands;
                Dictionary<int, Command> commands = read(HgEngineFileCache.GetText(path));
                Cache[key] = (stamp, commands);
                return commands;
            }
        }

        // One-line macros like ".macro name,a,b" / ".word 0x58, a, b" / ".endmacro".
        internal static Dictionary<int, Command> ReadAnimation(string text)
        {
            Dictionary<int, Command> map = new Dictionary<int, Command>();
            foreach (AnimationMacro macro in ReadAnimationMacroList(text).Where(m => m.OneLine && m.OpId >= 0))
                map.TryAdd(macro.OpId, new Command(macro.Name, macro.ArgCount));
            return map;
        }

        /// <summary>ArgOf: the command argument each parameter fills, or -1.</summary>
        public sealed record AnimationMacro(string Name, int OpId, IReadOnlyList<string> Parameters, IReadOnlyList<int> ArgOf,
            IReadOnlyList<bool> IsLabel, string Comment, int ArgCount, bool OneLine)
        {
            public bool IsShortcut => OpId < 0;
        }

        private static (string Path, DateTime Stamp, Dictionary<string, AnimationMacro> Macros) _macroCache;

        public static IReadOnlyDictionary<string, AnimationMacro> AnimationMacros()
        {
            string path = MacroPath(AnimMacrosRelPath);
            if (path == null) return new Dictionary<string, AnimationMacro>();
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            lock (Cache)
            {
                if (_macroCache.Macros == null || _macroCache.Path != path || _macroCache.Stamp != stamp)
                    _macroCache = (path, stamp, ReadAnimationMacros(HgEngineFileCache.GetText(path)));
                return _macroCache.Macros;
            }
        }

        /// <summary>Caches includes for later builds.</summary>
        public static Func<string, AsmAssembly> AnimationAssembler()
        {
            Dictionary<string, string> includes = new Dictionary<string, string>(StringComparer.Ordinal);
            string Include(string rel)
            {
                if (includes.TryGetValue(rel, out string known)) return known;
                string path = HgEngineProject.IsActive ? Path.Combine(HgEngineProject.RepoPathUnc, rel.Replace('/', Path.DirectorySeparatorChar)) : null;
                return includes[rel] = path != null && File.Exists(path) ? HgEngineFileCache.GetText(path) : null;
            }
            return text => AsmSourceFile.For(text ?? "").Assemble(Include);
        }

        internal static Dictionary<string, AnimationMacro> ReadAnimationMacros(string text)
        {
            Dictionary<string, AnimationMacro> map = new Dictionary<string, AnimationMacro>(StringComparer.OrdinalIgnoreCase);
            foreach (AnimationMacro macro in ReadAnimationMacroList(text)) map.TryAdd(macro.Name, macro);
            return map;
        }

        private static List<AnimationMacro> ReadAnimationMacroList(string text)
        {
            List<AnimationMacro> list = new List<AnimationMacro>();
            foreach (AsmMacro macro in AsmSourceFile.For(text).Macros)
            {
                int[] argOf = Enumerable.Repeat(-1, macro.Parameters.Count).ToArray();
                bool[] isLabel = new bool[macro.Parameters.Count];
                bool command = macro.Body.Count > 0 && macro.Body.All(l => l.Is(text, 0, ".word") || l.Is(text, 0, ".if") || l.Is(text, 0, ".endif"));
                int op = -1, word = 0;
                foreach (AsmLine line in command ? macro.Body.Where(l => l.Is(text, 0, ".word")) : Enumerable.Empty<AsmLine>())
                    foreach ((int First, int End) part in CLexer.SplitOutsideBrackets(text, line.Words, 1, line.Words.Count, ","))
                    {
                        List<CToken> value = line.Words.GetRange(part.First, part.End - part.First);
                        if (word == 0 && !(value.Count == 1 && CLexer.TryParseInt(value[0].Text(text), out op))) op = -1;
                        bool label = value.Any(t => t.Is(text, "."));
                        foreach (CToken t in value.Where(t => t.Kind == CTokenKind.Identifier))
                        {
                            int p = macro.Parameters.FindIndex(n => n.Equals(t.Text(text), StringComparison.OrdinalIgnoreCase));
                            if (p < 0 || argOf[p] >= 0) continue;
                            argOf[p] = word - 1;
                            isLabel[p] = label;
                        }
                        word++;
                    }
                string comment = command || macro.Body.Count == 0 ? null : string.Join(" ", macro.Body
                    .SelectMany(l => CLexer.Comments(text, l.Start, l.End)).Select(c => c.Text(text).TrimStart('/').Trim()));
                bool oneLine = macro.End == ".endmacro" && macro.Body.Count == 1 && command;
                list.Add(new AnimationMacro(macro.Name, command ? op : -1, macro.Parameters, argOf, isLabel,
                    string.IsNullOrEmpty(comment) ? null : comment, Math.Max(0, word - 1), oneLine));
            }
            return list;
        }

        // ".macro Name a, b" then ".long NN" and one ".long" per argument, then ".endm".
        internal static Dictionary<int, Command> ReadBattle(string text)
        {
            Dictionary<int, Command> map = new Dictionary<int, Command>();
            foreach (AsmMacro macro in AsmSourceFile.For(text).Macros)
            {
                if (macro.End != ".endm" || macro.Body.Count == 0 || macro.Body.Any(l => !l.Is(text, 0, ".long"))) continue;
                List<CToken> first = macro.Body[0].Words;
                if (first.Count == 2 && CLexer.TryParseInt(first[1].Text(text), out int op) && op >= 0)
                    map.TryAdd(op, new Command(macro.Name, macro.Body.Count - 1));
            }
            return map;
        }
    }
}
