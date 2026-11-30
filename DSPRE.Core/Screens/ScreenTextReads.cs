using System;
using System.Collections.Generic;

namespace DSPRE.Screens
{
    /// <summary>Reads the lines the Pokédex and summary pages print, so the Text editor can find a line's pages and show your edit on them.</summary>
    internal static class ScreenTextReads
    {
        private static readonly Scoped<(HashSet<(int Bank, int Line)> Seen, (int Bank, int Line, string Text)? Edit)> Watching = new();

        /// <summary>A line from the archive, or your edit if it's the line being watched.</summary>
        public static string Line(int bank, int line, IReadOnlyList<string> lines)
        {
            (HashSet<(int Bank, int Line)> seen, (int Bank, int Line, string Text)? edit) = Watching.Value;
            seen?.Add((bank, line));
            if (edit is (int b, int l, string text) && b == bank && l == line) return text;
            return lines != null && line >= 0 && line < lines.Count ? lines[line] : null;
        }

        /// <summary>Until disposed, notes every line read on this thread and shows <paramref name="text"/> for the watched one.</summary>
        public static IDisposable Watch(int bank, int line, string text, HashSet<(int Bank, int Line)> seen)
            => Watching.Use((seen, (bank, line, text)));
    }
}
