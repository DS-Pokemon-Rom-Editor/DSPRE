using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.HgEngine
{
    /// <summary>hg-engine animation source. Edits touch only the changed text.</summary>
    public sealed class HgEngineAnimSource
    {
        private readonly Func<string, AsmAssembly> _assemble;

        public string Text { get; }
        public AsmSourceFile File { get; }
        public AsmAssembly Assembly { get; }
        public IReadOnlyDictionary<string, HgEngineScriptCommands.AnimationMacro> Macros { get; }
        public IReadOnlyList<string> Labels { get; }

        public HgEngineAnimSource(string text, Func<string, AsmAssembly> assemble,
            IReadOnlyDictionary<string, HgEngineScriptCommands.AnimationMacro> macros)
        {
            Text = text ?? "";
            _assemble = assemble;
            File = AsmSourceFile.For(Text);
            Assembly = assemble(Text);
            Macros = macros;
            Labels = File.Lines.Select(File.LabelOf).Where(n => n != null).ToList();
            _built = Assembly.Lines.Where(l => l.Built).Select(l => l.Line).ToHashSet();
        }

        private readonly HashSet<int> _built;

        public bool IsBuilt(int line) => _built.Contains(line);

        public static HgEngineAnimSource Read(string text) =>
            new HgEngineAnimSource(text, HgEngineScriptCommands.AnimationAssembler(), HgEngineScriptCommands.AnimationMacros());

        public HgEngineAnimSource WithText(string text) => new HgEngineAnimSource(text, _assemble, Macros);

        public bool HasLine(int line) => line >= 0 && line < File.Lines.Count;

        public AsmLineWords LineOfWord(int word) =>
            Assembly.Lines.FirstOrDefault(l => l.WordCount > 0 && word >= l.FirstWord && word < l.FirstWord + l.WordCount);

        public HgEngineScriptCommands.AnimationMacro MacroOf(int line) =>
            HasLine(line) && Macros.TryGetValue(CommandName(line), out HgEngineScriptCommands.AnimationMacro macro) ? macro : null;

        private string CommandName(int line)
        {
            AsmLine l = File.Lines[line];
            int at = File.CommandWord(l);
            return at < l.Words.Count ? l.Words[at].Text(Text) : "";
        }

        private List<(int Start, int End)> ArgumentSpans(int line)
        {
            AsmLine l = File.Lines[line];
            return File.Arguments(l, File.CommandWord(l) + 1);
        }

        public List<string> ArgumentTexts(int line) =>
            HasLine(line) ? ArgumentSpans(line).Select(a => Text.Substring(a.Start, a.End - a.Start)).ToList() : new List<string>();

        public int? ValueOf(string expression) => Assembly.ValueOf(expression);

        public string HeadingAbove(int line, int previousLine)
        {
            List<string> parts = new List<string>();
            for (int i = previousLine + 1; i <= line && i < File.Lines.Count; i++)
            {
                AsmLine l = File.Lines[i];
                string label = File.LabelOf(l);
                if (label != null && IsBuilt(i)) parts.Add(label + ":");
                if (IsCondition(l)) parts.Add(Text.Substring(l.Words[0].Start, l.Words[^1].End - l.Words[0].Start));
            }
            return string.Join("  ", parts);
        }

        private bool IsCondition(AsmLine l) =>
            l.Is(Text, 0, ".if") || l.Is(Text, 0, ".elseif") || l.Is(Text, 0, ".else") || l.Is(Text, 0, ".endif");

        private string NewLine => Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

        private static string Replace(string text, int start, int end, string with) => text.Substring(0, start) + with + text.Substring(end);

        /// <summary>Sets an argument. Placeholders the command now reads become 0.</summary>
        public string WithArgument(int line, int param, string value)
        {
            List<(int Start, int End)> args = ArgumentSpans(line);
            if (param < 0 || param >= args.Count) return Text;
            string text = Replace(Text, args[param].Start, args[param].End, value);
            for (int tries = 0; tries < args.Count; tries++)
            {
                AsmSourceFile file = AsmSourceFile.For(text);
                AsmLine edited = file.Lines[line];
                List<string> errors = _assemble(text).Errors.Where(e => e.Start >= edited.Start && e.End <= edited.End).Select(e => e.Message).ToList();
                (int Start, int End) placeholder = file.Arguments(edited, file.CommandWord(edited) + 1)
                    .FirstOrDefault(a => text[a.Start] == '"' && errors.Any(m => m.Contains(text.Substring(a.Start, a.End - a.Start), StringComparison.Ordinal)));
                if (placeholder.End == 0) break;
                text = Replace(text, placeholder.Start, placeholder.End, "0");
            }
            return text;
        }

        /// <summary>Changes the command, keeping old arguments.</summary>
        public string WithCommand(int line, HgEngineScriptCommands.AnimationMacro macro)
        {
            AsmLine l = File.Lines[line];
            HgEngineScriptCommands.AnimationMacro was = MacroOf(line);
            List<string> old = ArgumentTexts(line);
            Queue<string> jumps = new Queue<string>(old.Where((_, p) => was != null && p < was.IsLabel.Count && was.IsLabel[p]));
            Queue<string> values = new Queue<string>(old.Where((_, p) => was == null || p >= was.IsLabel.Count || !was.IsLabel[p]));
            IEnumerable<string> args = macro.IsLabel.Select(jump => jump
                ? jumps.Count > 0 ? jumps.Dequeue() : Labels.Count > 0 ? Labels[0] : "0"
                : values.Count > 0 ? values.Dequeue() : "0");
            string command = macro.Parameters.Count == 0 ? macro.Name : macro.Name + " " + string.Join(", ", args);
            return Replace(Text, l.Words[File.CommandWord(l)].Start, l.Words[^1].End, command);
        }

        /// <summary>Adds a command above the last end, or after the last command.</summary>
        public string WithCommandAdded(string command)
        {
            int endOp = BattleAnimCommands.Id(WazaSeqVersion.HGSS, "End");
            int lastEnd = -1, lastCommand = -1;
            for (int i = 0; i < File.Lines.Count; i++)
            {
                HgEngineScriptCommands.AnimationMacro macro = MacroOf(i);
                if (macro == null || !IsBuilt(i)) continue;
                lastCommand = i;
                if (macro.OpId == endOp && macro.Parameters.Count == 0) lastEnd = i;
            }
            if (lastEnd >= 0)
            {
                AsmLine end = File.Lines[lastEnd];
                int word = File.CommandWord(end);
                return word == 0 ? Text.Insert(end.Start, Indent(end) + command + NewLine)
                    : Text.Insert(end.Words[word].Start, command + NewLine + "    ");
            }
            if (lastCommand >= 0) return Text.Insert(BodyEnd(File.Lines[lastCommand]), NewLine + Indent(File.Lines[lastCommand]) + command);
            AsmLine close = File.Lines.FirstOrDefault(l => l.Is(Text, 0, ".close"));
            return close != null ? Text.Insert(close.Start, "    " + command + NewLine) : Text + NewLine + "    " + command + NewLine;
        }

        private string Indent(AsmLine line)
        {
            string lead = Text.Substring(line.Start, line.Words[0].Start - line.Start);
            return lead.Length > 0 && lead.All(char.IsWhiteSpace) ? lead : "    ";
        }

        public string WithoutCommand(int line)
        {
            AsmLine l = File.Lines[line];
            if (File.LabelOf(l) != null) return Replace(Text, l.Words[File.CommandWord(l)].Start, l.Words[^1].End, "");
            int end = l.End < Text.Length ? l.End + 1 : l.End;
            return Text.Remove(l.Start, end - l.Start);
        }

        /// <summary>Swaps with the neighbouring line and stops at directives.</summary>
        public string WithLineMoved(int line, int dir)
        {
            int step = Math.Sign(dir), other = line + step, beyond = other;
            while (HasLine(beyond) && IsLabelOnly(beyond)) beyond += step;
            if (!HasLine(line) || !HasLine(beyond) || IsDirective(File.Lines[beyond])) return Text;
            AsmLine a = File.Lines[Math.Min(line, other)], b = File.Lines[Math.Max(line, other)];
            bool commands = HasCommand(a) && HasCommand(b);
            string text = Replace(Text, BodyStart(b, commands), BodyEnd(b), Body(a, commands));
            return Replace(text, BodyStart(a, commands), BodyEnd(a), Body(b, commands));
        }

        private bool HasCommand(AsmLine l) => File.CommandWord(l) < l.Words.Count;
        private int BodyStart(AsmLine l, bool fromCommand) => fromCommand ? l.Words[File.CommandWord(l)].Start : l.Start;

        private bool IsLabelOnly(int line) => File.LabelOf(File.Lines[line]) != null && File.CommandWord(File.Lines[line]) >= File.Lines[line].Words.Count;
        private bool IsDirective(AsmLine l) => l.Words.Count > 0 && l.Words[0].Text(Text).StartsWith('.');
        private int BodyEnd(AsmLine l) => l.End > l.Start && Text[l.End - 1] == '\r' ? l.End - 1 : l.End;
        private string Body(AsmLine l, bool fromCommand) => Text.Substring(BodyStart(l, fromCommand), BodyEnd(l) - BodyStart(l, fromCommand));

        /// <summary>A name like the old one with the new value, else the number.</summary>
        public string NameFor(string old, int value)
        {
            string number = value.ToString(CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(old) || !(char.IsLetter(old[0]) || old[0] == '_') || old.IndexOf('_') <= 0) return number;
            string best = null;
            int bestShared = old.IndexOf('_') + 1;
            foreach (string name in Assembly.DefinitionNames)
            {
                int shared = 0;
                while (shared < name.Length && shared < old.Length && char.ToUpperInvariant(name[shared]) == char.ToUpperInvariant(old[shared])) shared++;
                if (shared < bestShared || shared == 0 || ValueOf(name) != value) continue;
                best = name;
                bestShared = shared + 1;
            }
            return best ?? number;
        }
    }
}
