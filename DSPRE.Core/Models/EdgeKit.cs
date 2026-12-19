using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.Models
{
    /// <summary>Ground with edges, such as a path or a pond, learned from the loaded maps.</summary>
    public sealed class EdgeKit
    {
        public string Name { get; }
        public IReadOnlyList<string> Core { get; }
        public IReadOnlyList<string> Edges { get; }

        public MapPaint.Brush Middle { get; private set; }

        private readonly Dictionary<int, MapPaint.Brush> _edges = new Dictionary<int, MapPaint.Brush>();
        private readonly Dictionary<int, MapPaint.Brush> _rings = new Dictionary<int, MapPaint.Brush>();

        /// <summary>A tile beside water holding its bank (Pt ponds), ground only, or null.</summary>
        public MapPaint.Brush RingFor(int mask) => mask != 0 && _rings.TryGetValue(mask, out MapPaint.Brush b) ? b : null;

        public bool RingsCarry(string picture) => _rings.Values.Any(b => b.Pieces.Any(p => p.Picture == picture));

        public IReadOnlyDictionary<int, (int seen, int share)> Patterns => _patterns;
        private readonly Dictionary<int, (int seen, int share)> _patterns = new Dictionary<int, (int seen, int share)>();
        private readonly Dictionary<int, List<(MapPaint.Brush brush, int seen)>> _variants = new Dictionary<int, List<(MapPaint.Brush brush, int seen)>>();

        public IReadOnlyList<(MapPaint.Brush brush, int seen)> VariantsFor(int mask)
            => _variants.TryGetValue(mask, out List<(MapPaint.Brush brush, int seen)> found) ? found
                : For(mask) is MapPaint.Brush only ? new List<(MapPaint.Brush brush, int seen)> { (only, 0) } : new List<(MapPaint.Brush brush, int seen)>();

        private List<(MapPaint.Brush brush, int seen)> Variants(Dictionary<string, (int count, MapPaint.Brush brush)> votes, MapPaint.Brush chosen)
        {
            return votes.Values.Where(v => _common(v.brush)).GroupBy(v => Look(v.brush))
                .Select(g => (brush: g.Any(v => v.brush == chosen) ? chosen : g.OrderByDescending(v => v.count).First().brush, seen: g.Sum(v => v.count)))
                .OrderByDescending(v => v.brush == chosen).ThenByDescending(v => v.seen).Take(8).ToList();
        }

        private static readonly int[] Dx = { 0, 1, 1, 1, 0, -1, -1, -1 };
        private static readonly int[] Dz = { -1, -1, 0, 1, 1, 1, 0, -1 };

        public EdgeKit(string name, IReadOnlyList<string> core, IReadOnlyList<string> edges) { Name = name; Core = core; Edges = edges; }

        public IReadOnlyCollection<byte> Types { get; init; }

        public IReadOnlyCollection<string> Under { get; init; } = new string[0];

        /// <summary>A cliff's height per level; its edges are walls. Zero for paths and water.</summary>
        public float Raises { get; init; }

        public bool Walkable { get; init; }

        public bool Lowers { get; private set; }

        public EdgeKit Lowering(string name)
        {
            EdgeKit down = new EdgeKit(name, Core, Edges) { Types = Types, Under = Under, Raises = Raises, Walkable = Walkable, Lowers = true };
            foreach (KeyValuePair<int, MapPaint.Brush> e in _edges) down._edges[e.Key] = e.Value;
            foreach (KeyValuePair<int, (int seen, int share)> p in _patterns) down._patterns[p.Key] = p.Value;
            foreach (KeyValuePair<int, List<(MapPaint.Brush brush, int seen)>> v in _variants) down._variants[v.Key] = v.Value;
            down.Middle = Middle;
            down._others = _others;
            down._common = _common;
            return down;
        }

        public bool TwoWide => Raises == 0 && new[] { 0x44, 0x11 }.All(m => For(m) is MapPaint.Brush b && !b.Pieces.Any(p => Edges.Contains(p.Picture)))
            && _edges.ContainsKey(0x7C) && _edges.ContainsKey(0xC7);

        public bool IsKind(MapPaint.Brush tile) => tile.Pieces.Any(p => Core.Contains(p.Picture) || Edges.Contains(p.Picture));

        public bool IsKind(IEnumerable<string> pictures, byte? type)
            => pictures.Any(p => Core.Contains(p) || Edges.Contains(p)) && (Types == null || type == null || Types.Contains(type.Value))
               && !(pictures.Any(_others.Contains) && !pictures.Any(Core.Contains));

        // A river bank shares the sea's type and bank picture; its river water marks it as the river's.
        private HashSet<string> _others = new HashSet<string>();

        private bool IsPlain(MapPaint.Brush tile) => tile.Pieces.Any(p => Core.Contains(p.Picture)) && tile.Pieces.All(p => Core.Contains(p.Picture) || Under.Contains(p.Picture));

        // Heights are kept against the nearest ground around, so water stays below its banks.
        private static float Rim(MapPaint paint, bool[,] kind, int x, int z)
        {
            for (int d = 1; d <= 4; d++)
            {
                List<float> around = new List<float>();
                for (int nz = z - d; nz <= z + d; nz++)
                    for (int nx = x - d; nx <= x + d; nx++)
                    {
                        if (Math.Max(Math.Abs(nx - x), Math.Abs(nz - z)) != d) continue;
                        if (!MapFile.OnMap(nx, nz) || kind[nx, nz]) continue;
                        if (paint.GroundAt(nx, nz) is float g) around.Add(g);
                    }
                if (MapPaint.Median(around) is float usual) return usual;
            }
            return float.NaN;
        }

        private sealed class Depth
        {
            public readonly Dictionary<int, Dictionary<string, (int count, MapPaint.Brush brush)>> Seen = new Dictionary<int, Dictionary<string, (int, MapPaint.Brush)>>();
            public readonly Dictionary<string, (int count, MapPaint.Brush brush)> Middles = new Dictionary<string, (int, MapPaint.Brush)>();
            public readonly Dictionary<int, Dictionary<string, (int count, MapPaint.Brush brush)>> Rings = new Dictionary<int, Dictionary<string, (int, MapPaint.Brush)>>();
            public int Maps, Tiles, Dressed, Rims;
        }

        private readonly Dictionary<int, Depth> _depths = new Dictionary<int, Depth>();

        private Func<MapPaint.Brush, bool> _common = _ => true;


        public static List<EdgeKit> LearnAll(IReadOnlyList<EdgeKit> kits, IEnumerable<(byte[] model, byte[,] collisions, byte[,] types)> maps)
        {
            foreach (EdgeKit kit in kits)
                kit._others = new HashSet<string>(kits.Where(k => k != kit).SelectMany(k => k.Core).Except(kit.Core));
            System.Threading.Tasks.Parallel.ForEach(maps, map =>
            {
                (byte[] model, byte[,] collisions, byte[,] types) = map;
                MapPaint paint = MapPaint.Read(model, out _);
                if (paint == null) return;
                HashSet<string> names = new HashSet<string>(paint.Mesh.Pictures.Select(p => p.Name));
                HashSet<string>[,] pictures = null;
                foreach (EdgeKit kit in kits)
                {
                    if (!kit.Core.Concat(kit.Edges).Any(names.Contains)) continue;
                    pictures ??= paint.PicturesByTile();
                    kit.LearnFrom(paint, pictures, collisions, types);
                }
            });
            foreach (EdgeKit kit in kits) kit.Finish();
            return kits.Where(k => k.Middle != null || k._edges.Count > 0).ToList();
        }

        private static bool Moves(byte type) => ROMFiles.TilePermissions.MovesThePlayer(type, RomInfo.GameFamily);

        private void LearnFrom(MapPaint paint, HashSet<string>[,] pictures, byte[,] collisions, byte[,] types)
        {
            if (Raises > 0) { LearnWalls(paint, pictures, collisions, types); return; }
            HashSet<string> own = new HashSet<string>(Core.Concat(Edges));
            bool[,] kind = new bool[MapPaint.Size, MapPaint.Size];
            for (int z = 0; z < MapPaint.Size; z++)
                for (int x = 0; x < MapPaint.Size; x++) kind[x, z] = IsKind(pictures[x, z], Moves(types[z, x]) ? null : types[z, x]);
            List<(int mask, MapPaint.Brush tile)> found = new List<(int, MapPaint.Brush)>();
            List<float> tops = new List<float>();
            for (int z = 1; z < MapPaint.Size - 1; z++)
                for (int x = 1; x < MapPaint.Size - 1; x++)
                {
                    if (!kind[x, z] || Moves(types[z, x])) continue;
                    int mask = Mask((dx, dz) => kind[x + dx, z + dz]);
                    if (mask == 255 && !pictures[x, z].All(p => Core.Contains(p) || Under.Contains(p))) continue;
                    float rim = Rim(paint, kind, x, z);
                    if (float.IsNaN(rim)) continue;
                    MapPaint.Brush tile = paint.Take(x, z);
                    if (mask == 255 && !IsPlain(tile)) continue;
                    if (tile.Pieces.Count == 0 || tile.Pieces.Any(p => p.Picture == null)) continue;
                    if (tile.Pieces.Any(p => !own.Contains(p.Picture) && !Under.Contains(p.Picture) && !p.IsFlat())) continue;
                    Rebase(tile, rim, collisions[z, x], types[z, x]);
                    tops.Add(tile.Pieces.SelectMany(p => p.Corners).Max(c => c.y));
                    found.Add((mask, tile));
                }
            if (found.Count == 0) return;
            // Banks of several heights give one river several levels: keep the usual one.
            string gauge = Core.OrderByDescending(c => found.Count(f => !float.IsNaN(Level(f.tile, c)))).FirstOrDefault();
            if (gauge != null && MapPaint.Median(found.Select(f => Level(f.tile, gauge)).Where(w => !float.IsNaN(w))) is float usual)
            {
                found = found.Where(f => float.IsNaN(Level(f.tile, gauge)) || Math.Abs(Level(f.tile, gauge) - usual) < 0.02f).ToList();
            }
            int depthKey = (int)Math.Round(MapPaint.Median(tops).Value * 16);
            List<(int mask, MapPaint.Brush tile)> rings = LearnRings(paint, pictures, kind, own, collisions, types);
            lock (_depths) Add(depthKey, found, rings);
        }

        public float LevelWithMiddle(MapPaint.Brush tile)
        {
            if (Middle == null) return 0f;
            // Measured on the same picture: a Platinum bank holds only the pond's bed, not its surface.
            foreach (string picture in Core.OrderByDescending(c => Level(Middle, c)))
            {
                float want = Level(Middle, picture), have = Level(tile, picture);
                if (!float.IsNaN(want) && !float.IsNaN(have)) return Math.Abs(want - have) > 0.7f ? 0f : want - have;
            }
            return 0f;
        }

        private static float Level(MapPaint.Brush tile, string picture) => tile.LevelOf(picture) ?? float.NaN;

        private void Rebase(MapPaint.Brush tile, float rim, byte collision, byte type)
        {
            foreach (MapPaint.Brush.Piece piece in tile.Pieces)
            {
                piece.Anchored = Core.Contains(piece.Picture);
                for (int c = 0; c < piece.Corners.Length; c++)
                    piece.Corners[c] = (piece.Corners[c].x, piece.Corners[c].y + tile.Ground - rim, piece.Corners[c].z);
            }
            tile.Collision = collision;
            tile.Type = type;
            tile.Ground = rim;
        }

        // Tiles at or above a wall's top are raised; plain tops beside walls make the middle.
        private void LearnWalls(MapPaint paint, HashSet<string>[,] pictures, byte[,] collisions, byte[,] types)
        {
            const int n = MapPaint.Size;
            float[,] foot = new float[n, n], top = new float[n, n];
            MapPaint.Brush[,] walls = new MapPaint.Brush[n, n];
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    foot[x, z] = top[x, z] = float.NaN;
                    if (!pictures[x, z].Any(Edges.Contains)) continue;
                    MapPaint.Brush tile = paint.Take(x, z);
                    List<float> ys = tile.Pieces.Where(p => Edges.Contains(p.Picture)).SelectMany(p => p.Corners).Select(c => c.y + tile.Ground).ToList();
                    if (ys.Count == 0) continue;
                    foot[x, z] = ys.Min();
                    top[x, z] = ys.Max();
                    walls[x, z] = tile;
                }
            float?[,] ground = new float?[n, n];
            bool[,] known = new bool[n, n];
            float Height(int x, int z)
            {
                if (!float.IsNaN(top[x, z])) return top[x, z];
                if (!known[x, z]) { ground[x, z] = paint.GroundAt(x, z); known[x, z] = true; }
                return ground[x, z] ?? float.NaN;
            }
            List<(int mask, MapPaint.Brush tile)> found = new List<(int, MapPaint.Brush)>();
            HashSet<string> own = new HashSet<string>(Edges);
            for (int z = 1; z < n - 1; z++)
                for (int x = 1; x < n - 1; x++)
                {
                    MapPaint.Brush tile = walls[x, z];
                    if (tile == null || Moves(types[z, x]) || top[x, z] - foot[x, z] < Raises * 0.9f) continue;
                    if (Walkable && TilePermissions.IsBlocked(collisions[z, x])) continue;
                    float level = foot[x, z] + Raises;
                    int mask = Mask((dx, dz) => Height(x + dx, z + dz) >= level - 0.02f);
                    if (mask == 255 || mask == 0) continue;
                    if (tile.Pieces.Any(p => p.Picture == null || (!own.Contains(p.Picture) && !p.IsFlat()))) continue;
                    Rebase(tile, foot[x, z], collisions[z, x], types[z, x]);
                    found.Add((mask, tile));
                    for (int dz = -1; dz <= 1 && !Walkable; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int tx = x + dx, tz = z + dz;
                            if (tx < 1 || tz < 1 || tx >= n - 1 || tz >= n - 1 || walls[tx, tz] != null || Moves(types[tz, tx])
                                || Height(tx, tz) < level - 0.02f) continue;
                            if (Mask((ex, ez) => Height(tx + ex, tz + ez) >= level - 0.02f) != 255) continue;
                            MapPaint.Brush plain = paint.Take(tx, tz);
                            if (plain.Pieces.Count == 0 || plain.Pieces.Any(p => p.Picture == null || !p.IsFlat())) continue;
                            Rebase(plain, foot[x, z], collisions[tz, tx], types[tz, tx]);
                            found.Add((255, plain));
                        }
                }
            if (found.Count == 0) return;
            lock (_depths) Add((int)Math.Round(Raises * 16), found, new List<(int mask, MapPaint.Brush tile)>());
        }

        private List<(int mask, MapPaint.Brush tile)> LearnRings(MapPaint paint, HashSet<string>[,] pictures, bool[,] kind, HashSet<string> own,
                                                                 byte[,] collisions, byte[,] types)
        {
            List<(int mask, MapPaint.Brush tile)> rings = new List<(int mask, MapPaint.Brush tile)>();
            for (int z = 1; z < MapPaint.Size - 1; z++)
                for (int x = 1; x < MapPaint.Size - 1; x++)
                {
                    if (kind[x, z] || Moves(types[z, x]) || !pictures[x, z].Any(Edges.Contains)) continue;
                    int mask = Mask((dx, dz) => kind[x + dx, z + dz]);
                    if (mask == 0 || paint.GroundAt(x, z) is not float ground) continue;
                    MapPaint.Brush tile = paint.Take(x, z);
                    if (tile.Pieces.Any(p => p.Picture == null || (!own.Contains(p.Picture) && !p.IsFlat()))) continue;
                    Rebase(tile, ground, collisions[z, x], types[z, x]);
                    rings.Add((mask, tile));
                }
            return rings;
        }

        private void Add(int depthKey, List<(int mask, MapPaint.Brush tile)> found, List<(int mask, MapPaint.Brush tile)> rings)
        {
            if (!_depths.TryGetValue(depthKey, out Depth depth)) _depths[depthKey] = depth = new Depth();
            depth.Maps++;
            depth.Tiles += found.Count;
            depth.Dressed += found.Count(f => f.mask != 255 && f.tile.Pieces.Any(p => Edges.Contains(p.Picture)));
            depth.Rims += found.Count(f => f.mask != 255);
            foreach ((int mask, MapPaint.Brush tile) in found)
            {
                Dictionary<string, (int count, MapPaint.Brush brush)> into = mask == 255 ? depth.Middles
                    : depth.Seen.TryGetValue(mask, out Dictionary<string, (int, MapPaint.Brush)> d) ? d : depth.Seen[mask] = new Dictionary<string, (int, MapPaint.Brush)>();
                string key = Signature(tile) + $"#{tile.Collision:X2}{tile.Type:X2}";
                into[key] = into.TryGetValue(key, out (int count, MapPaint.Brush brush) had) ? (had.count + 1, had.brush) : (1, tile);
            }
            foreach ((int mask, MapPaint.Brush tile) in rings)
            {
                if (!depth.Rings.TryGetValue(mask, out Dictionary<string, (int count, MapPaint.Brush brush)> into)) depth.Rings[mask] = into = new Dictionary<string, (int, MapPaint.Brush)>();
                string key = Signature(tile) + $"#{tile.Collision:X2}{tile.Type:X2}";
                into[key] = into.TryGetValue(key, out (int count, MapPaint.Brush brush) had) ? (had.count + 1, had.brush) : (1, tile);
            }
        }

        private void Finish()
        {
            // Shores draw the edge pictures, unlike sea meeting rocks; deeper banks leave a hole.
            bool water = Types != null && Types.Any(t => TilePermissions.IsSurfWater(t, RomInfo.GameFamily));
            IEnumerable<KeyValuePair<int, Depth>> shores = _depths.Where(d => water && d.Value.Rims > 0 && d.Value.Dressed * 2 >= d.Value.Rims);
            Depth chosen = shores.Where(d => d.Key >= -2 && d.Key <= 1).OrderByDescending(d => d.Value.Dressed).ThenBy(d => d.Key)
                .Concat(shores.OrderByDescending(d => d.Value.Dressed).ThenBy(d => d.Key))
                .Concat(_depths.OrderByDescending(d => d.Value.Tiles).ThenBy(d => d.Key)).Select(d => d.Value).FirstOrDefault();
            if (chosen == null) return;
            HashSet<string> own = new HashSet<string>(Core.Concat(Edges));
            Dictionary<string, int> borrowed = new Dictionary<string, int>();
            foreach ((int count, MapPaint.Brush brush) vote in chosen.Seen.Values.SelectMany(d => d.Values).Concat(chosen.Middles.Values))
                foreach (string picture in vote.brush.Pieces.Select(p => p.Picture).Where(p => !own.Contains(p)).Distinct())
                    borrowed[picture] = borrowed.GetValueOrDefault(picture) + vote.count;
            _common = b => b.Pieces.Select(p => p.Picture).Where(p => !own.Contains(p)).All(p => borrowed.GetValueOrDefault(p) * 10 >= chosen.Tiles);
            Middle = chosen.Middles.Count == 0 ? null : Commonest(chosen.Middles, null).brush;
            Dictionary<string, float> levels = Middle == null ? null : Levels(Middle);
            foreach (KeyValuePair<int, Dictionary<string, (int count, MapPaint.Brush brush)>> kv in chosen.Seen)
            {
                (int count, MapPaint.Brush brush) top = Commonest(kv.Value, levels);
                if (top.brush == null) continue;
                _edges[kv.Key] = top.brush;
                _variants[kv.Key] = Variants(kv.Value, top.brush);
                int total = kv.Value.Values.Sum(v => v.count);
                _patterns[kv.Key] = (total, 100 * top.count / total);
            }
            string under = chosen.Rings.Values.SelectMany(d => d.Values).SelectMany(v => v.brush.Pieces.Select(p => p.Picture).Where(p => !own.Contains(p)).Distinct()
                .Select(p => (p, v.count))).GroupBy(t => t.p).OrderByDescending(g => g.Sum(t => t.count)).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault();
            bool Bare(MapPaint.Brush b) => b.Pieces.All(p => own.Contains(p.Picture) || p.Picture == under);
            foreach (KeyValuePair<int, Dictionary<string, (int count, MapPaint.Brush brush)>> kv in chosen.Rings)
                if (kv.Value.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Value).Where(v => !water || Hugs(kv.Key, v.brush, Edges))
                        .OrderByDescending(v => _common(v.brush)).ThenByDescending(v => Bare(v.brush))
                        .ThenByDescending(v => v.count).FirstOrDefault().brush is MapPaint.Brush ring) _rings[kv.Key] = ring;
            if (water) Lend();
            foreach (Depth other in shores.Select(d => d.Value).Where(d => d != chosen).OrderByDescending(d => d.Dressed))
                foreach (KeyValuePair<int, Dictionary<string, (int count, MapPaint.Brush brush)>> kv in other.Seen.Where(kv => !_edges.ContainsKey(kv.Key)))
                    if (Commonest(kv.Value, null).brush is MapPaint.Brush lent && lent.Pieces.Any(p => Edges.Contains(p.Picture))) _edges[kv.Key] = lent;
        }

        private Dictionary<string, float> Levels(MapPaint.Brush tile)
            => tile.Pieces.Where(p => Core.Contains(p.Picture) && p.IsFlat())
                .GroupBy(p => p.Picture).ToDictionary(g => g.Key, g => g.Max(p => p.Corners[0].y));

        private (int count, MapPaint.Brush brush) Commonest(Dictionary<string, (int count, MapPaint.Brush brush)> votes, Dictionary<string, float> levels)
        {
            // Copies of one tile differ in small ways between maps, so the most common version wins
            static string Make(MapPaint.Brush b) => string.Join(",", b.Pieces.GroupBy(p => p.Picture).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key + g.Count()));
            Dictionary<string, int> makes = votes.Values.GroupBy(v => Make(v.brush)).ToDictionary(g => g.Key, g => g.Sum(v => v.count));
            List<KeyValuePair<string, (int count, MapPaint.Brush brush)>> ranked = votes.OrderByDescending(v => Types == null || Types.Contains(v.Value.brush.Type))
                .ThenByDescending(v => makes[Make(v.Value.brush)])
                .ThenByDescending(v => v.Value.count).ThenBy(v => v.Key, StringComparer.Ordinal).ToList();
            bool Fits(MapPaint.Brush tile) => levels == null
                || Levels(tile).All(l => !levels.TryGetValue(l.Key, out float want) || Math.Abs(want - l.Value) < 0.01f);
            (int count, MapPaint.Brush brush)[] usual = ranked.Select(v => v.Value).Where(v => _common(v.brush)).ToArray();
            if (usual.Length == 0) return (0, null);
            return usual.FirstOrDefault(v => Fits(v.brush)) is { brush: not null } fit ? fit : usual[0];
        }

        public IEnumerable<(string picture, string colours)> Pictures()
            => _edges.Values.Append(Middle).Where(b => b != null).SelectMany(b => b.Pieces).Select(p => (p.Picture, p.Colours)).Distinct();

        public static int Mask(Func<int, int, bool> kind)
        {
            int mask = 0;
            for (int k = 0; k < 8; k++) if (kind(Dx[k], Dz[k])) mask |= 1 << k;
            return mask;
        }

        public static string Look(MapPaint.Brush b) => string.Join("|", b.Pieces.OrderBy(p => p.Picture, StringComparer.Ordinal).Select(p => p.Picture + ":"
            + string.Join(",", p.PictureMovedBy(-b.X0, -b.Z0).Select(c => $"{Math.Round(c.s / 8)},{Math.Round(c.t / 8)}").OrderBy(s => s, StringComparer.Ordinal))));

        // Compared as if at the map's origin, so a repeating texture matches at any spot.
        public static string Signature(MapPaint.Brush tile)
            => string.Join("|", tile.Pieces.OrderBy(p => p.Picture, StringComparer.Ordinal).Select(p => p.Picture + ":" + string.Join(";",
                p.Corners.Zip(p.PictureMovedBy(-tile.X0, -tile.Z0)).Select(c => $"{c.First.x:0.000},{c.First.y:0.000},{c.First.z:0.000},{c.Second.s:0},{c.Second.t:0}"))));

        // Unseen patterns: same sides and most corners, else straight edges joined (thin water).
        public MapPaint.Brush For(int mask)
        {
            if (mask == 255) return Middle;
            if (_edges.TryGetValue(mask, out MapPaint.Brush exact)) return exact;
            const int Sides = 0b01010101;
            MapPaint.Brush best = null;
            int bestScore = -1;
            foreach (KeyValuePair<int, MapPaint.Brush> kv in _edges)
            {
                if ((kv.Key & Sides) != (mask & Sides)) continue;
                int score = 8 - System.Numerics.BitOperations.PopCount((uint)(kv.Key ^ mask));
                if (score > bestScore) { bestScore = score; best = kv.Value; }
            }
            return best ?? Built(mask) ?? Middle;
        }

        private void Lend()
        {
            const int Sides = 0x55;
            static int Bits(int v) => System.Numerics.BitOperations.PopCount((uint)v);
            Dictionary<int, MapPaint.Brush> lent = new Dictionary<int, MapPaint.Brush>();
            for (int mask = 1; mask < 256; mask++)
                if (!_rings.ContainsKey(mask) && _rings.Where(r => (r.Key & Sides) == (mask & Sides) && Hugs(mask, r.Value, Edges))
                        .OrderBy(r => Bits(r.Key ^ mask)).ThenBy(r => r.Key).FirstOrDefault().Value is MapPaint.Brush near) lent[mask] = near;
            foreach (KeyValuePair<int, MapPaint.Brush> kv in lent) _rings[kv.Key] = kv.Value;
        }

        // Shore pieces stay within 3/4 tile of the water: a whole-side bank juts past a corner.
        private static bool Hugs(int mask, MapPaint.Brush ring, IReadOnlyList<string> banks)
        {
            const float Slack = 0.001f;
            float half = MapTileset.TileWidth / 2, reach = MapTileset.TileWidth / 4 + Slack;
            bool On(int k, float x, float z) => (mask & (1 << k)) != 0 && Dx[k] * (x - half) >= -reach && Dz[k] * (z - half) >= -reach;
            return ring.Pieces.Where(p => banks.Contains(p.Picture)).All(p => p.Corners.All(c => Enumerable.Range(0, 8).Any(k => On(k, c.x, c.z))));
        }

        private static readonly (int bit, int straight, int dx, int dz)[] OpenSides = { (0, 0x7C, 0, -1), (2, 0xF1, 1, 0), (4, 0xC7, 0, 1), (6, 0x1F, -1, 0) };

        private MapPaint.Brush Built(int mask)
        {
            List<(int bit, int straight, int dx, int dz)> open = OpenSides.Where(o => (mask & (1 << o.bit)) == 0 && _edges.ContainsKey(o.straight)).ToList();
            if (open.Count < 2) return null;
            MapPaint.Brush first = _edges[open[0].straight];
            float half = MapTileset.TileWidth / 2;
            List<MapPaint.Brush.Piece> pieces = new List<MapPaint.Brush.Piece>(first.Pieces);
            foreach ((int _, int straight, int dx, int dz) in open.Skip(1))
                pieces.AddRange(_edges[straight].Pieces.Where(p => Edges.Contains(p.Picture) && !p.IsFlat()
                    && (dx * (p.Corners.Average(c => c.x) - half) > 0.01f || dz * (p.Corners.Average(c => c.z) - half) > 0.01f)));
            return new MapPaint.Brush { Pieces = pieces, Ground = first.Ground, Collision = first.Collision, Type = first.Type, X0 = first.X0, Z0 = first.Z0 };
        }
    }
}
