using System;
using System.Collections.Generic;
using DSPRE.ROMFiles;

namespace DSPRE.Screens
{
    /// <summary>Battle text written into the battle's message box, in the talk font.</summary>
    public static class BattleMessageText
    {
        // The talk font's ink and shadow, in 15-bit colour.
        private const ushort Letter = 5 | 5 << 5 | 5 << 10, Shadow = 18 | 19 << 5 | 21 << 10;

        /// <summary>Writes one box's worth of <paramref name="text"/> onto a 256 by 192 top screen and returns how many
        /// boxes the whole text takes.</summary>
        public static int Draw(byte[] screen, string text, Func<int, int, int, string> valueFor, int stop = 0)
        {
            FieldFont font = FieldFont.Talk ??= FieldFont.LoadTalkFont();
            string shown = FieldStringVars.Expand(text, valueFor);
            List<FieldMessageFrame> frames = FieldMessageScript.Frames(shown, line => font?.Measure(line) ?? 0);
            IReadOnlyList<string> lines = frames.Count > 0 ? frames[Math.Max(0, stop) % frames.Count].Lines : Array.Empty<string>();
            for (int i = 0; i < lines.Count; i++)
                DsBgScreen.DrawText(screen, font, TextColours.WithoutCodes(lines[i]), FieldMessageWindow.TextLeft,
                                    FieldMessageWindow.TextTop + i * FieldMessageWindow.LineHeight, Letter, Shadow);
            return Math.Max(1, frames.Count);
        }

        /// <summary>The move's "X used Y!" line in its message box, on an otherwise clear 256 by 192 picture; null when
        /// this ROM's line or letters can't be read.</summary>
        /// <param name="opponent">The opponent's Pokémon is using the move; otherwise the player's.</param>
        public static byte[] MoveUsed(int move, bool opponent, string pokemon, int windowStyle)
        {
            if (RomInfo.MovesUsedTextNumber < 0 || move < 0 || !FieldFontCharacters.Ready) return null;
            List<string> lines;
            try { lines = new TextArchive(RomInfo.MovesUsedTextNumber).Messages; }
            catch (Exception ex) { AppLogger.WarnOnce("BattleMessageText.MoveUsed", ex); return null; }
            // Three lines a move: the player's Pokémon, a wild one, the opponent's.
            int line = move * 3 + (opponent ? 2 : 0);
            if (lines == null || line >= lines.Count) return null;
            // Move lines only fill in the Pokémon's name.
            return Boxed(lines[line], (a, b, c) => pokemon, windowStyle);
        }

        public static byte[] BattleLine(int message, string pokemon, string[] items, int windowStyle)
        {
            if (RomInfo.BattleStringsTextNumber < 0 || message < 0 || !FieldFontCharacters.Ready) return null;
            List<string> lines;
            try { lines = new TextArchive(RomInfo.BattleStringsTextNumber).Messages; }
            catch (Exception ex) { AppLogger.WarnOnce("BattleMessageText.BattleLine", ex); return null; }
            if (lines == null || message >= lines.Count) return null;
            return Boxed(lines[message], (_, kind, index) => kind == 5 && index >= 1 && index <= items.Length ? items[index - 1] : pokemon, windowStyle);
        }

        private static byte[] Boxed(string text, Func<int, int, int, string> valueFor, int windowStyle)
        {
            BattleScreenRenderer.Piece box = BattleScreenRenderer.BuildMessageBox(windowStyle);
            if (box.Rgba == null) return null;
            byte[] screen = new byte[256 * 192 * 4];
            for (int y = 0; y < box.Height && box.Top + y < 192; y++)
                for (int x = 0; x < box.Width && box.Left + x < 256; x++)
                    Array.Copy(box.Rgba, (y * box.Width + x) * 4, screen, ((box.Top + y) * 256 + box.Left + x) * 4, 4);
            Draw(screen, text, valueFor);
            return screen;
        }
    }
}
