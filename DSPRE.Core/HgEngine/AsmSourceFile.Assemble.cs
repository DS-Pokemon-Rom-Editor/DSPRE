using System;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.HgEngine
{
    /// <summary>Words a source line produced. Built is false in a skipped .if branch.</summary>
    public sealed record AsmLineWords(int Line, int FirstWord, int WordCount, bool Built);

    public sealed record AsmError(int Start, int End, string Message);

    public sealed class AsmAssembly
    {
        public List<int> Words { get; } = new();
        public List<AsmLineWords> Lines { get; } = new();
        /// <summary>Byte addresses.</summary>
        public Dictionary<string, int> Labels { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<AsmError> Errors { get; } = new();
        public int BaseAddress { get; internal set; }
        /// <summary>Every equ, .equ and .definelabel name from the file and its includes.</summary>
        public IReadOnlyCollection<string> DefinitionNames { get; internal set; } = Array.Empty<string>();
        internal Func<string, int?> Evaluator;

        public int? ValueOf(string expression) => Evaluator?.Invoke(expression);

        public byte[] Bytes()
        {
            byte[] bytes = new byte[Words.Count * 4];
            for (int i = 0; i < Words.Count; i++) BitConverter.TryWriteBytes(bytes.AsSpan(i * 4), Words[i]);
            return bytes;
        }
    }

    public sealed partial class AsmSourceFile
    {
        /// <summary>Builds the .word data through macros, equ values, labels and .if blocks.</summary>
        public AsmAssembly Assemble(Func<string, string> readInclude) => new AsmAssembler(this, readInclude).Run();

        public List<(int Start, int End)> Arguments(AsmLine line, int from) =>
            CLexer.SplitOutsideBrackets(Text, line.Words, from, line.Words.Count, ",")
                .Select(p => (line.Words[p.First].Start, line.Words[p.End - 1].End)).ToList();

        public string LabelOf(AsmLine line) =>
            line.Words.Count >= 2 && line.Words[0].Kind == CTokenKind.Identifier && line.Is(Text, 1, ":") ? line.Words[0].Text(Text) : null;

        public int CommandWord(AsmLine line) => LabelOf(line) == null ? 0 : 2;
    }

    internal sealed class AsmAssembler
    {
        private const int MaxDepth = 32;

        private readonly AsmSourceFile _file;
        private readonly Func<string, string> _readInclude;
        private readonly Dictionary<string, (AsmMacro Macro, string Text)> _macros = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AsmDefinition> _definitions = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _definitionTexts = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _definitionValues = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _evaluating = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _included = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> _macroLines = new();
        private readonly List<(AsmLine Line, string Message)> _includeErrors = new();

        private AsmAssembly _result;
        private Dictionary<string, int> _known;
        private HashSet<string> _fileLabels;
        private bool _finalPass;
        private bool _created, _closed;
        private int _here;
        private AsmLine _origin;

        private sealed class Branch
        {
            public bool Building;
            public bool Taken;
            public bool ParentBuilding;
        }

        public AsmAssembler(AsmSourceFile file, Func<string, string> readInclude)
        {
            _file = file;
            _readInclude = readInclude;
        }

        public AsmAssembly Run()
        {
            Collect(_file, null);
            Pass(new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase));
            _finalPass = true;
            Pass(new Dictionary<string, int>(_result.Labels, StringComparer.OrdinalIgnoreCase));
            _result.DefinitionNames = _definitions.Keys.ToList();
            _result.Evaluator = e => HgEngineSourceExpression.TryEvaluate(Substitute(e, 0), Lookup, out int v) ? v : null;
            return _result;
        }

        private void Pass(Dictionary<string, int> knownLabels)
        {
            _result = new AsmAssembly();
            _known = knownLabels;
            _definitionValues.Clear();
            _created = _closed = false;
            List<Branch> branches = new List<Branch>();
            for (int i = 0; i < _file.Lines.Count; i++)
            {
                if (_macroLines.Contains(i)) continue;
                AsmLine line = _file.Lines[i];
                _origin = line;
                int first = _result.Words.Count;
                bool built = Building(branches);
                Statement(_file.Text, line, branches, 0);
                _result.Lines.Add(new AsmLineWords(i, first, _result.Words.Count - first, built));
            }
            if (branches.Count > 0) Error(".if without .endif");
        }

        private void Collect(AsmSourceFile source, AsmLine includedFrom)
        {
            foreach (AsmMacro macro in source.Macros) _macros.TryAdd(macro.Name, (macro, source.Text));
            foreach (AsmDefinition definition in source.Definitions)
                if (_definitions.TryAdd(definition.Name, definition)) _definitionTexts[definition.Name] = definition.Value(source.Text);
            bool main = includedFrom == null;
            for (int i = 0; i < source.Lines.Count; i++)
            {
                AsmLine line = source.Lines[i];
                if (main && line.Is(source.Text, 0, ".macro"))
                {
                    int end = i;
                    while (end < source.Lines.Count && !source.Lines[end].Is(source.Text, 0, ".endmacro") && !source.Lines[end].Is(source.Text, 0, ".endm")) end++;
                    if (end >= source.Lines.Count) continue;
                    for (int k = i; k <= end; k++) _macroLines.Add(k);
                    i = end;
                    continue;
                }
                if (!line.Is(source.Text, 0, ".include") || line.Words.Count < 2 || line.Words[1].Kind != CTokenKind.String) continue;
                string path = line.Words[1].Text(source.Text).Trim('"');
                if (!_included.Add(path)) continue;
                string text = _readInclude?.Invoke(path);
                if (text == null) _includeErrors.Add((includedFrom ?? line, $"Can't find {path}"));
                else Collect(AsmSourceFile.For(text), includedFrom ?? line);
            }
        }

        private static bool Building(List<Branch> branches) => branches.Count == 0 || branches[^1].Building;

        private void Statement(string text, AsmLine line, List<Branch> branches, int depth)
        {
            List<CToken> words = line.Words;
            if (words.Count == 0) return;
            string head = words[0].Text(text);

            switch (head.ToLowerInvariant())
            {
                case ".if":
                {
                    bool parent = Building(branches);
                    bool value = parent && Condition(text, line, 1);
                    branches.Add(new Branch { ParentBuilding = parent, Building = value, Taken = value });
                    return;
                }
                case ".elseif":
                {
                    if (branches.Count == 0) { Error(".elseif without .if"); return; }
                    Branch b = branches[^1];
                    b.Building = b.ParentBuilding && !b.Taken && Condition(text, line, 1);
                    b.Taken |= b.Building;
                    return;
                }
                case ".else":
                {
                    if (branches.Count == 0) { Error(".else without .if"); return; }
                    Branch b = branches[^1];
                    b.Building = b.ParentBuilding && !b.Taken;
                    b.Taken = true;
                    return;
                }
                case ".endif":
                    if (branches.Count == 0) Error(".endif without .if");
                    else branches.RemoveAt(branches.Count - 1);
                    return;
            }
            if (!Building(branches)) return;

            int at = 0;
            if (words.Count >= 2 && words[0].Kind == CTokenKind.Identifier && line.Is(text, 1, ":"))
            {
                if (depth == 0 && !_result.Labels.TryAdd(head, Address)) Error($"Label {head} is defined twice");
                at = 2;
                if (at >= words.Count) return;
                head = words[at].Text(text);
            }
            if (at + 1 < words.Count && line.Is(text, at + 1, "equ")) return;

            switch (head.ToLowerInvariant())
            {
                case ".include":
                    foreach ((AsmLine _, string message) in _includeErrors.Where(e => e.Line == line)) Error(message);
                    return;
                case ".nds": case ".thumb": case ".arm": case ".equ": case ".definelabel":
                    return;
                case ".create":
                {
                    List<string> args = Values(text, line, at + 1);
                    _result.BaseAddress = args.Count > 1 && Evaluate(args[1], out int start) ? start : 0;
                    _created = true;
                    return;
                }
                case ".close":
                    _closed = true;
                    return;
                case ".macro":
                    Error(".macro without .endmacro");
                    return;
                case ".word":
                case ".dw":
                    Word(text, line, at + 1);
                    return;
            }

            if (_macros.TryGetValue(head, out (AsmMacro Macro, string Text) found))
            {
                Expand(found.Macro, found.Text, Values(text, line, at + 1), depth);
                return;
            }
            Error(head.StartsWith('.') ? $"DSPRE can't build {head}" : $"Unknown command {head}");
        }

        private int Address => _result.BaseAddress + _result.Words.Count * 4;

        private void Word(string text, AsmLine line, int from)
        {
            if (!_created || _closed) { Error(".word outside .create"); return; }
            _here = Address;
            foreach (string value in Values(text, line, from))
                _result.Words.Add(Evaluate(value, out int v) ? v : 0);
        }

        // armips swaps each parameter for its argument text, so the body is read again as text.
        private void Expand(AsmMacro macro, string macroText, List<string> args, int depth)
        {
            if (depth >= MaxDepth) { Error($"{macro.Name} calls itself too deeply"); return; }
            if (args.Count != macro.Parameters.Count)
            {
                Error($"{macro.Name} takes {macro.Parameters.Count} values, not {args.Count}");
                return;
            }
            Dictionary<string, string> bound = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < args.Count; i++) bound[macro.Parameters[i]] = args[i];

            List<Branch> branches = new List<Branch>();
            foreach (AsmLine bodyLine in macro.Body)
            {
                string built = string.Join(" ", bodyLine.Words.Select(w =>
                    w.Kind == CTokenKind.Identifier && bound.TryGetValue(w.Text(macroText), out string arg) ? arg : w.Text(macroText)));
                AsmSourceFile expanded = new AsmSourceFile(built, 0, built.Length);
                foreach (AsmLine l in expanded.Lines) Statement(built, l, branches, depth + 1);
            }
            if (branches.Count > 0) Error($".if without .endif in {macro.Name}");
        }

        private static List<string> Values(string text, AsmLine line, int from) =>
            CLexer.SplitOutsideBrackets(text, line.Words, from, line.Words.Count, ",")
                .Select(p => text.Substring(line.Words[p.First].Start, line.Words[p.End - 1].End - line.Words[p.First].Start)).ToList();

        private bool Condition(string text, AsmLine line, int from)
        {
            if (from >= line.Words.Count) { Error(".if needs a condition"); return false; }
            string condition = text.Substring(line.Words[from].Start, line.Words[^1].End - line.Words[from].Start);
            return Evaluate(condition, out int value) && value != 0;
        }

        private bool Evaluate(string expression, out int value)
        {
            string text = Substitute(expression, 0);
            if (HgEngineSourceExpression.TryEvaluate(text, Lookup, out value)) return true;
            string unknown = CLexer.Tokenize(text).Where(t => t.Kind == CTokenKind.Identifier)
                .Select(t => t.Text(text)).FirstOrDefault(n => Lookup(n) == null);
            Error(unknown != null ? $"Unknown name {unknown}" : $"Can't read the value {expression}");
            return false;
        }

        // equ is replaced as text, so precedence comes from where it's used.
        private string Substitute(string expression, int depth)
        {
            string resolved = CConditions.ResolveDefined(expression, IsDefined);
            return string.Join(" ", CLexer.Tokenize(resolved).Select(t =>
                t.Kind == CTokenKind.Identifier && depth < MaxDepth && _definitions.TryGetValue(t.Text(resolved), out AsmDefinition d)
                    && d.Kind == AsmDefinitionKind.Equ
                    ? Substitute(_definitionTexts[d.Name], depth + 1) : t.Text(resolved)));
        }

        private bool IsDefined(string name) => _definitions.ContainsKey(name) || _known.ContainsKey(name) || _result.Labels.ContainsKey(name);

        private int? Lookup(string name)
        {
            if (name == ".") return _here;
            if (_known.TryGetValue(name, out int label)) return label;
            if (_result.Labels.TryGetValue(name, out label)) return label;
            if (_definitionValues.TryGetValue(name, out int cached)) return cached;
            if (_definitionTexts.TryGetValue(name, out string expression) && _evaluating.Add(name))
            {
                try
                {
                    if (!HgEngineSourceExpression.TryEvaluate(Substitute(expression, 0), Lookup, out int value)) return null;
                    _definitionValues[name] = value;
                    return value;
                }
                finally { _evaluating.Remove(name); }
            }
            // The first pass only sizes the file, so later labels count as 0 until the second.
            return !_finalPass && IsFileLabel(name) ? 0 : null;
        }

        private bool IsFileLabel(string name)
        {
            _fileLabels ??= _file.Lines.Select(_file.LabelOf).Where(n => n != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return _fileLabels.Contains(name);
        }

        private void Error(string message)
        {
            if (!_finalPass || _origin == null) return;
            int start = _origin.Words.Count > 0 ? _origin.Words[0].Start : _origin.Start;
            int end = _origin.Words.Count > 0 ? _origin.Words[^1].End : _origin.End;
            if (_result.Errors.Any(e => e.Start == start && e.Message == message)) return;
            _result.Errors.Add(new AsmError(start, end, message));
        }
    }
}
