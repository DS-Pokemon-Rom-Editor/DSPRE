using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.Models
{
    public sealed partial class MapPaint
    {
        public sealed class TerrainStroke
        {
            public float Base;
            public int Target;
        }

        private const int TerrainReach = 8;

        public delegate (MapPaint paint, int x, int z, float rise)? Beyond(int x, int z);

        public string Shape(EdgeKit cliff, Brush top, Brush ground, int step, IEnumerable<(int x, int z)> tiles,
                            List<(int x, int z, byte collision, byte type)> set, List<(int x, int z)> changed, ref TerrainStroke stroke, Beyond beyond = null)
        {
            (MapPaint paint, int x, int z, float rise)? Cell(int x, int z) => MapFile.OnMap(x, z) ? (this, x, z, 0f) : beyond?.Invoke(x, z);
            float? Foot(int x, int z) => Cell(x, z) is { } c ? c.paint.WallFoot(cliff, c.x, c.z) + c.rise : null;
            float? Ground(int x, int z) => Cell(x, z) is { } c ? c.paint.GroundAt(c.x, c.z) + c.rise : null;
            List<(int x, int z)> painted = tiles.Where(t => Cell(t.x, t.z) != null).Distinct().ToList();
            if (painted.Count == 0) return null;
            if (top == null || ground == null) return "No plain walkable ground for a grass top here, so pick Rock top.";
            float layer = cliff.Raises;
            bool fresh = stroke == null;
            if (fresh)
            {
                float? start = Foot(painted[0].x, painted[0].z) ?? Ground(painted[0].x, painted[0].z);
                if (start == null) return "There's no ground here to shape.";
                stroke = new TerrainStroke { Base = start.Value, Target = step };
            }
            float baseY = stroke.Base;

            int x0 = painted.Min(t => t.x) - TerrainReach, x1 = painted.Max(t => t.x) + TerrainReach;
            int z0 = painted.Min(t => t.z) - TerrainReach, z1 = painted.Max(t => t.z) + TerrainReach;
            bool Inside(int x, int z) => x >= x0 && x <= x1 && z >= z0 && z <= z1;
            int?[,] was = new int?[x1 - x0 + 1, z1 - z0 + 1];
            bool[,] wasWall = new bool[x1 - x0 + 1, z1 - z0 + 1];
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float? foot = Foot(x, z);
                    float? y = foot ?? Ground(x, z);
                    if (y == null) continue;
                    float steps = (y.Value - baseY) / layer;
                    // Water, slopes and odd heights aren't on a level and stay as they are.
                    if (Math.Abs(steps - (float)Math.Round(steps)) * layer > 0.04f) continue;
                    was[x - x0, z - z0] = (int)Math.Round(steps);
                    wasWall[x - x0, z - z0] = foot != null;
                }
            int?[,] level = (int?[,])was.Clone();
            int? At(int x, int z) => Inside(x, z) ? level[x - x0, z - z0] : null;
            int? Was(int x, int z) => Inside(x, z) ? was[x - x0, z - z0] : null;
            // Lowering from a wall starts from the ground above it: a pit widens at its own depth.
            if (fresh && step < 0 && Foot(painted[0].x, painted[0].z) != null)
                stroke.Target = MapFile.TileAndAround(painted[0].x, painted[0].z).Select(t => Was(t.x, t.z))
                    .Where(v => v != null).Select(v => v.Value).DefaultIfEmpty(1).Max() - 1;

            Queue<(int x, int z)> queue = new Queue<(int x, int z)>();
            string Set(int x, int z, int to)
            {
                if (!Inside(x, z) || Cell(x, z) == null) return null;
                if (level[x - x0, z - z0] == to) return null;
                if (level[x - x0, z - z0] == null)
                    return "Cliffs need level ground away from water, slopes and other cliffs.";
                level[x - x0, z - z0] = to;
                queue.Enqueue((x, z));
                return null;
            }
            foreach ((int x, int z) in painted)
            {
                if (At(x, z) is not int lv) continue;
                int to = step > 0 ? Math.Max(lv, stroke.Target) : Math.Min(lv, stroke.Target);
                if (Set(x, z, to) is string whynot) return whynot;
                // A lowered tile is a pit floor, walled like a raise.
                if (step < 0)
                    foreach ((int ax, int az) in MapFile.TileAndAround(x, z))
                        if (At(ax, az) is int n && n > to && Set(ax, az, to) is string wall) return wall;
            }
            if (queue.Count == 0) return null;
            if (Terrace(queue, At, Set, step) is string refused) return refused;

            HashSet<(int x, int z)> moved = new HashSet<(int x, int z)>();
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (At(x, z) != Was(x, z)) moved.Add((x, z));
            HashSet<(int x, int z)> rebuild = new HashSet<(int x, int z)>(moved
                .SelectMany(t => MapFile.TileAndAround(t.x, t.z)).Where(t => At(t.x, t.z) != null));
            return Rebuild(cliff, top, ground, rebuild, At, Was, (x, z) => wasWall[x - x0, z - z0], Cell, baseY, set, changed);
        }

        private static string Terrace(Queue<(int x, int z)> queue, Func<int, int, int?> at, Func<int, int, int, string> set, int step)
        {
            int guard = 0;
            while (queue.Count > 0 && guard++ < 20000)
            {
                (int x, int z) = queue.Dequeue();
                if (at(x, z) is not int lv) continue;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (at(x + dx, z + dz) is not int n) continue;
                        if (step > 0 && n < lv - 1 && set(x + dx, z + dz, lv - 1) is string up) return up;
                        if (step < 0 && n > lv + 1 && set(x + dx, z + dz, lv + 1) is string down) return down;
                    }
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int ux = x + dx, uz = z + dz;
                        if (at(ux, uz) is not int u) continue;
                        bool Higher(int ox, int oz) => at(ux + ox, uz + oz) is int o && o > u;
                        bool pinched = (Higher(0, -1) && Higher(0, 1)) || (Higher(-1, 0) && Higher(1, 0));
                        if (!pinched) continue;
                        if (step > 0)
                        {
                            if (set(ux, uz, u + 1) is string fill) return fill;
                        }
                        else
                            for (int i = 0; i < 9; i++)
                                if (Higher(i % 3 - 1, i / 3 - 1) && set(ux + i % 3 - 1, uz + i / 3 - 1, u) is string cut) return cut;
                    }
            }
            return null;
        }

        private static string Rebuild(EdgeKit cliff, Brush top, Brush ground, HashSet<(int x, int z)> rebuild, Func<int, int, int?> at, Func<int, int, int?> was,
                                      Func<int, int, bool> wasWall, Func<int, int, (MapPaint paint, int x, int z, float rise)?> cell, float baseY,
                                      List<(int x, int z, byte collision, byte type)> set, List<(int x, int z)> changed)
        {
            float layer = cliff.Raises;
            bool Wall(int x, int z) => at(x, z) is int k && MapFile.TileAndAround(x, z).Any(t => at(t.x, t.z) is int n && n > k);
            HashSet<(int x, int z)> bare = new HashSet<(int x, int z)>();
            string PutAt(Brush piece, int x, int z, float y, bool trees)
            {
                if (cell(x, z) is not { } c) return null;
                List<(int x, int z)> filled = new List<(int x, int z)>();
                c.paint.TreesTaken.Clear();
                if (c.paint.Put(piece, c.x, c.z, filled, y - c.rise, false) is string whynot) return whynot;
                if (trees) bare.UnionWith(c.paint.TreesTaken.Select(t => (t.x - c.x + x, t.z - c.z + z)).Where(t => !rebuild.Contains(t)));
                set.AddRange(filled.Select(f => (f.x - c.x + x, f.z - c.z + z, piece.Collision, piece.Type)));
                changed.AddRange(filled.Select(f => (f.x - c.x + x, f.z - c.z + z)));
                return null;
            }
            foreach ((int x, int z) in rebuild.OrderBy(t => t.z).ThenBy(t => t.x))
            {
                int k = at(x, z).Value;
                Brush piece;
                float y;
                if (Wall(x, z))
                {
                    float high = baseY + (k + 1) * layer - 0.02f;
                    bool Unlevelled(int nx, int nz) => cell(nx, nz) is not { } c
                        || (c.paint.GroundAt(c.x, c.z) ?? c.paint.WallTop(cliff, c.x, c.z)) + c.rise >= high;
                    int mask = EdgeKit.Mask((dx, dz) => at(x + dx, z + dz) is int n ? n > k || (n == k && Wall(x + dx, z + dz)) : Unlevelled(x + dx, z + dz));
                    piece = cliff.For(mask);
                    y = baseY + k * layer;
                }
                else if (wasWall(x, z) || at(x, z) != was(x, z))
                {
                    piece = at(x, z) > was(x, z) ? top : ground;
                    y = baseY + k * layer - (piece == cliff.Middle ? layer : 0f);
                }
                else continue;
                if (piece != null && PutAt(piece, x, z, y, true) is string whynot) return whynot;
            }
            // Trees across rebuilt tiles leave their other footing tiles bare: those get ground.
            foreach ((int x, int z) in bare.Where(t => at(t.x, t.z) != null && !Wall(t.x, t.z)))
                if (PutAt(ground, x, z, baseY + at(x, z).Value * layer, false) is string whynot) return whynot;
            return null;
        }

        public Brush UsualGround(Func<int, int, (byte collision, byte type)> permission, IEnumerable<EdgeKit> kits, bool anyKind = false,
                                 Func<int, int, bool> near = null)
        {
            HashSet<string> kinds = new HashSet<string>(kits.Where(k => k.Raises == 0 && k.Types != null && k.Types.Contains((byte)0)).SelectMany(k => k.Core.Concat(k.Edges)));
            HashSet<string>[,] pictures = PicturesByTile();
            List<(int x, int z, string picture)> plain = new List<(int x, int z, string picture)>();
            for (int z = 1; z < Size - 1; z++)
                for (int x = 1; x < Size - 1; x++)
                {
                    if (pictures[x, z].Count != 1 || near?.Invoke(x, z) == false) continue;
                    string picture = pictures[x, z].First();
                    (byte collision, byte type) p = permission(x, z);
                    if (TilePermissions.IsBlocked(p.collision) || (!anyKind && (p.type != 0 || kinds.Contains(picture))) || MapPaint.IsTreePicture(picture)) continue;
                    plain.Add((x, z, picture));
                }
            if (plain.Count == 0) return null;
            string usual = plain.GroupBy(t => t.picture).OrderByDescending(g => g.Count()).First().Key;
            foreach ((int x, int z, string _) in plain.Where(t => t.picture == usual))
            {
                Brush brush = Take(x, z);
                if (brush.Pieces.Count == 0 || brush.Pieces.Any(q => !q.IsFlat())) continue;
                (brush.Collision, brush.Type) = permission(x, z);
                return brush;
            }
            return null;
        }

        public string Stair(EdgeKit stairs, EdgeKit cliff, int x, int z, List<(int x, int z, byte collision, byte type)> set,
                            out float foot, out (int x, int z) uphill)
        {
            foot = float.NaN;
            uphill = (0, 0);
            if (WallFoot(cliff, x, z) is not float wallFoot) return "Stairs go on a cliff wall.";
            foot = wallFoot;
            float level = foot + stairs.Raises;
            HashSet<string>[,] pictures = PicturesByTile();
            bool Top(int nx, int nz) => MapFile.OnMap(nx, nz) && (GroundAt(nx, nz) ?? float.NegativeInfinity) >= level - 0.02f;
            bool Raised(int nx, int nz) => !MapFile.OnMap(nx, nz) || Top(nx, nz)
                                           || (pictures[nx, nz].Any(cliff.Edges.Contains) && WallTop(cliff, nx, nz) >= level - 0.02f)
                                           || (pictures[nx, nz].Any(stairs.Edges.Contains) && WallTop(stairs, nx, nz) >= level - 0.02f);
            int mask = EdgeKit.Mask((dx, dz) => Raised(x + dx, z + dz));
            uphill = new[] { (0, -1), (0, 1), (1, 0), (-1, 0) }.FirstOrDefault(d => Top(x + d.Item1, z + d.Item2) && !Raised(x - d.Item1, z - d.Item2));
            if (uphill == (0, 0)) return "Stairs need high ground on one side and low ground on the other.";
            Brush step = stairs.For(mask);
            if (step == null) return "This game's maps have no stairs facing that way.";
            List<(int x, int z)> filled = new List<(int x, int z)>();
            if (Put(step, x, z, filled, foot, false) is string whynot) return whynot;
            set.AddRange(filled.Select(f => (f.x, f.z, step.Collision, step.Type)));
            return null;
        }

        public string Slope(Brush ground, EdgeKit cliff, int x, int z, List<(int x, int z, byte collision, byte type)> set,
                            out float foot, out (int x, int z) uphill)
        {
            foot = float.NaN;
            uphill = (0, 0);
            if (ground == null) return "This map has no plain ground to slope.";
            if (WallFoot(cliff, x, z) is not float wallFoot) return "Slopes go on a cliff wall.";
            foot = wallFoot;
            float level = foot + cliff.Raises, w = MapTileset.TileWidth;
            bool Top(int nx, int nz) => MapFile.OnMap(nx, nz) && (GroundAt(nx, nz) ?? float.NegativeInfinity) >= level - 0.02f;
            uphill = new[] { (0, -1), (0, 1), (1, 0), (-1, 0) }.FirstOrDefault(d => Top(x + d.Item1, z + d.Item2) && !Top(x - d.Item1, z - d.Item2));
            if (uphill == (0, 0)) return "Slopes need high ground on one side and low ground on the other.";
            (int ux, int uz) = uphill;
            float Up(float cx, float cz) => cliff.Raises * Math.Clamp(ux > 0 ? cx / w : ux < 0 ? 1 - cx / w : uz > 0 ? cz / w : 1 - cz / w, 0f, 1f);
            Brush tilted = new Brush
            {
                Ground = 0f,
                Collision = ground.Collision,
                Type = ground.Type,
                Pieces = ground.Pieces.Select(p => p.With(p.Corners.Select(c => (c.x, c.y + Up(c.x, c.z), c.z)).ToArray())).ToList(),
            };
            List<(int x, int z)> filled = new List<(int x, int z)>();
            if (Put(tilted, x, z, filled, foot, false) is string whynot) return whynot;
            set.AddRange(filled.Select(f => (f.x, f.z, ground.Collision, ground.Type)));
            return null;
        }


        private float? WallFoot(EdgeKit kit, int x, int z)
        {
            Brush tile = Take(x, z);
            float w = MapTileset.TileWidth;
            bool Within(Brush.Piece p) => p.Corners.Average(c => c.x) is float cx && cx > 0.01f && cx < w - 0.01f
                                          && p.Corners.Average(c => c.z) is float cz && cz > 0.01f && cz < w - 0.01f;
            List<float> ys = tile.Pieces.Where(p => kit.Edges.Contains(p.Picture) && Within(p)).SelectMany(p => p.Corners).Select(c => c.y + tile.Ground).ToList();
            return ys.Count == 0 || ys.Max() - ys.Min() < kit.Raises * 0.5f ? null : ys.Min();
        }

        private float WallTop(EdgeKit kit, int x, int z)
        {
            Brush tile = Take(x, z);
            return tile.Pieces.Where(p => kit.Edges.Contains(p.Picture)).SelectMany(p => p.Corners).Select(c => c.y + tile.Ground).DefaultIfEmpty(float.NaN).Max();
        }
    }
}
