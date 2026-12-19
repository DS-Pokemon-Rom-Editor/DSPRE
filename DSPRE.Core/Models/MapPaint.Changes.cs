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

        private string[,] TilePrints()
        {
            string[,] prints = new string[Size, Size];
            for (int z = 0; z < Size; z++)
                for (int x = 0; x < Size; x++)
                    prints[x, z] = PrintOf(x, z);
            return prints;
        }

        // A face cut next door or a picture moved on the tile both change its print.
        public string PrintOf(int x, int z, ISet<MapMesh.Face> skip = null)
            => string.Join("|", PiecePrints(x, z, skip).OrderBy(s => s, StringComparer.Ordinal));

        public HashSet<string> PiecePrints(int x, int z, ISet<MapMesh.Face> skip = null)
        {
            Brush b = Take(x, z, skip);
            return b.Pieces.Select(p => p.Picture + ":" + string.Join(";", p.Corners.Zip(p.PictureMovedBy(-b.X0, -b.Z0))
                .Select(k => $"{k.First.x:0.00},{k.First.y + b.Ground:0.00},{k.First.z:0.00},{k.Second.s:0},{k.Second.t:0}")
                .OrderBy(s => s, StringComparer.Ordinal))).ToHashSet();
        }
    }
}
