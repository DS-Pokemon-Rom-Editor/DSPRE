using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using DSPRE.Avalonia.ViewModels.Text;
using DSPRE.Avalonia.Data;
using DSPRE.Avalonia.Views.Controls;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DSPRE.Avalonia.Views.Text
{
    // Completion, signature help, code lenses and inlay hints from rotom-lsp.
    public partial class ScriptEditorView
    {
        private CodeEditorAssist _assist;
        private InlineTextGenerator _inlineTexts;
        private ScriptEditorViewModel _lspVm;

        private void SetupLspFeatures()
        {
            _inlineTexts = new InlineTextGenerator { Clicked = ShowReferences };
            RotomEditor.TextArea.TextView.ElementGenerators.Add(_inlineTexts);
            _assist = new CodeEditorAssist(RotomEditor, () => VM == null ? null : new RotomAssistSource(VM), ownHover: false);
            DataContextChanged += (_, _) => HookLspViewModel();
            HookLspViewModel();
        }

        private void HookLspViewModel()
        {
            if (_lspVm != null) _lspVm.InlineTextsChanged -= OnInlineTextsChanged;
            _lspVm = VM;
            if (_lspVm != null) _lspVm.InlineTextsChanged += OnInlineTextsChanged;
        }

        // One use opens straight away; more are listed in the Search tab.
        private async void ShowReferences(RotomLspInlineText lens)
        {
            ScriptEditorViewModel vm = VM;
            if (vm == null || lens.Locations == null) return;
            List<ScriptSearchResult> uses = vm.ShowReferences(lens.Line, lens.Locations);
            if (uses.Count != 1) return;
            try
            {
                if (await vm.OpenSearchResultAsync(uses[0])) SelectEditorRange(uses[0].Line, uses[0].Column, uses[0].SelectionLength);
            }
            catch (Exception ex)
            {
                CrashReporter.LogHandled(ex);
                await DialogHelper.ShowErrorAsync("The use couldn't be opened:\n" + ex.Message);
            }
        }

        private void OnInlineTextsChanged(object sender, EventArgs e)
        {
            _inlineTexts.Set(RotomEditor.Document, VM?.InlineTexts);
            RotomEditor.TextArea.TextView.Redraw();
        }

        private void Outline_Tapped(object sender, TappedEventArgs e) => JumpToOutlineEntry();

        private void ScriptNumber_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || VM == null) return;
            e.Handled = true;
            string text = ScriptNumberBox.Text?.Trim().TrimStart('#') ?? "";
            OutlineEntry entry = int.TryParse(text, out int number) ? VM.Outline.FirstOrDefault(o => o.Number == number) : null;
            if (entry == null) { VM.StatusText = $"No script #{text} in this file."; return; }
            OutlineList.SelectedItem = entry;
            JumpToLine(entry.Line);
        }

        private void Outline_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) JumpToOutlineEntry();
        }

        private void JumpToOutlineEntry()
        {
            if (OutlineList.SelectedItem is not OutlineEntry entry) return;
            JumpToLine(entry.Line);
        }

        /// <summary>Scrolls to a script's entry in the open file.</summary>
        public async System.Threading.Tasks.Task JumpToScriptAsync(int number)
        {
            if (VM == null) return;
            int? line = await VM.ResolveScriptEntryLineAsync(number);
            if (line != null) JumpToLine(line.Value);
        }

        private void JumpToLine(int line)
        {
            if (line > RotomEditor.Document.LineCount) return;
            RotomEditor.TextArea.Caret.Line = line;
            RotomEditor.TextArea.Caret.Column = 1;
            RotomEditor.ScrollToLine(line);
            RotomEditor.TextArea.Focus();
        }

        private Task<bool> HandleCompletionShortcutAsync(KeyEventArgs e) => _assist.HandleCompletionShortcutAsync(e);

        private sealed class RotomAssistSource : ICodeAssistSource
        {
            private readonly ScriptEditorViewModel _vm;
            public RotomAssistSource(ScriptEditorViewModel vm) => _vm = vm;

            public async Task<IReadOnlyList<CodeCompletion>> CompletionAsync(int line, int column) =>
                (await _vm.CompletionAsync(line, column)).Select(c => new CodeCompletion(c.Label, c.InsertText, c.Detail, c.Documentation)).ToList();

            public async Task<CodeSignature> SignatureAsync(int line, int column) =>
                await _vm.SignatureHelpAsync(line, column) is RotomLspSignature s
                    ? new CodeSignature(s.Label, s.Documentation, s.ActiveStart, s.ActiveEnd) : null;

            public Task<string> HoverAsync(int line, int column) => _vm.HoverAsync(line, column);
        }


        /// <summary>Draws code lens titles at line ends and inlay hints inside lines, taking no document space.</summary>
        private sealed class InlineTextGenerator : VisualLineElementGenerator
        {
            private List<(int Offset, string Text, RotomLspInlineText Source)> _items = new();

            public Action<RotomLspInlineText> Clicked { get; set; }

            public void Set(TextDocument document, IReadOnlyList<RotomLspInlineText> texts)
            {
                List<(int, string, RotomLspInlineText)> items = new List<(int, string, RotomLspInlineText)>();
                if (document != null && texts != null)
                {
                    foreach (RotomLspInlineText t in texts)
                    {
                        if (t.Line < 1 || t.Line > document.LineCount) continue;
                        DocumentLine line = document.GetLineByNumber(t.Line);
                        int offset = t.Column < 0 ? line.EndOffset : Math.Min(line.Offset + t.Column - 1, line.EndOffset);
                        items.Add((offset, t.Column < 0 ? "   " + t.Text : t.Text, t));
                    }
                }
                _items = items.OrderBy(i => i.Item1).ToList();
            }

            public override int GetFirstInterestedOffset(int startOffset)
            {
                int end = CurrentContext.VisualLine.LastDocumentLine.EndOffset;
                foreach ((int offset, string _, RotomLspInlineText _) in _items)
                    if (offset >= startOffset && offset <= end) return offset;
                return -1;
            }

            public override VisualLineElement ConstructElement(int offset)
            {
                List<(int Offset, string Text, RotomLspInlineText Source)> here = _items.Where(i => i.Offset == offset).ToList();
                string text = string.Concat(here.Select(i => i.Text));
                if (text.Length == 0) return null;
                RotomLspInlineText uses = here.Select(i => i.Source).FirstOrDefault(s => s.Locations?.Count > 0);
                return uses != null ? new ReferencesElement(text, () => Clicked?.Invoke(uses)) : new HintElement(text);
            }
        }

        // A reference count reads as a link and lists the uses when clicked.
        private sealed class ReferencesElement : FormattedTextElement
        {
            private static readonly IBrush Hint = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80));
            private readonly Action _click;
            public ReferencesElement(string text, Action click) : base(text, 0) { _click = click; }

            public override global::Avalonia.Media.TextFormatting.TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
            {
                TextRunProperties?.SetForegroundBrush(Hint);
                TextRunProperties?.SetTextDecorations(TextDecorations.Underline);
                return base.CreateTextRun(startVisualColumn, context);
            }

            protected override void OnQueryCursor(global::Avalonia.Input.PointerEventArgs e)
            {
                if (e.Source is global::Avalonia.Input.InputElement element) element.Cursor = new global::Avalonia.Input.Cursor(global::Avalonia.Input.StandardCursorType.Hand);
                e.Handled = true;
            }

            protected override void OnPointerPressed(global::Avalonia.Input.PointerPressedEventArgs e)
            {
                if (e.Handled) return;
                _click();
                e.Handled = true;
            }
        }

        // The line assigns text properties only after ConstructElement returns, so the colour is set here.
        private sealed class HintElement : FormattedTextElement
        {
            private static readonly IBrush Hint = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80));
            public HintElement(string text) : base(text, 0) { }

            public override global::Avalonia.Media.TextFormatting.TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
            {
                TextRunProperties?.SetForegroundBrush(Hint);
                return base.CreateTextRun(startVisualColumn, context);
            }
        }
    }
}
