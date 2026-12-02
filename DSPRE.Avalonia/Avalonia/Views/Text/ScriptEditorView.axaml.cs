using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.Search;
using AvaloniaEdit.TextMate;
using DSPRE.Avalonia.Gl;
using DSPRE.Avalonia.ViewModels;
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TextMateSharp.Grammars;
using static MKDS_Course_Editor.NSBTP.NSBTP.NSBTP_File;

namespace DSPRE.Avalonia.Views.Text
{
    public partial class ScriptEditorView : UserControl
    {
        private ScriptEditorViewModel VM => DataContext as ScriptEditorViewModel;
        private RegistryOptions _registryOptions;
        private AvaloniaEdit.TextMate.TextMate.Installation _textMate;
        private SearchPanel _fileSearchPanel;
        private CtrlHoverUnderlineColorizer _ctrlHoverUnderline;
        private bool _setupDone;
        // SetGrammarFile throws when called twice and every ROM load reapplies the grammar, so later loads
        // switch by scope name.
        private bool _rotomGrammarLoaded;
        private bool _syncing;
        private int _hoverRequestId;
        private bool _hasLastPointerTextPosition;
        private int _lastPointerLine;
        private int _lastPointerColumn;

        public ScriptEditorView()
        {
            InitializeComponent();

            string[] preferredEditorFonts = OperatingSystem.IsWindows()
                ? new[] { "Cascadia Mono", "Consolas", "Noto Sans Mono", "DejaVu Sans Mono", "Liberation Mono" }
                : OperatingSystem.IsMacOS()
                    ? new[] { "SF Mono", "Menlo", "Monaco", "Noto Sans Mono", "DejaVu Sans Mono" }
                    : new[] { "Noto Sans Mono", "DejaVu Sans Mono", "Liberation Mono" };
            FontFamily editorFont = null;
            foreach (string preferredFont in preferredEditorFonts)
            {
                foreach (FontFamily installedFont in FontManager.Current.SystemFonts)
                {
                    if (!string.Equals(installedFont.Name, preferredFont, StringComparison.OrdinalIgnoreCase)) continue;
                    editorFont = installedFont;
                    break;
                }
                if (editorFont != null) break;
            }
            if (editorFont != null) RotomEditor.FontFamily = editorFont;

            for (int i = 0; i < RotomEditor.TextArea.LeftMargins.Count; i++)
            {
                if (RotomEditor.TextArea.LeftMargins[i] is not LineNumberMargin) continue;
                CachedLineNumberMargin lineNumbers = new CachedLineNumberMargin();
                lineNumbers.SetValue(TextBlock.FontFamilyProperty, RotomEditor.FontFamily);
                lineNumbers.SetValue(TextBlock.FontSizeProperty, RotomEditor.FontSize);
                lineNumbers.SetValue(TextBlock.ForegroundProperty, RotomEditor.LineNumbersForeground);
                RotomEditor.TextArea.LeftMargins[i] = lineNumbers;
                break;
            }

            RotomEditor.Options.ConvertTabsToSpaces = false;
            RotomEditor.Options.IndentationSize = 4;
            SearchControls.AddHandler(KeyDownEvent, ProjectSearch_KeyDown, RoutingStrategies.Tunnel);
            _fileSearchPanel = SearchPanel.Install(RotomEditor);
            _fileSearchPanel.TemplateApplied += (_, _) =>
                global::Avalonia.Threading.Dispatcher.UIThread.Post(WireSearchButtons, global::Avalonia.Threading.DispatcherPriority.Loaded);

            _registryOptions = new RegistryOptions(ThemeName.OneDark);
            _textMate = RotomEditor.InstallTextMate(_registryOptions);
            _textMate.AppliedTheme += (_, applied) => ApplyEditorColours(RotomEditor, applied);
            _ctrlHoverUnderline = new CtrlHoverUnderlineColorizer();
            RotomEditor.TextArea.TextView.LineTransformers.Add(_ctrlHoverUnderline);
            ApplyTheme();
            ApplyGrammar();
            SetupLspFeatures();

            RotomEditor.TextChanged += (_, _) =>
            {
                if (!_syncing && VM != null) VM.NotifyEditorDocumentChanged();
            };
            RotomEditor.KeyDown += RotomEditor_KeyDown;
            RotomEditor.KeyUp += RotomEditor_KeyUp;
            RotomEditor.PointerMoved += RotomEditor_PointerMoved;
            RotomEditor.PointerHover += RotomEditor_PointerHover;
            RotomEditor.PointerHoverStopped += (_, _) =>
            {
                CloseHoverTip();
                ClearCtrlHoverUnderline();
            };
            RotomEditor.PointerExited += (_, _) =>
            {
                _hasLastPointerTextPosition = false;
                CloseHoverTip();
                ClearCtrlHoverUnderline();
            };
            AddHandler(InputElement.KeyDownEvent, ScriptEditor_KeyDown, RoutingStrategies.Tunnel, true);
            RotomEditor.AddHandler(InputElement.PointerPressedEvent, RotomEditor_PointerPressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);

            Loaded += OnLoadedSetup;
        }

        public ScriptEditorView(ScriptEditorViewModel vm) : this()
        {
            DataContext = vm;
        }

        private async void OnLoadedSetup(object sender, RoutedEventArgs e)
        {
            // TabControl detaches and reattaches non-selected content, raising Loaded on every tab
            // visit. Only the first attachment should bootstrap the editor; ROM loads explicitly call
            // EnsureSetupAsync(owner) below and still refresh its data even after this flag is set.
            if (!_setupDone) await EnsureSetupAsync();
        }

        /// <summary>Sets up the view model; see <see cref="MapsWorkspaceView"/>.</summary>
        /// <param name="ownerOverride">The owning window, for a tab not yet in the visual tree.</param>
        public async Task EnsureSetupAsync(Window ownerOverride = null)
        {
            if (Design.IsDesignMode) return;
            ScriptEditorViewModel vm = VM;
            if (vm == null || !AvaloniaEditorLauncher.IsRomLoaded) return;
            Window owner = ownerOverride ?? TopLevel.GetTopLevel(this) as Window;
            if (owner == null) return;

            if (!_setupDone)
            {
                _setupDone = true;
                // Clean up on the owning window's Closed; DetachedFromVisualTree fires on every tab switch.
                owner.Closed += (_, _) =>
                {
                    RotomEditor.TextArea.TextView.LineTransformers.Remove(_ctrlHoverUnderline);
                    VM?.DetachEditorDocument(RotomEditor.Document);
                    VM?.ShutdownLsp();
                    VM?.Detach();
                    _textMate?.Dispose();
                    if (Application.Current != null) Application.Current.ActualThemeVariantChanged -= OnAppThemeChanged;
                };
                vm.PropertyChanged += OnVmPropertyChanged;
                if (Application.Current != null) Application.Current.ActualThemeVariantChanged += OnAppThemeChanged;
            }
            vm.AttachEditorDocument(RotomEditor.Document);
            ApplyTheme();
            await vm.SetupAsync(owner);
            PushToEditor(vm.ScriptText);
            UpdateReadOnly();
            ApplyGrammar();

            // "Go to script" opens on a script entry, not just its file. The document symbols
            // only exist once the language service has the file open, so this comes after setup.
            if (vm.InitialScriptNumber > 0)
            {
                int? line = await vm.ResolveScriptEntryLineAsync(vm.InitialScriptNumber);
                if (line != null) JumpToLine(line.Value);
            }
            else if (vm.InitialRange.Line > 0) SelectEditorRange(vm.InitialRange.Line, vm.InitialRange.Column, vm.InitialRange.Length);
        }

        private void OnVmPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(ScriptEditorViewModel.ScriptText):
                    PushToEditor(VM.ScriptText);
                    break;
                case nameof(ScriptEditorViewModel.IsReadOnly):
                case nameof(ScriptEditorViewModel.IsBusy):
                case nameof(ScriptEditorViewModel.IsEditable):
                    UpdateReadOnly();
                    break;
                case nameof(ScriptEditorViewModel.SelectedScriptPath):
                    ApplyGrammar();
                    break;
                case nameof(ScriptEditorViewModel.SelectedEditorThemeName):
                    ApplyTheme();
                    break;
            }
        }

        private void PushToEditor(string text)
        {
            text ??= "";
            if (RotomEditor.Text == text) return;
            _syncing = true;
            RotomEditor.Text = text;
            _syncing = false;
        }

        private void UpdateReadOnly()
        {
            ScriptEditorViewModel vm = VM;
            RotomEditor.IsReadOnly = vm == null || !vm.IsEditable;
        }

        private void ApplyGrammar()
        {
            if (_textMate == null) return;

            try
            {
                string path = VM?.SelectedScriptPath;
                if (path != null && Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
                {
                    string scope = _registryOptions.GetScopeByExtension(".json") ?? "source.json";
                    _textMate.SetGrammar(scope);
                    return;
                }

                if (_rotomGrammarLoaded)
                {
                    _textMate.SetGrammar("source.rotom");
                    return;
                }
                string grammarPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Avalonia", "TextMate", "rotom.tmLanguage.json");
                if (!System.IO.File.Exists(grammarPath))
                    grammarPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rotom.tmLanguage.json");
                if (System.IO.File.Exists(grammarPath))
                {
                    _textMate.SetGrammarFile(grammarPath);
                    _rotomGrammarLoaded = true;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("Couldn't apply Rotom TextMate grammar: " + ex.Message);
            }
        }

        private void ApplyTheme()
        {
            if (_textMate == null || _registryOptions == null) return;

            try
            {
                TextMateSharp.Themes.IRawTheme textMateTheme = LoadTheme(VM?.SelectedEditorThemeName ?? "MatchDspre");
                if (textMateTheme != null)
                    _textMate.SetTheme(textMateTheme);
            }
            catch (Exception ex)
            {
                AppLogger.Error("Couldn't apply Rotom editor theme: " + ex.Message);
            }
        }

        private async void Save_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.SaveAsync() ?? Task.CompletedTask, "The script file wasn't saved.", ErrorTitle);
        private async void Import_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ImportAsync() ?? Task.CompletedTask, "The script file wasn't imported.", ErrorTitle);
        private async void Export_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ExportAsync() ?? Task.CompletedTask, "The script file wasn't exported.", ErrorTitle);
        private void Add_Click(object sender, RoutedEventArgs e) => VM?.AddScriptFile();

        private async void RemoveLast_Click(object sender, RoutedEventArgs e) { if (VM != null) await VM.RemoveLastScriptFileAsync(); }

        private void WireSearchButtons()
        {
            foreach (Button button in global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(_fileSearchPanel).OfType<Button>())
            {
                Action run = button.Command == SearchCommands.FindNext ? () => _fileSearchPanel.FindNext()
                    : button.Command == SearchCommands.FindPrevious ? _fileSearchPanel.FindPrevious
                    : button.Command == SearchCommands.CloseSearchPanel ? _fileSearchPanel.Close
                    : null;
                if (run == null) continue;
                button.Command = null;
                button.Click += (_, _) => run();
            }
        }

        private void Find_Click(object sender, RoutedEventArgs e)
        {
            RotomEditor.Focus();
            _fileSearchPanel?.Open();
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => _fileSearchPanel?.Reactivate(), global::Avalonia.Threading.DispatcherPriority.Input);
        }

        private void OnAppThemeChanged(object sender, EventArgs e) => ApplyTheme();

        private void ProjectSearch_Click(object sender, RoutedEventArgs e) => VM?.SearchProject();

        private void ProjectSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            if (VM?.CanSearchProject == true) VM.SearchProject();
        }

        private void ProjectSearchResult_DoubleTapped(object sender, TappedEventArgs e) => OpenSelectedSearchResult();

        private void ProjectSearchResult_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) OpenSelectedSearchResult();
        }

        private void Diagnostic_DoubleTapped(object sender, TappedEventArgs e) => OpenSelectedDiagnostic();

        private void Diagnostic_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) OpenSelectedDiagnostic();
        }

        private void ClearDiagnostics_Click(object sender, RoutedEventArgs e) => VM?.ClearDiagnostics();

        private async void ScriptEditor_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.S || (e.KeyModifiers & KeyModifiers.Control) == 0) return;

            e.Handled = true;
            await DialogHelper.GuardAsync(() => VM?.SaveAsync() ?? Task.CompletedTask, "The script file wasn't saved.", ErrorTitle);
        }

        private async void RotomEditor_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
            {
                UpdateCtrlHoverUnderline();
                return;
            }

            if (e.Key == Key.F12)
            {
                e.Handled = true;
                await GoToDefinitionAtCaretAsync();
                return;
            }

            await HandleCompletionShortcutAsync(e);
        }

        private void RotomEditor_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
                ClearCtrlHoverUnderline();
        }

        private void RotomEditor_PointerMoved(object sender, PointerEventArgs e)
        {
            if (TryGetEditorPosition(e, out int line, out int column))
            {
                _hasLastPointerTextPosition = true;
                _lastPointerLine = line;
                _lastPointerColumn = column;
            }
            else
            {
                _hasLastPointerTextPosition = false;
            }

            if ((e.KeyModifiers & KeyModifiers.Control) == 0)
            {
                ClearCtrlHoverUnderline();
                return;
            }

            UpdateCtrlHoverUnderline(e);
        }

        private async void RotomEditor_PointerPressed(object sender, PointerPressedEventArgs e)
        {
            if ((e.KeyModifiers & KeyModifiers.Control) == 0) return;
            if (!e.GetCurrentPoint(RotomEditor).Properties.IsLeftButtonPressed) return;
            if (!TryGetEditorPosition(e, out int line, out int column)) return;

            e.Handled = true;
            CloseHoverTip();
            await GoToDefinitionAtAsync(line, column);
        }

        private async void RotomEditor_PointerHover(object sender, EventArgs e)
        {
            if (e is not PointerEventArgs pointerEvent) return;
            if (!TryGetEditorPosition(pointerEvent, out int line, out int column)) return;
            _hasLastPointerTextPosition = true;
            _lastPointerLine = line;
            _lastPointerColumn = column;
            if ((pointerEvent.KeyModifiers & KeyModifiers.Control) != 0)
                UpdateCtrlHoverUnderline(pointerEvent);

            int requestId = ++_hoverRequestId;
            string text = await (VM?.HoverAsync(line, column) ?? Task.FromResult<string>(null));
            if (requestId != _hoverRequestId) return;

            if (string.IsNullOrWhiteSpace(text))
            {
                CloseHoverTip();
                return;
            }

            ToolTip.SetTip(RotomEditor, BuildHoverContent(text));
            ToolTip.SetIsOpen(RotomEditor, true);
        }

        private Control BuildHoverContent(string markdown)
        {
            StackPanel panel = new StackPanel
            {
                MaxWidth = 520,
                Spacing = 4
            };

            // rotom-lsp quotes message previews, so a fence can follow "> ", and it lengthens the fence when the message
            // contains ```. Only a run at least as long closes the block.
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
                        panel.Children.Add(new SelectableTextBlock
                        {
                            Text = code.ToString().TrimEnd('\n'),
                            FontFamily = DSPRE.Avalonia.Data.UiFonts.Code,
                            FontSize = 12,
                            TextWrapping = TextWrapping.Wrap,
                            Background = new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)),
                            Padding = new Thickness(6, 4),
                            MaxWidth = 500
                        });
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

                if (line.Length == 0)
                {
                    panel.Children.Add(new Border { Height = 2 });
                    continue;
                }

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

                panel.Children.Add(textBlock);
            }

            if (code.Length > 0)
            {
                panel.Children.Add(new SelectableTextBlock
                {
                    Text = code.ToString().TrimEnd('\n'),
                    FontFamily = DSPRE.Avalonia.Data.UiFonts.Code,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Background = new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)),
                    Padding = new Thickness(6, 4),
                    MaxWidth = 500
                });
            }

            return panel;
        }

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

                // An unmatched marker is plain text. The search below would find it again at i and never move on.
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

        private async Task GoToDefinitionAtCaretAsync()
        {
            TextDocument document = RotomEditor.Document;
            if (document == null) return;

            TextLocation location = document.GetLocation(RotomEditor.CaretOffset);
            await GoToDefinitionAtAsync(location.Line, location.Column);
        }

        private async Task GoToDefinitionAtAsync(int line, int column)
        {
            ScriptEditorViewModel vm = VM;
            if (vm == null) return;

            ScriptNavigationTarget target = await vm.GoToDefinitionAsync(line, column);
            if (target == null) return;

            SelectEditorRange(target.Line, target.Column, target.SelectionLength);
        }

        private bool TryGetEditorPosition(PointerEventArgs e, out int line, out int column)
        {
            line = 0;
            column = 0;

            TextDocument document = RotomEditor.Document;
            TextView textView = RotomEditor.TextArea?.TextView;
            if (document == null || textView == null) return false;

            try
            {
                Point point = e.GetPosition(textView) + new Vector(RotomEditor.HorizontalOffset, RotomEditor.VerticalOffset);
                TextViewPosition? position = textView.GetPositionFloor(point);
                if (position == null) return false;

                line = Math.Max(1, Math.Min(position.Value.Line, document.LineCount));
                DocumentLine documentLine = document.GetLineByNumber(line);
                column = Math.Max(1, Math.Min(position.Value.Column, documentLine.Length + 1));
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.WarnOnce("ScriptEditorView.TryGetEditorPosition", ex);
                return false;
            }
        }

        private void CloseHoverTip()
        {
            _hoverRequestId++;
            ToolTip.SetIsOpen(RotomEditor, false);
        }

        private void UpdateCtrlHoverUnderline(PointerEventArgs e = null)
        {
            int line;
            int column;
            if (e != null)
            {
                if (!TryGetEditorPosition(e, out line, out column))
                {
                    ClearCtrlHoverUnderline();
                    return;
                }
            }
            else if (_hasLastPointerTextPosition)
            {
                line = _lastPointerLine;
                column = _lastPointerColumn;
            }
            else
            {
                ClearCtrlHoverUnderline();
                return;
            }

            if (!TryGetWordRange(line, column, out int startOffset, out int endOffset))
            {
                ClearCtrlHoverUnderline();
                return;
            }

            if (_ctrlHoverUnderline.SetRange(startOffset, endOffset))
                RotomEditor.TextArea.TextView.Redraw();
        }

        private void ClearCtrlHoverUnderline()
        {
            if (_ctrlHoverUnderline.Clear())
                RotomEditor.TextArea.TextView.Redraw();
        }

        private bool TryGetWordRange(int line, int column, out int startOffset, out int endOffset)
        {
            startOffset = 0;
            endOffset = 0;

            TextDocument document = RotomEditor.Document;
            if (document == null || line < 1 || line > document.LineCount) return false;

            DocumentLine documentLine = document.GetLineByNumber(line);
            int offset = document.GetOffset(line, Math.Max(1, Math.Min(column, documentLine.Length + 1)));
            int lineStart = documentLine.Offset;
            int lineEnd = documentLine.EndOffset;
            string text = RotomEditor.Text ?? "";
            if (text.Length == 0 || offset < 0) return false;

            if (offset >= lineEnd && offset > lineStart) offset--;
            if (offset >= text.Length) offset = text.Length - 1;
            if (offset > lineStart && offset < lineEnd && !IsIdentifierChar(text[offset]) && IsIdentifierChar(text[offset - 1]))
                offset--;
            if (offset < lineStart || offset >= lineEnd || !IsIdentifierChar(text[offset])) return false;

            int start = offset;
            while (start > lineStart && IsIdentifierChar(text[start - 1])) start--;

            int end = offset + 1;
            while (end < lineEnd && IsIdentifierChar(text[end])) end++;

            startOffset = start;
            endOffset = end;
            return endOffset > startOffset;
        }

        private static bool IsIdentifierChar(char c)
            => char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '’' || c == '?';

        private sealed class CtrlHoverUnderlineColorizer : DocumentColorizingTransformer
        {
            private int _startOffset = -1;
            private int _endOffset = -1;

            public bool SetRange(int startOffset, int endOffset)
            {
                if (_startOffset == startOffset && _endOffset == endOffset) return false;
                _startOffset = startOffset;
                _endOffset = endOffset;
                return true;
            }

            public bool Clear()
            {
                if (_startOffset < 0 && _endOffset < 0) return false;
                _startOffset = -1;
                _endOffset = -1;
                return true;
            }

            protected override void ColorizeLine(DocumentLine line)
            {
                if (_startOffset < 0 || _endOffset <= _startOffset) return;

                int start = Math.Max(_startOffset, line.Offset);
                int end = Math.Min(_endOffset, line.EndOffset);
                if (start >= end) return;

                ChangeLinePart(start, end, element =>
                    element.TextRunProperties.SetTextDecorations(TextDecorations.Underline));
            }
        }

        private async void OpenSelectedSearchResult()
        {
            if (ProjectSearchResultsList.SelectedItem is not ScriptSearchResult result) return;
            ScriptEditorViewModel vm = VM;
            if (vm == null || !await vm.OpenSearchResultAsync(result)) return;

            SelectEditorRange(result.Line, result.Column, result.SelectionLength);
        }

        private async void OpenSelectedDiagnostic()
        {
            if (DiagnosticsList.SelectedItem is not ScriptDiagnostic diagnostic) return;
            ScriptEditorViewModel vm = VM;
            if (vm == null || !await vm.OpenDiagnosticAsync(diagnostic)) return;

            SelectEditorRange(diagnostic.Line, diagnostic.Column, diagnostic.SelectionLength);
        }

        private void SelectEditorRange(int line, int column, int length)
        {
            TextDocument document = RotomEditor.Document;
            if (document == null) return;

            line = Math.Max(1, line);
            line = Math.Min(line, Math.Max(1, document.LineCount));

            DocumentLine documentLine = document.GetLineByNumber(line);
            column = Math.Max(1, column);
            column = Math.Min(column, documentLine.Length + 1);

            int start = document.GetOffset(line, column);
            int maxLength = Math.Max(0, document.TextLength - start);
            length = Math.Min(Math.Max(1, length), maxLength);

            RotomEditor.Select(start, length);
            RotomEditor.TextArea.Caret.BringCaretToView();
            RotomEditor.ScrollToLine(line);
            RotomEditor.TextArea.Focus();
            RotomEditor.Focus();
        }

        private const string ErrorTitle = "Script editor";
        private const string CommandListUrl = "https://docs.google.com/spreadsheets/d/1WE6aCJeVbIMDfWYPykQEqLyBAZCDK8YlYFBD6hChiVA/edit?gid=477913801#gid=477913801";
        private const string RotomUrl = "https://github.com/KalaayPT/rotom";

        private async void CommandList_Click(object sender, RoutedEventArgs e) => await OpenUrlAsync(CommandListUrl);

        private void Commands_Click(object sender, RoutedEventArgs e) => AvaloniaEditorLauncher.OpenScriptCommandDatabase();

        private void OpenLevelScript_Click(object sender, RoutedEventArgs e)
        {
            int id = VM?.ShowingLevelScriptId ?? -1;
            if (id >= 0) AvaloniaEditorLauncher.OpenLevelScriptEditor(id);
        }
        private async void RotomPage_Click(object sender, RoutedEventArgs e) => await OpenUrlAsync(RotomUrl);

        private async Task OpenUrlAsync(string url)
        {
            TopLevel top = TopLevel.GetTopLevel(this);
            if (top != null) await top.Launcher.LaunchUriAsync(new Uri(url));
        }

        private async void Discard_Click(object sender, RoutedEventArgs e)
        {
            if (await DialogHelper.ConfirmDiscardAsync(this)) (DataContext as DSPRE.Editors.IEditorWithUnsavedChanges)?.DiscardChanges();
        }
    }
}
