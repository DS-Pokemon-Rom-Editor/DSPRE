using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DSPRE.Avalonia.Data;
using DSPRE.Graphics;
using DSPRE.HgEngine;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.Battle
{
    // Script tab completion, hints and hover: the checkout's macros or DSPRE's command names.
    public sealed partial class BattleScriptEditorViewModel : ICodeAssistSource
    {
        private readonly record struct Caret(string Command, int Value, string Word, string Line, int Column);

        private Caret CaretAt(int line, int column)
        {
            string text = (IsSourceCards ? _sourceText : _commandsText) ?? "";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            if (line < 1 || line > lines.Length) return new Caret(null, -2, "", "", 0);
            string full = lines[line - 1];
            int at = Math.Clamp(column - 1, 0, full.Length);
            string before = full.Substring(0, at);
            if (before.Contains("//", StringComparison.Ordinal) || before.TrimStart().StartsWith('#') || before.Contains(';'))
                return new Caret(null, -2, "", full, at);

            int start = 0;
            while (start < before.Length && char.IsWhiteSpace(before[start])) start++;
            int end = start;
            while (end < before.Length && IsWordChar(before[end])) end++;
            if (IsSourceCards && end < before.Length && before[end] == ':')
            {
                start = end + 1;
                while (start < before.Length && char.IsWhiteSpace(before[start])) start++;
                end = start;
                while (end < before.Length && IsWordChar(before[end])) end++;
            }
            string command = before.Substring(start, end - start);
            if (end == before.Length) return new Caret(null, -1, command, full, at);

            string rest = before.Substring(end);
            int wordStart = rest.Length;
            while (wordStart > 0 && (IsWordChar(rest[wordStart - 1]) || (!IsSourceCards && rest[wordStart - 1] == '='))) wordStart--;
            string word = rest.Substring(wordStart);
            int value = IsSourceCards ? rest.Count(c => c == ',')
                : rest.Substring(0, wordStart).Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries).Length;
            return new Caret(command, value, word, full, at);
        }

        private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

        public Task<IReadOnlyList<CodeCompletion>> CompletionAsync(int line, int column)
        {
            Caret caret = CaretAt(line, column);
            IReadOnlyList<CodeCompletion> items = caret.Value == -2 ? Array.Empty<CodeCompletion>()
                : IsSourceCards ? MacroCompletions(caret) : CommandCompletions(caret);
            return Task.FromResult(items);
        }

        public Task<CodeSignature> SignatureAsync(int line, int column)
        {
            Caret caret = CaretAt(line, column);
            if (caret.Command == null || caret.Value < 0) return Task.FromResult<CodeSignature>(null);
            return Task.FromResult(IsSourceCards ? MacroSignature(caret.Command, caret.Value) : CommandSignature(caret.Command, caret.Value));
        }

        public Task<string> HoverAsync(int line, int column)
        {
            Caret caret = CaretAt(line, column + 1);
            string word = WordAround(caret.Line, caret.Column);
            if (string.IsNullOrEmpty(word)) return Task.FromResult<string>(null);
            return Task.FromResult(IsSourceCards ? MacroHover(word) : CommandHover(caret, word));
        }

        private static string WordAround(string line, int at)
        {
            int start = Math.Min(at, line.Length), end = start;
            while (start > 0 && IsWordChar(line[start - 1])) start--;
            while (end < line.Length && IsWordChar(line[end])) end++;
            return line.Substring(start, end - start);
        }

        private IReadOnlyDictionary<string, HgEngineScriptCommands.AnimationMacro> Macros =>
            _source?.Macros ?? HgEngineScriptCommands.AnimationMacros();

        private List<CodeCompletion> MacroCompletions(Caret caret)
        {
            IReadOnlyDictionary<string, HgEngineScriptCommands.AnimationMacro> macros = Macros;
            if (caret.Value == -1)
                return macros.Values.OrderBy(m => m.Name, StringComparer.Ordinal)
                    .Select(m => new CodeCompletion(m.Name, m.Name, MacroLabel(m), MacroDoc(m))).ToList();
            if (!macros.TryGetValue(caret.Command, out HgEngineScriptCommands.AnimationMacro macro) || caret.Value >= macro.Parameters.Count)
                return new List<CodeCompletion>();

            if (macro.IsLabel[caret.Value])
                return (_source?.Labels ?? Array.Empty<string>()).Select(n => new CodeCompletion(n, n, "Label", null)).ToList();

            List<CodeCompletion> items = new List<CodeCompletion>();
            string raw = macro.IsShortcut ? null : BattleAnimCommands.Name(_version, macro.OpId);
            int arg = macro.ArgOf[caret.Value];
            if (raw != null && arg >= 0 && BattleAnimSchema.EnumFor(raw, arg) is BattleAnimSchema.EnumOption[] options)
                items.AddRange(options.Select(o => new CodeCompletion($"{o.Value}  {o.Label}", o.Value.ToString(CultureInfo.InvariantCulture), o.Label, null)));
            if (caret.Word.Length > 0 && _assembly != null)
                items.AddRange(_assembly.DefinitionNames.OrderBy(n => n, StringComparer.Ordinal)
                    .Select(n => new CodeCompletion(n, n, _assembly.ValueOf(n)?.ToString(CultureInfo.InvariantCulture), null)));
            return items;
        }

        private static string MacroLabel(HgEngineScriptCommands.AnimationMacro macro) =>
            macro.Parameters.Count == 0 ? macro.Name : macro.Name + " " + string.Join(", ", macro.Parameters);

        private string MacroDoc(HgEngineScriptCommands.AnimationMacro macro)
        {
            if (macro.IsShortcut) return macro.Comment;
            string raw = BattleAnimCommands.Name(_version, macro.OpId);
            string doc = raw == null ? null : BattleAnimSchema.OpcodeDoc(raw);
            return string.IsNullOrEmpty(doc) ? null : doc;
        }

        private string MacroParamName(HgEngineScriptCommands.AnimationMacro macro, int p)
        {
            if (macro.IsShortcut || macro.ArgOf[p] < 0) return null;
            string raw = BattleAnimCommands.Name(_version, macro.OpId);
            string name = raw == null ? null : BattleAnimSchema.ParamName(raw, macro.ArgOf[p]);
            return name == null || name.StartsWith("Param ", StringComparison.Ordinal) ? null : name;
        }

        private CodeSignature MacroSignature(string command, int value)
        {
            if (!Macros.TryGetValue(command, out HgEngineScriptCommands.AnimationMacro macro)
                || macro.Parameters.Count == 0) return null;
            StringBuilder label = new StringBuilder(macro.Name).Append(' ');
            int start = -1, end = -1;
            for (int p = 0; p < macro.Parameters.Count; p++)
            {
                if (p > 0) label.Append(", ");
                if (p == value) start = label.Length;
                label.Append(macro.Parameters[p]);
                if (p == value) end = label.Length;
            }
            string param = value < macro.Parameters.Count ? MacroParamName(macro, value) : null;
            string doc = string.Join("\n", new[] { param, MacroDoc(macro) }.Where(s => !string.IsNullOrEmpty(s)));
            return new CodeSignature(label.ToString(), doc, start, end);
        }

        private string MacroHover(string word)
        {
            if (Macros.TryGetValue(word, out HgEngineScriptCommands.AnimationMacro macro))
            {
                string doc = MacroDoc(macro);
                IEnumerable<string> names = macro.Parameters.Select((n, p) => MacroParamName(macro, p) is string s ? $"- `{n}`: {s}" : $"- `{n}`");
                return $"## {MacroLabel(macro)}" + (doc == null ? "" : "\n" + doc) + (macro.Parameters.Count == 0 ? "" : "\n" + string.Join("\n", names));
            }
            return _assembly?.ValueOf(word) is int value && _assembly.DefinitionNames.Contains(word, StringComparer.OrdinalIgnoreCase)
                ? $"`{word}` = {value}" : null;
        }

        private bool TryCommand(string name, out int op, out string raw)
        {
            _nameToOp ??= NameToOp();
            raw = null;
            if (name == null || !_nameToOp.TryGetValue(name, out op)) { op = -1; return false; }
            raw = OpNameOf(op);
            return true;
        }

        private List<CodeCompletion> CommandCompletions(Caret caret)
        {
            if (caret.Value == -1)
                return OpcodeNames.Select(raw => (raw, name: BattleAnimSchema.CommandName(raw, !IsAnimation)))
                    .Where(c => !string.IsNullOrEmpty(c.name)).DistinctBy(c => c.name)
                    .Select(c => new CodeCompletion(c.name, c.name, BattleAnimSchema.OpcodeDisplay(c.raw, !IsAnimation), NullIfEmpty(BattleAnimSchema.OpcodeDoc(c.raw, !IsAnimation))))
                    .ToList();
            if (!TryCommand(caret.Command, out int op, out string raw)) return new List<CodeCompletion>();

            int equals = caret.Word.IndexOf('=');
            if (equals > 0)
            {
                int arg = ResolveArgIndex(raw, caret.Word.Substring(0, equals), !IsAnimation);
                BattleAnimSchema.EnumOption[] options = arg < 0 ? null : BattleAnimSchema.EnumFor(raw, arg);
                return options == null ? new List<CodeCompletion>()
                    : options.Select(o => BattleAnimSchema.Token(o.Label, true))
                        .Select(t => new CodeCompletion(t, t, null, null)).ToList();
            }
            int count = ArgCountOf(op, Array.Empty<int>());
            return Enumerable.Range(0, count)
                .Where(i => !BattleAnimSchema.ParamName(raw, i, !IsAnimation).StartsWith("Param ", StringComparison.Ordinal))
                .Select(i => BattleAnimSchema.ArgToken(raw, i, !IsAnimation) + "=")
                .Where(t => !caret.Line.Contains(" " + t, StringComparison.OrdinalIgnoreCase))
                .Select(t => new CodeCompletion(t, t, null, null)).ToList();
        }

        private static string NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

        private CodeSignature CommandSignature(string command, int value)
        {
            if (!TryCommand(command, out int op, out string raw)) return null;
            int count = ArgCountOf(op, Array.Empty<int>());
            if (count == 0) return null;
            StringBuilder label = new StringBuilder(command).Append(' ');
            int start = -1, end = -1;
            for (int i = 0; i < count; i++)
            {
                if (i > 0) label.Append(' ');
                if (i == value) start = label.Length;
                label.Append(BattleAnimSchema.ArgToken(raw, i, !IsAnimation)).Append('=');
                if (i == value) end = label.Length;
            }
            return new CodeSignature(label.ToString(), NullIfEmpty(BattleAnimSchema.OpcodeDoc(raw, !IsAnimation)), start, end);
        }

        private string CommandHover(Caret caret, string word)
        {
            string command = caret.Value == -1 ? word : caret.Command;
            if (TryCommand(word, out int _, out string raw) && string.Equals(word, command, StringComparison.OrdinalIgnoreCase))
            {
                string doc = BattleAnimSchema.OpcodeDoc(raw, !IsAnimation);
                return $"## {BattleAnimSchema.OpcodeDisplay(raw, !IsAnimation)}" + (string.IsNullOrEmpty(doc) ? "" : "\n" + doc);
            }
            if (!TryCommand(caret.Command, out int _, out raw)) return null;
            int arg = ResolveArgIndex(raw, word, !IsAnimation);
            return arg < 0 ? null : BattleAnimSchema.ParamName(raw, arg, !IsAnimation);
        }
    }
}
