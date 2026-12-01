using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using System;
using System.IO;
using System.Linq;
using TextMateSharp.Grammars;
using TextMateSharp.Internal.Themes.Reader;
using TextMateSharp.Themes;

namespace DSPRE.Avalonia.Views.Text
{
    public partial class ScriptEditorView
    {
        private IRawTheme _classicTheme;

        private IRawTheme ClassicTheme()
        {
            if (_classicTheme != null) return _classicTheme;
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Avalonia", "TextMate", "dspre-classic-theme.json");
            if (!File.Exists(path)) path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dspre-classic-theme.json");
            using StreamReader reader = new StreamReader(path);
            return _classicTheme = ThemeReader.ReadThemeSync(reader);
        }

        // Match DSPRE follows the app: DSPRE classic when dark, Light+ when light.
        private static string ResolveThemeKey(string key) => key != "MatchDspre" ? key
            : Application.Current?.ActualThemeVariant == ThemeVariant.Light ? "LightPlus" : "DspreClassic";

        private IRawTheme LoadTheme(string key)
        {
            key = ResolveThemeKey(key);
            if (key == "DspreClassic") return ClassicTheme();
            return _registryOptions.LoadTheme(Enum.TryParse(key, out ThemeName theme) ? theme : ThemeName.OneDark);
        }

        // Themes write colours as #RRGGBB or #RRGGBBAA; Avalonia reads eight digits as #AARRGGBB.
        private static IBrush ThemeBrush(TextMate.Installation applied, string key)
        {
            if (!applied.TryGetThemeColor(key, out string hex) || string.IsNullOrEmpty(hex)) return null;
            if (hex.Length == 9) hex = "#" + hex.Substring(7, 2) + hex.Substring(1, 6);
            return Color.TryParse(hex, out Color colour) ? new SolidColorBrush(colour) : null;
        }

        private static void ApplyEditorColours(TextEditor editor, TextMate.Installation applied)
        {
            void Set(AvaloniaObject target, AvaloniaProperty property, object value)
            {
                if (value == null) target.ClearValue(property); else target.SetValue(property, value);
            }

            IBrush background = ThemeBrush(applied, "editor.background");
            IBrush currentLine = ThemeBrush(applied, "editor.lineHighlightBackground");
            Set(editor, TemplatedControl.BackgroundProperty, background);
            Set(editor, TemplatedControl.ForegroundProperty, ThemeBrush(applied, "editor.foreground"));
            Set(editor.TextArea, AvaloniaEdit.Editing.TextArea.SelectionBrushProperty, ThemeBrush(applied, "editor.selectionBackground"));
            Set(editor.TextArea, AvaloniaEdit.Editing.TextArea.CaretBrushProperty, ThemeBrush(applied, "editorCursor.foreground"));
            Set(editor.TextArea.TextView, AvaloniaEdit.Rendering.TextView.CurrentLineBackgroundProperty, currentLine);
            Set(editor.TextArea.TextView, AvaloniaEdit.Rendering.TextView.CurrentLineBorderProperty, currentLine == null ? null : new Pen(currentLine));
            foreach (CachedLineNumberMargin margin in editor.TextArea.LeftMargins.OfType<CachedLineNumberMargin>())
            {
                Set(margin, TextBlock.ForegroundProperty, ThemeBrush(applied, "editorLineNumber.foreground") ?? editor.LineNumbersForeground);
                margin.Background = ThemeBrush(applied, "editorGutter.background") ?? background;
            }
        }
    }
}
