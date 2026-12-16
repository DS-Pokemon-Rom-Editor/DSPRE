using System;
using System.Collections.Generic;
using static DSPRE.RomInfo;

namespace DSPRE.Models
{
    // Measured on all map packs: tree and tshadow in every game; _un, _re, _pl mainly HGSS.
    public static class MapPictureNames
    {
        private static bool Has(string picture, string part) => picture != null && picture.Contains(part, StringComparison.OrdinalIgnoreCase);
        private static bool Ends(string picture, string end) => picture != null && picture.EndsWith(end, StringComparison.OrdinalIgnoreCase);
        private static bool Hgss(GameFamilies family) => family == GameFamilies.HGSS;

        public static bool IsUnderTree(string picture, GameFamilies family) => Hgss(family) && Ends(picture, "_un");

        public static bool IsTree(string picture, GameFamilies family) => Has(picture, "tree") && !IsUnderTree(picture, family);

        public static bool IsTreeRow(string picture, GameFamilies family) => Has(picture, "conttree") || (Hgss(family) && Ends(picture, "_re"));

        public static bool IsTreeFloor(string picture, GameFamilies family)
            => string.Equals(picture, "tshadow", StringComparison.OrdinalIgnoreCase) || IsUnderTree(picture, family);

        public static IEnumerable<string> PaletteGuesses(string texture, GameFamilies family)
            => Hgss(family) ? new[] { texture + "_pl", texture } : new[] { texture, texture + "_pl" };
    }
}
