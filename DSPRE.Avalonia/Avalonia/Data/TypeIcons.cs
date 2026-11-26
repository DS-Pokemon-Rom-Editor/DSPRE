using System.Collections.Generic;
using Avalonia.Media.Imaging;

namespace DSPRE.Avalonia.Data
{
    /// <summary>The ROM's own type icons (the 32x16 labels from the summary screen), by type number, and its
    /// physical, special and status icons.</summary>
    internal static class TypeIcons
    {
        private static readonly PerLoad<Dictionary<int, Bitmap>> Types = new(() => new Dictionary<int, Bitmap>());
        private static readonly PerLoad<Dictionary<int, Bitmap>> Categories = new(() => new Dictionary<int, Bitmap>());

        /// <summary>The icon for a move category (0 physical, 1 special, 2 status), or null.</summary>
        public static Bitmap Category(int category)
        {
            Dictionary<int, Bitmap> cache = Categories.Value;
            if (cache.TryGetValue(category, out Bitmap known)) return known;
            Bitmap icon = ToBitmap(TypeIconPixels.Category(category));
            cache[category] = icon;
            return icon;
        }

        private static Bitmap ToBitmap(GraphicAssets.Preview p) => p?.Rgba != null ? ImageConverter.FromRgba(p.Rgba, p.Width, p.Height) : null;

        /// <summary>
        /// The icon for a type, or null when this ROM has none for it. The game's icon tables run on past the
        /// types into the five contest conditions, so a type number past them draws those pictures, as the game does.
        /// </summary>
        public static Bitmap For(int type)
        {
            Dictionary<int, Bitmap> cache = Types.Value;
            if (cache.TryGetValue(type, out Bitmap known)) return known;

            Bitmap icon = ToBitmap(TypeIconPixels.For(type));
            cache[type] = icon;
            return icon;
        }
    }
}
