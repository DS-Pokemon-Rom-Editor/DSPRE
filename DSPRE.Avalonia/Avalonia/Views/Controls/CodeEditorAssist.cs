using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using System.Threading.Tasks;
using DSPRE.Avalonia.Data;

namespace DSPRE.Avalonia.Views.Controls
{
    /// <summary>Completion, parameter hints and hover tips for a <see cref="CodeEditor"/>.</summary>
    public sealed class CodeEditorAssist
    {
        private readonly TextEditor _editor;
        private readonly Func<ICodeAssistSource> _source;
        private CompletionWindow _completion;
        private OverloadInsightWindow _signature;
        private int _hoverRequestId;

        public IReadOnlyList<char> SignatureTriggers { get; init; } = new[] { '(', ',', ' ' };
        public IReadOnlyList<char> CompletionTriggers { get; init; } = new[] { ' ', '.', '>' };

        /// <param name="ownHover">False when the view runs hover itself.</param>
        public CodeEditorAssist(TextEditor editor, Func<ICodeAssistSource> source, bool ownHover)
        {
            _editor = editor;
            _source = source;
            _editor.TextArea.TextEntered += OnTextEntered;
            // AvaloniaEdit 12 doesn't pass keys to an open list: Enter and Tab would type, not accept.
            _editor.TextArea.AddHandler(InputElement.KeyDownEvent, OnListKey, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
            if (!ownHover) return;
            _editor.PointerHover += async (_, e) =>
            {
                if (e is PointerEventArgs pointer && TryGetPosition(pointer, out int line, out int column)) await ShowHoverAsync(line, column);
            };
            _editor.PointerHoverStopped += (_, _) => CloseHover();
            _editor.PointerExited += (_, _) => CloseHover();
        }

        private void OnListKey(object sender, KeyEventArgs e)
        {
            if (_completion == null || e.KeyModifiers != KeyModifiers.None) return;
            switch (e.Key)
            {
                case Key.Escape:
                    _completion.Close();
                    e.Handled = true;
                    break;
                case Key.Enter: case Key.Tab: case Key.Up: case Key.Down: case Key.PageUp: case Key.PageDown:
                    _completion.CompletionList.HandleKey(e);
                    break;
            }
        }

        private async void OnTextEntered(object sender, TextInputEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text) || _source() == null || _editor.IsReadOnly) return;
            char typed = e.Text[^1];
            if (Contains(SignatureTriggers, typed)) await ShowSignatureAsync();
            // Enter would swap a typed number for a name that contains it.
            if (char.IsDigit(typed) && WordStartsAtCaret())
            {
                _completion?.Close();
                return;
            }
            if (_completion == null && (Contains(CompletionTriggers, typed) || (IsWordChar(typed) && WordStartsAtCaret())))
                await ShowCompletionAsync();
        }

        private static bool Contains(IReadOnlyList<char> list, char c)
        {
            foreach (char x in list) if (x == c) return true;
            return false;
        }

        private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

        private bool WordStartsAtCaret()
        {
            int offset = _editor.CaretOffset;
            return offset < 2 || !IsWordChar(_editor.Document.GetCharAt(offset - 2));
        }

        private int WordStart()
        {
            int offset = _editor.CaretOffset;
            while (offset > 0 && IsWordChar(_editor.Document.GetCharAt(offset - 1))) offset--;
            return offset;
        }

        public async Task ShowCompletionAsync()
        {
            ICodeAssistSource source = _source();
            if (source == null) return;
            Caret caret = _editor.TextArea.Caret;
            IReadOnlyList<CodeCompletion> items = await source.CompletionAsync(caret.Line, caret.Column);
            if (items == null || items.Count == 0 || _completion != null) return;

            int start = WordStart();
            _completion = new CompletionWindow(_editor.TextArea) { StartOffset = start };
            foreach (CodeCompletion item in items) _completion.CompletionList.CompletionData.Add(new CompletionItem(item));
            _completion.Closed += (_, _) => _completion = null;
            _completion.Show();
            if (_editor.CaretOffset > start) _completion.CompletionList.SelectItem(_editor.Document.GetText(start, _editor.CaretOffset - start));
        }

        public async Task ShowSignatureAsync()
        {
            ICodeAssistSource source = _source();
            if (source == null) return;
            Caret caret = _editor.TextArea.Caret;
            CodeSignature signature = await source.SignatureAsync(caret.Line, caret.Column);
            if (signature == null)
            {
                _signature?.Close();
                return;
            }
            if (_signature == null)
            {
                _signature = new AboveLineInsightWindow(_editor.TextArea);
                _signature.Closed += (_, _) => _signature = null;
                _signature.Provider = new SingleSignature(signature);
                _signature.Show();
            }
            else
            {
                _signature.Provider = new SingleSignature(signature);
            }
        }

        public async Task<bool> HandleCompletionShortcutAsync(KeyEventArgs e)
        {
            if (e.Key != Key.Space || (e.KeyModifiers & KeyModifiers.Control) == 0 || _source() == null) return false;
            e.Handled = true;
            await ShowCompletionAsync();
            return true;
        }

        public bool TryGetPosition(PointerEventArgs e, out int line, out int column)
        {
            line = 0;
            column = 0;

            TextDocument document = _editor.Document;
            TextView textView = _editor.TextArea?.TextView;
            if (document == null || textView == null) return false;

            try
            {
                Point point = e.GetPosition(textView) + new Vector(_editor.HorizontalOffset, _editor.VerticalOffset);
                TextViewPosition? position = textView.GetPositionFloor(point);
                if (position == null) return false;

                line = Math.Max(1, Math.Min(position.Value.Line, document.LineCount));
                DocumentLine documentLine = document.GetLineByNumber(line);
                column = Math.Max(1, Math.Min(position.Value.Column, documentLine.Length + 1));
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.WarnOnce("CodeEditorAssist.TryGetPosition", ex);
                return false;
            }
        }

        public async Task ShowHoverAsync(int line, int column)
        {
            int requestId = ++_hoverRequestId;
            ICodeAssistSource source = _source();
            string text = source == null ? null : await source.HoverAsync(line, column);
            if (requestId != _hoverRequestId) return;

            if (string.IsNullOrWhiteSpace(text))
            {
                CloseHover();
                return;
            }

            ToolTip.SetTip(_editor, HoverContent(text));
            ToolTip.SetIsOpen(_editor, true);
        }

        public void CloseHover()
        {
            _hoverRequestId++;
            ToolTip.SetIsOpen(_editor, false);
        }

        public static Control HoverContent(string markdown)
        {
            StackPanel panel = new StackPanel
            {
                MaxWidth = 520,
                Spacing = 4
            };

            // rotom-lsp fences can follow "> " and run past 3 ticks. Only a run at least as long closes it.
            int fenceLength = 0;
            bool fenceQuoted = false;
            StringBuilder code = new StringBuilder();

            foreach (string rawLine in (markdown ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                string line = rawLine.TrimEnd('\r');
                bool quoted = line.StartsWith(">", StringComparison.Ordinal) && (fenceLength == 0 || fenceQuoted);
                string body = !quoted ? line : line.StartsWith("> ", StringComparison.Ordinal) ? line.Substring(2) : line.Substring(1);
                int ticks = 0;
                while (ticks < body.Length && body[ticks] == '`') ticks++;

                if (fenceLength > 0)
                {
                    if (ticks >= fenceLength && body.TrimEnd().Length == ticks)
                    {
                        panel.Children.Add(CodeBlock(code));
                        code.Clear();
                        fenceLength = 0;
                    }
                    else
                    {
                        code.Append(body).Append('\n');
                    }
                    continue;
                }

                if (ticks >= 3)
                {
                    fenceLength = ticks;
                    fenceQuoted = quoted;
                    continue;
                }

                panel.Children.Add(line.Length == 0 ? new Border { Height = 2 } : MarkdownLine(line));
            }

            if (code.Length > 0) panel.Children.Add(CodeBlock(code));
            return panel;
        }

        private static TextBlock MarkdownLine(string line)
        {
            TextBlock textBlock = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 500
            };

            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                textBlock.FontWeight = FontWeight.Bold;
                textBlock.FontSize = 14;
                AddMarkdownInlines(textBlock, line.Substring(2));
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                textBlock.FontWeight = FontWeight.Bold;
                AddMarkdownInlines(textBlock, line.Substring(3));
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                textBlock.Inlines.Add(new Run("• "));
                AddMarkdownInlines(textBlock, line.Substring(2));
            }
            else if (line.StartsWith("> ", StringComparison.Ordinal))
            {
                textBlock.FontStyle = FontStyle.Italic;
                textBlock.Foreground = new SolidColorBrush(Color.FromRgb(130, 130, 130));
                AddMarkdownInlines(textBlock, line.Substring(2));
            }
            else
            {
                AddMarkdownInlines(textBlock, line);
            }
            return textBlock;
        }

        private static SelectableTextBlock CodeBlock(StringBuilder code) => new SelectableTextBlock
        {
            Text = code.ToString().TrimEnd('\n'),
            FontFamily = DSPRE.Avalonia.Data.UiFonts.Code,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)),
            Padding = new Thickness(6, 4),
            MaxWidth = 500
        };

        private static void AddMarkdownInlines(TextBlock textBlock, string text)
        {
            for (int i = 0; i < text.Length;)
            {
                if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*')
                {
                    int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (end > i)
                    {
                        Bold bold = new Bold();
                        bold.Inlines.Add(new Run(text.Substring(i + 2, end - i - 2)));
                        textBlock.Inlines.Add(bold);
                        i = end + 2;
                        continue;
                    }
                }

                if (text[i] == '`')
                {
                    int end = text.IndexOf('`', i + 1);
                    if (end > i)
                    {
                        textBlock.Inlines.Add(new Run(text.Substring(i + 1, end - i - 1))
                        {
                            FontFamily = DSPRE.Avalonia.Data.UiFonts.Code
                        });
                        i = end + 1;
                        continue;
                    }
                }

                // An unmatched marker is plain text, or the search below would find it at i forever.
                int markerLength = text[i] == '`' ? 1 : i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*' ? 2 : 0;
                if (markerLength > 0)
                {
                    textBlock.Inlines.Add(new Run(text.Substring(i, markerLength)));
                    i += markerLength;
                    continue;
                }

                int nextBold = text.IndexOf("**", i, StringComparison.Ordinal);
                int nextCode = text.IndexOf('`', i);
                int next = nextBold < 0 ? nextCode : nextCode < 0 ? nextBold : Math.Min(nextBold, nextCode);
                if (next < 0) next = text.Length;
                textBlock.Inlines.Add(new Run(text.Substring(i, next - i)));
                i = next;
            }
        }

        private sealed class CompletionItem : ICompletionData
        {
            private readonly CodeCompletion _item;
            public CompletionItem(CodeCompletion item) => _item = item;
            public IImage Image => null;
            public string Text => _item.Label;
            public object Content => _item.Label;
            public object Description => string.IsNullOrWhiteSpace(_item.Documentation) ? _item.Detail : (_item.Detail + "\n" + _item.Documentation).Trim();
            public double Priority => 0;

            public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
                => textArea.Document.Replace(completionSegment, _item.InsertText);
        }

        // Above the caret line so the completion list below doesn't hide it.
        private sealed class AboveLineInsightWindow : OverloadInsightWindow
        {
            private bool _adjusting;

            private readonly int _line;

            public AboveLineInsightWindow(TextArea textArea) : base(textArea)
            {
                PlacementGravity = global::Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.TopRight;
                _line = textArea.Caret.Line;
                textArea.Caret.PositionChanged += CloseOffLine;
                Closed += (_, _) => textArea.Caret.PositionChanged -= CloseOffLine;
            }

            private void CloseOffLine(object sender, EventArgs e)
            {
                if (TextArea.Caret.Line != _line) Close();
            }

            // The base places it at the bottom of the caret line on every caret move.
            protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
            {
                base.OnPropertyChanged(change);
                if (change.Property != VerticalOffsetProperty || _adjusting) return;
                _adjusting = true;
                VerticalOffset = (double)change.NewValue - TextArea.TextView.DefaultLineHeight;
                _adjusting = false;
            }
        }

        private sealed class SingleSignature : IOverloadProvider
        {
            public SingleSignature(CodeSignature signature)
            {
                CurrentHeader = Header(signature);
                CurrentContent = signature.Documentation;
            }

            private static object Header(CodeSignature signature)
            {
                string label = signature.Label ?? "";
                int start = signature.ActiveStart, end = signature.ActiveEnd;
                if (start < 0 || end <= start || end > label.Length) return label;
                TextBlock block = new TextBlock();
                block.Inlines.Add(new Run(label[..start]));
                block.Inlines.Add(new Run(label[start..end]) { FontWeight = FontWeight.Bold });
                block.Inlines.Add(new Run(label[end..]));
                return block;
            }
            public int SelectedIndex { get => 0; set { } }
            public int Count => 1;
            public string CurrentIndexText => null;
            public object CurrentHeader { get; }
            public object CurrentContent { get; }
            public event PropertyChangedEventHandler PropertyChanged { add { } remove { } }
        }
    }
}
