using System.Collections.Generic;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.Screens
{
    /// <summary>Rebuilds the panel arrangement (file 22) at a new size from its own tiles, so the tiles stay paintable.</summary>
    public static class PartyPanelArt
    {
        /// <summary>Lead, normal and empty panels stacked at rows 0, H and 2H; null with why not.</summary>
        /// <param name="from">The size the panels are drawn at now.</param>
        public static byte[] Build(byte[] nscr, PartyPanelSizePatch.Size from, PartyPanelSizePatch.Size to, out string why)
        {
            why = null;
            int map = NitroBgCodec.Find(nscr ?? new byte[0], "NRCS", 0);
            if (map < 0) { why = "The panel art couldn't be read."; return null; }
            int widthTiles = NitroBgCodec.U16(nscr, map + 8) / 8, heightTiles = NitroBgCodec.U16(nscr, map + 10) / 8;
            int entries = map + 0x14;
            if (widthTiles < 32 || 3 * from.Height > heightTiles || 3 * to.Height > heightTiles || from.Width > widthTiles)
            {
                why = "The panel art isn't laid out the way the game reads it.";
                return null;
            }

            byte[] result = (byte[])nscr.Clone();
            ushort At(int x, int y) => (ushort)NitroBgCodec.U16(nscr, entries + (y * widthTiles + x) * 2);
            void Put(int x, int y, ushort e) { result[entries + (y * widthTiles + x) * 2] = (byte)e; result[entries + (y * widthTiles + x) * 2 + 1] = (byte)(e >> 8); }

            for (int block = 0; block < 3; block++)
            {
                int top = block * from.Height, w = from.Width, h = from.Height;
                ushort corner00 = At(0, top), corner10 = At(w - 1, top), corner01 = At(0, top + h - 1), corner11 = At(w - 1, top + h - 1);
                ushort edgeTop = At(w / 2, top), edgeBottom = At(w / 2, top + h - 1), edgeLeft = At(0, top + h / 2), edgeRight = At(w - 1, top + h / 2);
                // Eggs blank the strip with this tile.
                ushort body = (ushort)(At(w / 2, top + h / 2) & 0xF000 | from.StripTile);
                // The strip: two label tiles, the bar repeated, then its end. Empty panels have none.
                bool strip = block < 2;
                ushort label0 = At(from.StripColumn, top + from.StripRow), label1 = At(from.StripColumn + 1, top + from.StripRow);
                ushort bar = At(from.StripColumn + 2, top + from.StripRow), end = At(from.StripColumn + from.StripLength - 1, top + from.StripRow);

                int newTop = block * to.Height;
                for (int y = 0; y < to.Height; y++)
                    for (int x = 0; x < to.Width; x++)
                    {
                        bool left = x == 0, right = x == to.Width - 1, upper = y == 0, lower = y == to.Height - 1;
                        ushort e = upper && left ? corner00 : upper && right ? corner10 : lower && left ? corner01 : lower && right ? corner11
                                 : upper ? edgeTop : lower ? edgeBottom : left ? edgeLeft : right ? edgeRight : body;
                        if (strip && y == to.StripRow && x >= to.StripColumn && x < to.StripColumn + to.StripLength)
                        {
                            int i = x - to.StripColumn, last = to.StripLength - 1;
                            e = to.StripLength == 1 ? bar : i == last ? end : i == 0 && to.StripLength >= 3 ? label0
                              : i == 1 && to.StripLength >= 3 ? label1 : bar;
                        }
                        Put(x, newTop + y, e);
                    }
            }
            return result;
        }

        /// <summary>
        /// Moves the HP bar strip in the lead and normal panels and fills its old place with the egg blank tile and that tile's palette.
        /// Null on failure, with the reason in why.
        /// </summary>
        public static byte[] MoveStrip(byte[] nscr, int height, (int Column, int Row) from, (int Column, int Row) to, int length, int blank,
                                       out string why)
        {
            why = null;
            int map = NitroBgCodec.Find(nscr ?? new byte[0], "NRCS", 0);
            if (map < 0) { why = "The panel art couldn't be read."; return null; }
            int widthTiles = NitroBgCodec.U16(nscr, map + 8) / 8, heightTiles = NitroBgCodec.U16(nscr, map + 10) / 8;
            int entries = map + 0x14;
            if (widthTiles < 32 || 2 * height > heightTiles) { why = "The panel art isn't laid out the way the game reads it."; return null; }
            byte[] result = (byte[])nscr.Clone();
            ushort At(int x, int y) => (ushort)NitroBgCodec.U16(result, entries + (y * widthTiles + x) * 2);
            void Put(int x, int y, ushort e) { result[entries + (y * widthTiles + x) * 2] = (byte)e; result[entries + (y * widthTiles + x) * 2 + 1] = (byte)(e >> 8); }
            for (int block = 0; block < 2; block++)
            {
                int top = block * height;
                ushort[] strip = Enumerable.Range(0, length).Select(i => At(from.Column + i, top + from.Row)).ToArray();
                for (int i = 0; i < length; i++) Put(from.Column + i, top + from.Row, (ushort)(strip[i] & 0xF000 | blank));
                for (int i = 0; i < length; i++) Put(to.Column + i, top + to.Row, strip[i]);
            }
            return result;
        }

        /// <summary>
        /// The background (file 17) with the panel area cleared to its most used tile. Rows from <paramref name="rows"/> down, the message
        /// box frame, are kept.
        /// </summary>
        public static byte[] PlainBackground(byte[] nscr, int rows, out string why)
        {
            why = null;
            int map = NitroBgCodec.Find(nscr ?? new byte[0], "NRCS", 0);
            if (map < 0) { why = "The background couldn't be read."; return null; }
            int widthTiles = NitroBgCodec.U16(nscr, map + 8) / 8, heightTiles = NitroBgCodec.U16(nscr, map + 10) / 8;
            int entries = map + 0x14;
            if (widthTiles < 32 || heightTiles < rows + 1) { why = "The background isn't laid out the way the game reads it."; return null; }
            // The right column sits a row lower, so it clears one more row.
            Dictionary<int, int> seen = new Dictionary<int, int>();
            for (int y = 0; y < rows + 1; y++)
                for (int x = 0; x < 32; x++)
                {
                    if (y == rows && x < 16) continue;
                    int e = NitroBgCodec.U16(nscr, entries + (y * widthTiles + x) * 2);
                    seen[e] = seen.TryGetValue(e, out int n) ? n + 1 : 1;
                }
            int fill = seen.OrderByDescending(kv => kv.Value).First().Key;
            byte[] result = (byte[])nscr.Clone();
            for (int y = 0; y < rows + 1; y++)
                for (int x = 0; x < 32; x++)
                {
                    if (y == rows && x < 16) continue;
                    result[entries + (y * widthTiles + x) * 2] = (byte)fill;
                    result[entries + (y * widthTiles + x) * 2 + 1] = (byte)(fill >> 8);
                }
            return result;
        }
    }
}
