using System;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.Models
{
    public sealed partial class MapPaint
    {
        public static HashSet<(int x, int z)> ChangedTiles(byte[] before, byte[] after)
        {
            HashSet<(int x, int z)> changed = new HashSet<(int x, int z)>();
            MapPaint a = before == null ? null : Read(before, out _), b = after == null ? null : Read(after, out _);
            if (a == null || b == null) return changed;
            string[,] was = a.TilePrints(), now = b.TilePrints();
            for (int z = 0; z < Size; z++)
                for (int x = 0; x < Size; x++)
                    if (was[x, z] != now[x, z]) changed.Add((x, z));
            return changed;
        }

        // What lies inside each tile, so a face cut next door or a picture moved on the tile both show.
        private string[,] TilePrints()
        {
            string[,] prints = new string[Size, Size];
            for (int z = 0; z < Size; z++)
                for (int x = 0; x < Size; x++)
                {
                    Brush b = Take(x, z);
                    prints[x, z] = string.Join("|", b.Pieces.Select(p => p.Picture + ":" + string.Join(";", p.Corners.Zip(p.PictureMovedBy(-b.X0, -b.Z0))
                        .Select(k => $"{k.First.x:0.00},{k.First.y + b.Ground:0.00},{k.First.z:0.00},{k.Second.s:0},{k.Second.t:0}")
                        .OrderBy(s => s, StringComparer.Ordinal))).OrderBy(s => s, StringComparer.Ordinal));
                }
            return prints;
        }
    }
}
