using DSPRE.Avalonia;
using DSPRE.Avalonia.Gl;
using DSPRE.Editors;
using DSPRE.HgEngine;
using AvaloniaEdit.Document;
using global::Avalonia.Controls;
using global::Avalonia.Platform.Storage;
using global::Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using static DSPRE.RomInfo;
using static MKDS_Course_Editor.NSBTP.NSBTP.NSBTP_File;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.Text
{
    public partial class ScriptEditorViewModel
    {
        public void SearchProject()
        {
            SearchResults.Clear();
            SelectedSearchResult = null;

            string needle = (SearchText ?? "").Trim();
            if (needle.Length == 0)
            {
                SearchStatusText = "Enter search text.";
                OnPropertyChanged(nameof(CanSearchProject));
                return;
            }

            Regex word = SearchWholeWord && !SearchFuzzy
                ? new Regex(@"(?<![A-Za-z0-9_])" + Regex.Escape(needle) + @"(?![A-Za-z0-9_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                : null;
            IEnumerable<string> files = SearchThisFile
                ? _sourceFiles.Where(p => _currentPath != null && ProjectPaths.Same(p, _currentPath))
                : _sourceFiles.OrderBy(p => _currentPath != null && ProjectPaths.Same(p, _currentPath) ? 0 : 1);
            List<ScriptSearchResult> hits = new List<ScriptSearchResult>();
            int readErrors = 0;
            foreach (string path in files)
            {
                string text;
                try
                {
                    text = _currentPath != null && ProjectPaths.Same(path, _currentPath) ? ScriptText ?? "" : RotomTool.ReadSource(path);
                }
                catch (Exception ex)
                {
                    AppLogger.WarnOnce("ScriptEditorViewModel.SearchProject", ex);
                    readErrors++;
                    continue;
                }
                if (AddHits(hits, path, text, needle, word)) break;
            }

            ShowGrouped(hits);
            bool limited = hits.Count >= SearchResultLimit;
            string suffix = readErrors == 0 ? "" : " (" + Plural.Of(readErrors, "file") + " couldn't be read)";
            SearchStatusText = Plural.Of(hits.Count, "result") + suffix + (limited ? " (limited)." : ".");
            SelectedSidebarTabIndex = 0;
            OnPropertyChanged(nameof(CanSearchProject));
        }

        private bool AddHits(List<ScriptSearchResult> hits, string path, string text, string needle, Regex word)
        {
            string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                int column, length = needle.Length;
                if (SearchFuzzy)
                {
                    if (!TryFuzzyMatch(line, needle, out column)) continue;
                }
                else if (word != null)
                {
                    Match m = word.Match(line);
                    if (!m.Success) continue;
                    column = m.Index + 1;
                }
                else
                {
                    int index = line.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
                    if (index < 0) continue;
                    column = index + 1;
                }

                string preview = line.Trim();
                hits.Add(new ScriptSearchResult(path, i + 1, column, Math.Min(length, Math.Max(1, line.Length - column + 1)),
                    (i + 1).ToString(), preview.Length == 0 ? "(blank line)" : preview));
                if (hits.Count >= SearchResultLimit) return true;
            }
            return false;
        }

        private void ShowGrouped(IEnumerable<ScriptSearchResult> hits)
        {
            string last = null;
            foreach (ScriptSearchResult hit in hits)
            {
                if (last == null || !ProjectPaths.Same(last, hit.Path))
                {
                    last = hit.Path;
                    SearchResults.Add(ScriptSearchResult.FileRow(hit.Path, DisplayPath(hit.Path)));
                }
                SearchResults.Add(hit);
            }
        }

        /// <summary>Lists a reference count's uses in the Search tab and returns them.</summary>
        internal List<ScriptSearchResult> ShowReferences(int line, IReadOnlyList<RotomLspLocation> uses)
        {
            List<ScriptSearchResult> results = new List<ScriptSearchResult>();
            Dictionary<string, string[]> files = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (RotomLspLocation use in uses)
            {
                if (!files.TryGetValue(use.Path, out string[] lines))
                {
                    if (ProjectPaths.Same(use.Path, _currentPath)) lines = (ScriptText ?? "").Replace("\r\n", "\n").Split('\n');
                    else
                    {
                        try { lines = RotomTool.ReadSource(use.Path).Replace("\r\n", "\n").Split('\n'); }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { lines = Array.Empty<string>(); }
                    }
                    files[use.Path] = lines;
                }
                string preview = use.Line >= 1 && use.Line <= lines.Length ? lines[use.Line - 1].Trim() : "";
                results.Add(new ScriptSearchResult(use.Path, use.Line, use.Column, use.SelectionLength,
                    use.Line.ToString(), preview.Length == 0 ? "(blank line)" : preview));
            }

            SearchResults.Clear();
            ShowGrouped(results);
            string what = LineText(line);
            SearchStatusText = (results.Count == 1 ? "1 use" : results.Count + " uses") + (what.Length > 0 ? " of " + what : "") + ".";
            SelectedSidebarTabIndex = 0;
            return results;
        }

        private string LineText(int line)
        {
            string[] lines = (ScriptText ?? "").Replace("\r\n", "\n").Split('\n');
            return line >= 1 && line <= lines.Length ? lines[line - 1].Trim().TrimEnd(':') : "";
        }

        /// <summary>A host locked to one file opens other files' hits elsewhere.</summary>
        public Func<int, int, int, int, bool> OpenResultElsewhere { get; set; }

        public async Task<bool> OpenSearchResultAsync(ScriptSearchResult result)
        {
            if (result == null) return false;

            int index = _sourceFiles.FindIndex(path => ProjectPaths.Same(path, result.Path));
            if (index < 0)
            {
                SearchStatusText = "Result source no longer exists.";
                return false;
            }
            if (index != _selectedIndex && _scriptIdByPath.TryGetValue(_sourceFiles[index], out int fileId)
                && OpenResultElsewhere?.Invoke(fileId, result.Line, result.Column, result.SelectionLength) == true)
                return false;

            if (!await SelectScriptAsync(index)) return false;
            StatusText = "Opened " + DisplayPath(result.Path) + ", line " + result.Line + ".";
            return true;
        }

        public async Task<bool> OpenDiagnosticAsync(ScriptDiagnostic diagnostic)
        {
            if (diagnostic == null) return false;

            int index = _sourceFiles.FindIndex(path => ProjectPaths.Same(path, diagnostic.Path));
            if (index < 0)
            {
                DiagnosticsStatusText = "Diagnostic source no longer exists.";
                return false;
            }

            if (!await SelectScriptAsync(index)) return false;
            StatusText = "Opened " + diagnostic.Display + ".";
            return true;
        }

        /// <summary>Removes compile and live diagnostics and clears the selected row.</summary>
        public void ClearDiagnostics()
        {
            Diagnostics.Clear();
            SelectedDiagnostic = null;
            DiagnosticsStatusText = "No diagnostics.";
            OnPropertyChanged(nameof(HasDiagnostics));
        }

        public void ShutdownLsp()
        {
            CancelPendingDocumentChange();
            if (_lsp == null) return;
            _lsp.DiagnosticsPublished -= OnLspDiagnosticsPublished;
            _lsp.Dispose();
            _lsp = null;
            _lspOpenPath = null;
        }
    }
}
