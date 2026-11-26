using System.Collections.Generic;
using DSPRE.ROMFiles;
using global::Avalonia.Media.Imaging;

namespace DSPRE.Avalonia.Data
{
    /// <summary>
    /// One character of the ROM's font as a mask (ink opaque, the rest clear), for symbols like the Pokédollar that desktop
    /// fonts don't have. Fill it with a brush to colour it.
    /// </summary>
    public static class GameGlyph
    {
        private static readonly PerLoad<Dictionary<char, Bitmap>> Masks = new(() => new Dictionary<char, Bitmap>());
        private static readonly PerLoad<FieldFont> Font = new(FieldFont.LoadTalkFont);

        /// <summary>The mask for <paramref name="c"/> as the character map names it, or null when the font lacks it.</summary>
        public static Bitmap Mask(char c)
        {
            Dictionary<char, Bitmap> cache = Masks.Value;
            if (cache.TryGetValue(c, out Bitmap known)) return known;
            Bitmap mask = null;
            try
            {
                FieldFont font = Font.Value;
                int glyph = FieldFontCharacters.GlyphFor(c);
                if (font != null && glyph >= 0)
                {
                    int w = System.Math.Max(1, font.WidthOf(glyph));
                    int h = FieldFont.CellSize;
                    byte[] rgba = new byte[w * h * 4];
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < w; x++)
                        {
                            // Only the letter itself; the games' drop shadow would read as a smudge in the editor.
                            if (font.PixelAt(glyph, x, y) != 1) continue;
                            int i = (y * w + x) * 4;
                            rgba[i] = rgba[i + 1] = rgba[i + 2] = rgba[i + 3] = 255;
                        }
                    mask = ImageConverter.FromRgba(rgba, w, h);
                }
            }
            catch (System.Exception ex) { AppLogger.WarnOnce("GameGlyph.Mask", ex); mask = null; }
            cache[c] = mask;
            return mask;
        }
    }
}
