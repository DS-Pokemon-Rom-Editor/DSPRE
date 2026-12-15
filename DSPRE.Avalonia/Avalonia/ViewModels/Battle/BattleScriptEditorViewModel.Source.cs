using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.Graphics;
using DSPRE.HgEngine;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.Battle
{
    // hg-engine animations: cards edit the text in place, and previews use the assembled bytes.
    public sealed partial class BattleScriptEditorViewModel
    {
        private HgEngineAnimSource _source;
        private AsmAssembly _assembly => _source?.Assembly;
        private byte[] _assembledBytes = Array.Empty<byte>();
        private bool _patching;
        private bool _undoingText;
        private readonly UndoHistory<string> _textHistory = new UndoHistory<string>();

        public bool IsSourceCards => IsHgEngineSource && IsAnimation;
        public bool IsSourceText => IsHgEngineSource && !IsAnimation;

        private void LoadSource()
        {
            _assembledBytes = Array.Empty<byte>();
            _textHistory.Reset(_sourceText);
            _lastStep = default;
            _source = null;
            ReadSource(rebuildRows: true);
            RaiseUndo();
            SetupCellPreview();
        }

        private void ReadSource(bool rebuildRows)
        {
            _source = _source == null ? HgEngineAnimSource.Read(_sourceText) : _source.WithText(_sourceText);
            TextErrors = _source.Assembly.Errors.Select(e => new TextError(e.Start, e.End - e.Start, e.Message)).ToList();
            if (_source.Assembly.Errors.Count == 0)
            {
                _assembledBytes = _source.Assembly.Bytes();
                if (rebuildRows) RebuildSourceRows();
                // A count edit reshapes the cards, so rebuild after the field is done.
                else if (!SameShape(BattleAnimScript.Parse(_assembledBytes, _version)))
                {
                    HgEngineAnimSource edited = _source;
                    global::Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (ReferenceEquals(_source, edited)) RebuildSourceRows(); });
                }
            }
            SyncTextFromRows();
            RefreshViewLines();
            RefreshStoryboard();
            OnPropertyChanged(nameof(HasRows));
            OnPropertyChanged(nameof(EntryHeader));
        }

        private bool SameShape(List<WazaSeqCommand> cmds)
        {
            List<WazaSeqCommand> real = cmds.Where(c => !c.OnlyTail).ToList();
            if (real.Count != Rows.Count) return false;
            for (int i = 0; i < real.Count; i++)
                if (!Rows[i].IsShortcut && (Rows[i].OpId != real[i].OpId || Rows[i].Args.Count != real[i].Args.Length)) return false;
            return true;
        }

        private void RebuildSourceRows()
        {
            _rebuildingRows = true;
            try
            {
                Rows.Clear();
                int previousLine = -1;
                foreach (WazaSeqCommand cmd in BattleAnimScript.Parse(_assembledBytes, _version).Where(c => !c.OnlyTail))
                {
                    AddRow(cmd.OpId, cmd.Args, cmd.Raw);
                    ScriptCmdRow row = Rows[^1];
                    if (cmd.Raw) row.Lock();
                    AsmLineWords words = _source.LineOfWord(cmd.WordPos);
                    if (words == null) { row.Lock(); continue; }
                    int line = words.Line;
                    bool first = line != previousLine;
                    row.SourceHeading = first ? _source.HeadingAbove(line, previousLine) : null;
                    previousLine = line;
                    row.SourceLine = line;
                    HgEngineScriptCommands.AnimationMacro macro = _source.MacroOf(line);
                    if (macro == null) { row.Lock(); continue; }
                    if (!macro.IsShortcut)
                    {
                        row.SourceField = i => LabelField(line, macro, i);
                        row.SourceParamName = i => IndexOf(macro.ArgOf, i) is int p and >= 0 ? macro.Parameters[p] : null;
                        row.Rebuild();
                        continue;
                    }
                    if (!first) { row.IsHidden = true; continue; }
                    row.SetShortcut(macro, _source.ArgumentTexts(line).Select(a => _source.ValueOf(a) ?? 0).ToList());
                }
            }
            finally { _rebuildingRows = false; }
        }

        // A jump the list can't name, such as label+4, keeps its text as an extra choice.
        private (BattleAnimSchema.EnumOption[] Options, int Value)? LabelField(int line, HgEngineScriptCommands.AnimationMacro macro, int arg)
        {
            int p = IndexOf(macro.ArgOf, arg);
            if (p < 0 || !macro.IsLabel[p]) return null;
            List<string> args = _source.ArgumentTexts(line);
            string current = p < args.Count ? args[p] : "";
            List<BattleAnimSchema.EnumOption> options = _source.Labels.Select((n, i) => new BattleAnimSchema.EnumOption(n, i)).ToList();
            int index = _source.Labels.ToList().FindIndex(n => n.Equals(current, StringComparison.OrdinalIgnoreCase));
            if (index < 0) { index = options.Count; options.Add(new BattleAnimSchema.EnumOption(current, index)); }
            return (options.ToArray(), index);
        }

        private static int IndexOf(IReadOnlyList<int> list, int value)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == value) return i;
            return -1;
        }

        private void SetSourceText(string text, bool keepRows)
        {
            _patching = keepRows;
            SourceText = text;
            _patching = false;
        }

        // Card line numbers may be stale while the text has errors.
        private bool CardsMatchText()
        {
            if (!HasTextErrors) return true;
            _ = DialogHelper.ShowInfoAsync("Fix the underlined lines in the Script tab first.", "Script has errors");
            return false;
        }

        private void SourceCardEdited(ScriptCmdRow row)
        {
            if (!CardsMatchText() || !_source.HasLine(row.SourceLine)) { ReadSource(rebuildRows: true); return; }
            int line = row.SourceLine;
            HgEngineScriptCommands.AnimationMacro macro = _source.MacroOf(line);

            if (row.EditedIndex < 0)
            {
                HgEngineScriptCommands.AnimationMacro picked = _source.Macros.Values.FirstOrDefault(m => m.OpId == row.OpId);
                if (picked == null) { ReadSource(rebuildRows: true); return; }
                string changed = _source.WithCommand(line, picked);
                // Rebuild after the command picker finishes setting its value.
                global::Avalonia.Threading.Dispatcher.UIThread.Post(() => SetSourceText(changed, keepRows: false));
                return;
            }

            int p = macro == null ? -1 : macro.IsShortcut ? row.EditedIndex : IndexOf(macro.ArgOf, row.EditedIndex);
            List<string> args = _source.ArgumentTexts(line);
            if (p < 0 || p >= args.Count)
            {
                _ = DialogHelper.ShowInfoAsync("The command sets this value. Edit the command in the Script tab.", "Can't change it here");
                ReadSource(rebuildRows: true);
                return;
            }
            int value = row.Args[row.EditedIndex];
            string text = macro.IsLabel[p] ? (value < _source.Labels.Count ? _source.Labels[value] : args[p]) : _source.NameFor(args[p], value);
            SetSourceText(_source.WithArgument(line, p, text), keepRows: true);
        }

        private void AddSourceCommand()
        {
            if (!CardsMatchText()) return;
            string wait = _source.Macros.Values.FirstOrDefault(m => m.OpId == 0)?.Name ?? "wait";
            SetSourceText(_source.WithCommandAdded(wait + " 0"), keepRows: false);
        }

        private void RemoveSourceCommand(ScriptCmdRow row)
        {
            if (!CardsMatchText() || !_source.HasLine(row.SourceLine)) return;
            SetSourceText(_source.WithoutCommand(row.SourceLine), keepRows: false);
        }

        private void MoveSourceCommand(ScriptCmdRow row, int dir)
        {
            if (!CardsMatchText() || !_source.HasLine(row.SourceLine)) return;
            string moved = _source.WithLineMoved(row.SourceLine, dir);
            if (!ReferenceEquals(moved, _source.Text)) SetSourceText(moved, keepRows: false);
        }

        private void SourceStepped()
        {
            if (_sourceText == null || _undoingText) return;
            DateTime at = DateTime.UtcNow;
            _textHistory.Capture(_sourceText, coalesce: (at - _lastStep).TotalMilliseconds < 500);
            _lastStep = at;
            RaiseUndo();
        }

        private void UndoSource(string text)
        {
            if (text == null) return;
            _lastStep = default;
            _undoingText = true;
            SetSourceText(text, keepRows: false);
            _undoingText = false;
            RaiseUndo();
        }

        /// <summary>A shortcut's commands share its first card.</summary>
        public int CardOfCommand(int command)
        {
            if (command < 0 || command >= Rows.Count) return command;
            while (command > 0 && Rows[command].IsHidden) command--;
            return command;
        }

        private string FirstErrorLine()
        {
            if (TextErrors.Count == 0) return null;
            TextError e = TextErrors[0];
            int line = 1 + _sourceText.Take(Math.Min(e.Offset, _sourceText.Length)).Count(c => c == '\n');
            return $"Line {line}: {e.Message}";
        }
    }
}
