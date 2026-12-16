using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.Models
{
    public sealed partial class MapPaint
    {
        public (EdgeKit kit, int mask)? EdgeAt(IEnumerable<EdgeKit> kits, int x, int z, Func<int, int, byte> typeAt)
        {
            HashSet<string>[,] pictures = PicturesByTile();
            foreach (EdgeKit kit in kits.Where(k => k.Core.Count > 0 || k.Raises > 0 && !k.Lowers))
            {
                if (kit.Raises > 0)
                {
                    if (RaisedMask(kit, pictures, x, z) is int raised) return (kit, raised);
                    continue;
                }
                bool Kind(int tx, int tz) => !MapFile.OnMap(tx, tz) || kit.IsKind(pictures[tx, tz], typeAt(tx, tz));
                if (!Kind(x, z)) continue;
                int mask = EdgeKit.Mask((dx, dz) => Kind(x + dx, z + dz));
                if (mask != 255) return (kit, mask);
            }
            return null;
        }

        // Keep the surface height so it meets its neighbours (not decals like HG egrass)
        private float? KeepingCore(EdgeKit kit, Brush brush, int x, int z)
        {
            Brush now = Take(x, z);
            static float? Top(Brush b, string picture) => b.LevelOf(picture, 1e-3f);
            List<string> both = kit.Core.Concat(kit.Edges).Distinct().Where(p => Top(now, p) != null && Top(brush, p) != null).ToList();
            float lift = MapTileset.TileWidth / 4 + 1e-4f;
            string anchor = both.FirstOrDefault(p => !both.Any(q => q != p && Top(now, p) - Top(now, q) is float gap && gap > 1e-4f && gap <= lift));
            return anchor == null ? null : now.Ground + Top(now, anchor) - Top(brush, anchor);
        }

        private static float Depth(EdgeKit kit, Brush b)
        {
            List<float> levels = b.Pieces.Where(p => kit.Core.Contains(p.Picture) && p.IsFlat(1e-3f))
                .Select(p => p.Corners[0].y).ToList();
            return levels.Count == 0 ? 0f : levels.Max() - levels.Min();
        }

        public Brush ClosestDepth(EdgeKit kit, int mask, Brush chosen, int x, int z)
        {
            float want = Depth(kit, Take(x, z));
            if (want <= 0f) return chosen;
            return kit.VariantsFor(mask).Select(v => v.brush).Prepend(chosen).Where(b => b != null)
                .OrderBy(b => Math.Abs(Depth(kit, b) - want)).First();
        }

        // A raised edge's wall runs from its foot to the level above, as the kit learned it.
        private (float foot, float top)? WallSpan(EdgeKit kit, HashSet<string>[,] pictures, int x, int z)
        {
            if (!MapFile.OnMap(x, z) || !pictures[x, z].Any(kit.Edges.Contains)) return null;
            Brush tile = Take(x, z);
            List<float> ys = tile.Pieces.Where(p => kit.Edges.Contains(p.Picture)).SelectMany(p => p.Corners).Select(c => c.y + tile.Ground).ToList();
            return ys.Count == 0 ? null : (ys.Min(), ys.Max());
        }

        private int? RaisedMask(EdgeKit kit, HashSet<string>[,] pictures, int x, int z)
        {
            if (WallSpan(kit, pictures, x, z) is not (float foot, float top) || top - foot < kit.Raises * 0.9f) return null;
            float level = foot + kit.Raises;
            float Height(int tx, int tz) => !MapFile.OnMap(tx, tz) ? level : WallSpan(kit, pictures, tx, tz) is (float _, float wallTop) ? wallTop : GroundAt(tx, tz) ?? float.NaN;
            int mask = EdgeKit.Mask((dx, dz) => Height(x + dx, z + dz) >= level - 0.02f);
            return mask is 0 or 255 ? null : mask;
        }

        public string LayEdge(EdgeKit kit, Brush version, int x, int z, Func<int, int, byte> typeAt)
        {
            if (TreeStands(x, z)) return "A tree stands on this tile.";
            HashSet<string>[,] pictures = PicturesByTile();
            if (kit.Raises > 0)
                return WallSpan(kit, pictures, x, z) is (float foot, float _) ? Put(version, x, z, null, foot, fillTrees: false) : "This tile has no cliff to shape.";
            bool kind(int tx, int tz) => kit.IsKind(pictures[tx, tz], typeAt(tx, tz));
            float? rim = MapPaint.Median(MapFile.TileAndAround(x, z).Where(t => MapFile.OnMap(t.x, t.z) && !kind(t.x, t.z)).Select(t => GroundAt(t.x, t.z)).OfType<float>());
            float? at = KeepingCore(kit, version, x, z) ?? (rim is float r ? r + kit.LevelWithMiddle(version) : GroundAt(x, z));
            return Put(version, x, z, null, at, fillTrees: false);
        }
    }
}
