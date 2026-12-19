using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.Models
{
    /// <summary>Edits a map model in place; only faces over painted tiles are cut.</summary>
    public sealed partial class MapPaint
    {
        /// <summary>A tile's set of texture names as one key.</summary>
        public static string PictureKey(IEnumerable<string> pictures)
            => pictures == null ? "" : string.Join("+", pictures.Where(p => !string.IsNullOrEmpty(p)).Distinct().OrderBy(p => p, StringComparer.Ordinal));

        public static float? Median(IEnumerable<float> values)
        {
            List<float> sorted = values.OrderBy(v => v).ToList();
            return sorted.Count == 0 ? null : sorted[sorted.Count / 2];
        }

        public const int Size = MapFile.MapSize;

        public MapMesh Mesh { get; private set; }

        private readonly bool[] _painted = new bool[Size * Size];

        public List<(int x, int z)> TreesTaken { get; } = new List<(int x, int z)>();

        /// <summary>Squares under a taken tree's canopy, past its footing.</summary>
        public List<(int x, int z)> CanopyTaken { get; } = new List<(int x, int z)>();

        private MapPaint(MapMesh mesh) { Mesh = mesh; }

        public static MapPaint Read(byte[] model, out string whynot)
        {
            MapMesh mesh = MapMesh.Read(model, out whynot);
            return mesh == null ? null : new MapPaint(mesh);
        }


        public static int TileOf(float at)
            => Math.Clamp((int)Math.Floor((at + MapTileset.HalfMap) / MapTileset.TileWidth), 0, Size - 1);

        // The outer tiles reach past the map edge, so geometry hanging over it stays with them.
        public static float LowEdge(int tile) => tile == 0 ? float.NegativeInfinity : -MapTileset.HalfMap + tile * MapTileset.TileWidth;
        public static float HighEdge(int tile) => tile == Size - 1 ? float.PositiveInfinity : -MapTileset.HalfMap + (tile + 1) * MapTileset.TileWidth;

        public (int x0, int x1, int z0, int z1) TilesUnder(MapMesh.Face face, float inset = 0)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (int c in face.Corners)
            {
                MapMesh.Vertex v = Mesh.Vertices[c];
                minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
                minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);
            }
            if (maxX - minX > 2 * inset) { minX += inset; maxX -= inset; }
            if (maxZ - minZ > 2 * inset) { minZ += inset; maxZ -= inset; }
            int x0 = TileOf(minX), z0 = TileOf(minZ);
            return (x0, Math.Max(x0, TileOf(maxX - 1e-5f)), z0, Math.Max(z0, TileOf(maxZ - 1e-5f)));
        }

        public int Clear(IEnumerable<(int x, int z)> tiles)
        {
            HashSet<int> now = new HashSet<int>();
            foreach ((int x, int z) in tiles)
                if (MapFile.OnMap(x, z)) { now.Add(z * Size + x); _painted[z * Size + x] = true; }
            if (now.Count == 0) return 0;

            int changed = 0;
            foreach (Tree tree in SingleTrees().Where(t => t.Footing.Any(f => now.Contains(f.z * Size + f.x))))
            {
                foreach (MapMesh.Face face in tree.Faces) Mesh.Replace(face, Array.Empty<MapMesh.Face>());
                TreesTaken.AddRange(tree.Footing.Where(f => !TreesTaken.Contains(f)));
                changed++;
            }
            foreach (MapMesh.Face face in Mesh.Faces.ToList())
            {
                if (IsTree(face)) { if (IsTreeRow(face) && ClearTree(face, now)) changed++; continue; }
                (int x0, int x1, int z0, int z1) = TilesUnder(face);
                bool touched = false, allPainted = true;
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        touched |= now.Contains(z * Size + x);
                        allPainted &= _painted[z * Size + x];
                    }
                if (!touched) continue;
                changed++;
                if (allPainted) { Mesh.Replace(face, Array.Empty<MapMesh.Face>()); continue; }
                List<MapMesh.Face> parts = new List<MapMesh.Face>();
                foreach ((int rx0, int rx1, int rz0, int rz1) in Unpainted(x0, x1, z0, z1))
                    parts.AddRange(FaceCut.InsideBox(Mesh, face, LowEdge(rx0), HighEdge(rx1), LowEdge(rz0), HighEdge(rz1)));
                Mesh.Replace(face, parts);
            }
            return changed;
        }

        public int ClearPicture(int x, int z, string picture)
        {
            int changed = 0;
            foreach (MapMesh.Face face in Mesh.Faces.ToList())
            {
                if (face.Material < 0 || Mesh.NameOfPicture(Mesh.PictureFor(face.Material)) != picture) continue;
                (int x0, int x1, int z0, int z1) = TilesUnder(face);
                if (x < x0 || x > x1 || z < z0 || z > z1) continue;
                changed++;
                List<MapMesh.Face> parts = new List<MapMesh.Face>();
                foreach ((int rx0, int rx1, int rz0, int rz1) in Rectangles(x0, x1, z0, z1, (tx, tz) => tx != x || tz != z))
                    parts.AddRange(FaceCut.InsideBox(Mesh, face, LowEdge(rx0), HighEdge(rx1), LowEdge(rz0), HighEdge(rz1)));
                Mesh.Replace(face, parts);
            }
            return changed;
        }

        // The floor under trees (tshadow, tree01_un) is ground.
        public bool IsTree(MapMesh.Face face) => IsTreePicture(face.Material < 0 ? null : Mesh.NameOfPicture(Mesh.PictureFor(face.Material)));

        public static bool IsTreePicture(string picture) => MapPictureNames.IsTree(picture, RomInfo.GameFamily);

        // Rows are cut between trees; any other tree picture is one tree.
        public bool IsTreeRow(MapMesh.Face face) => MapPictureNames.IsTreeRow(Mesh.NameOfPicture(Mesh.PictureFor(face.Material)), RomInfo.GameFamily);

        private bool BlockPainted(int bx, int bz, Func<int, bool> painted)
        {
            for (int z = bz * 2; z <= Math.Min(Size - 1, bz * 2 + 1); z++)
                for (int x = bx * 2; x <= Math.Min(Size - 1, bx * 2 + 1); x++)
                    if (painted(z * Size + x)) return true;
            return false;
        }

        private static float BlockEdge(int block, int last) => block <= 0 ? float.NegativeInfinity
            : block > last ? float.PositiveInfinity : -MapTileset.HalfMap + block * 2 * MapTileset.TileWidth;

        private (bool alongX, int bx, int bz, int from, int to) RowBlocks(MapMesh.Face face)
        {
            float minX = face.Corners.Min(c => Mesh.Vertices[c].X), maxX = face.Corners.Max(c => Mesh.Vertices[c].X);
            float minZ = face.Corners.Min(c => Mesh.Vertices[c].Z), maxZ = face.Corners.Max(c => Mesh.Vertices[c].Z);
            bool alongX = maxX - minX >= maxZ - minZ;
            return (alongX, TileOf((minX + maxX) / 2) / 2, TileOf((minZ + maxZ) / 2) / 2,
                    TileOf(alongX ? minX : minZ) / 2, TileOf((alongX ? maxX : maxZ) - 1e-5f) / 2);
        }

        private bool ClearTree(MapMesh.Face face, HashSet<int> now)
        {
            (bool alongX, int bx, int bz, int from, int to) = RowBlocks(face);
            int last = Size / 2 - 1;
            bool Gone(int b, Func<int, bool> painted) => alongX ? BlockPainted(b, bz, painted) : BlockPainted(bx, b, painted);
            if (!Enumerable.Range(from, to - from + 1).Any(b => Gone(b, now.Contains))) return false;
            List<MapMesh.Face> parts = new List<MapMesh.Face>();
            for (int b = from; b <= to; b++)
            {
                (int x, int z) block = alongX ? (b, bz) : (bx, b);
                if (Gone(b, now.Contains))
                    foreach ((int x, int z) tile in new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.Select(d => (block.x * 2 + d.Item1, block.z * 2 + d.Item2)))
                        if (tile.x < Size && tile.z < Size && !TreesTaken.Contains(tile)) TreesTaken.Add(tile);
                if (Gone(b, i => _painted[i])) continue;
                int end = b;
                while (end + 1 <= to && !Gone(end + 1, i => _painted[i])) end++;
                float lo = b == from ? float.NegativeInfinity : BlockEdge(b, last), hi = end == to ? float.PositiveInfinity : BlockEdge(end + 1, last);
                parts.AddRange(alongX
                    ? FaceCut.InsideBox(Mesh, face, lo, hi, float.NegativeInfinity, float.PositiveInfinity)
                    : FaceCut.InsideBox(Mesh, face, float.NegativeInfinity, float.PositiveInfinity, lo, hi));
                b = end;
            }
            Mesh.Replace(face, parts);
            return true;
        }

        private List<(int x0, int x1, int z0, int z1)> Unpainted(int x0, int x1, int z0, int z1)
            => Rectangles(x0, x1, z0, z1, (x, z) => !_painted[z * Size + x]);

        private static List<(int x0, int x1, int z0, int z1)> Rectangles(int x0, int x1, int z0, int z1, Func<int, int, bool> take)
        {
            List<(int x0, int x1, int z0, int z1)> done = new List<(int x0, int x1, int z0, int z1)>();
            Dictionary<(int, int), (int x0, int x1, int z0, int z1)> open = new Dictionary<(int, int), (int x0, int x1, int z0, int z1)>();
            for (int z = z0; z <= z1; z++)
            {
                Dictionary<(int, int), (int x0, int x1, int z0, int z1)> next = new Dictionary<(int, int), (int x0, int x1, int z0, int z1)>();
                for (int x = x0; x <= x1; x++)
                {
                    if (!take(x, z)) continue;
                    int end = x;
                    while (end + 1 <= x1 && take(end + 1, z)) end++;
                    next[(x, end)] = open.TryGetValue((x, end), out (int x0, int x1, int z0, int z1) run)
                        ? (run.x0, run.x1, run.z0, z) : (x, end, z, z);
                    open.Remove((x, end));
                    x = end;
                }
                done.AddRange(open.Values);
                open = next;
            }
            done.AddRange(open.Values);
            return done;
        }

        public byte[] Save(out string whynot) => Mesh.Save(out whynot);

        public sealed class Brush
        {
            /// <summary>The highest flat piece of the picture, or null.</summary>
            public float? LevelOf(string picture, float within = 0.01f)
                => Pieces.Where(p => p.Picture == picture && p.IsFlat(within)).Select(p => (float?)p.Corners[0].y).Max();

            public sealed class Piece
            {
                public string Picture, Colours, Look, MaterialName;
                public byte[] Record;
                public (float x, float y, float z)[] Corners;
                public (float s, float t)[] OnPicture;
                public int[] Colour, Normal;
                public bool[] ColourLast;
                public float PeriodS, PeriodT;
                public bool Anchored;

                public bool IsFlat(float within = 0.01f) => Corners.Max(c => c.y) - Corners.Min(c => c.y) < within;

                public Piece With((float x, float y, float z)[] corners)
                {
                    Piece copy = (Piece)MemberwiseClone();
                    copy.Corners = corners;
                    return copy;
                }

                public float[] Plane()
                {
                    for (int i = 0; i + 2 < Corners.Length; i++)
                    {
                        (float x, float y, float z) p = Corners[0], q = Corners[i + 1], r = Corners[i + 2];
                        float det = (q.x - p.x) * (r.z - p.z) - (r.x - p.x) * (q.z - p.z);
                        if (Math.Abs(det) < 1e-7f) continue;
                        float[] Solve(Func<int, float> uv)
                        {
                            float a = ((uv(i + 1) - uv(0)) * (r.z - p.z) - (uv(i + 2) - uv(0)) * (q.z - p.z)) / det;
                            float b = ((q.x - p.x) * (uv(i + 2) - uv(0)) - (r.x - p.x) * (uv(i + 1) - uv(0))) / det;
                            return new[] { a, b, uv(0) - a * p.x - b * p.z };
                        }
                        return Solve(k => OnPicture[k].s).Concat(Solve(k => OnPicture[k].t)).ToArray();
                    }
                    return null;
                }

                // A repeating picture stays anchored to the world when moved, so it joins its surroundings.
                public (float s, float t)[] PictureMovedBy(float dx, float dz)
                {
                    float[] m = Anchored && (PeriodS > 0 || PeriodT > 0) ? Plane() : null;
                    if (m == null) return OnPicture;
                    float ds = PeriodS > 0 ? m[0] * dx + m[1] * dz : 0f, dt = PeriodT > 0 ? m[3] * dx + m[4] * dz : 0f;
                    (float s, float t)[] moved = OnPicture.Select(uv => (uv.s + ds, uv.t + dt)).ToArray();
                    float shiftS = FaceCut.RepeatShift(moved.Min(uv => uv.s), PeriodS);
                    float shiftT = FaceCut.RepeatShift(moved.Min(uv => uv.t), PeriodT);
                    return moved.Select(uv => (uv.s - shiftS, uv.t - shiftT)).ToArray();
                }
            }

            public List<Piece> Pieces = new List<Piece>();

            public float Ground;

            public byte Collision, Type;

            public float X0, Z0;

            public bool HasGround(Func<Piece, bool> solid) => Pieces.Any(p => solid(p) && p.Corners.Length >= 3 && p.IsFlat()
                && Area(p.Corners.Select(c => (c.x, c.z)).ToList()) >= 0.9f * MapTileset.TileWidth * MapTileset.TileWidth);

            public MapTileset.Tile ToTile()
            {
                MapTileset.Tile tile = new MapTileset.Tile { Name = "brush" };
                foreach (Piece p in Pieces.Where(p => p.Picture != null && p.Corners.Length >= 3))
                {
                    int first = tile.Corners.Count;
                    for (int i = 0; i < p.Corners.Length; i++)
                        tile.Corners.Add(new MapTileset.Corner
                        {
                            X = p.Corners[i].x, Y = p.Corners[i].y, Z = p.Corners[i].z,
                            S = p.OnPicture != null && i < p.OnPicture.Length ? p.OnPicture[i].s : 0f,
                            T = p.OnPicture != null && i < p.OnPicture.Length ? p.OnPicture[i].t : 0f,
                        });
                    tile.Faces.Add(new MapTileset.Face { Corners = Enumerable.Range(first, p.Corners.Length).ToArray(), Picture = p.Picture, Palette = p.Colours ?? "" });
                }
                if (tile.Corners.Count > 0)
                {
                    tile.Wide = Math.Max(1, (int)Math.Ceiling(tile.Corners.Max(c => c.X) / MapTileset.TileWidth - 0.05f));
                    tile.Deep = Math.Max(1, (int)Math.Ceiling(tile.Corners.Max(c => c.Z) / MapTileset.TileWidth - 0.05f));
                }
                return tile;
            }
        }

        public List<(int x, int z, int seen)> GroundLooks(int most)
        {
            HashSet<string>[,] pictures = PicturesByTile();
            List<(int x, int z, int seen)> looks = new List<(int x, int z, int seen)>();
            IEnumerable<IGrouping<string, (int x, int z)>> groups = Enumerable.Range(0, Size * Size).Select(i => (x: i % Size, z: i / Size))
                .Where(t => pictures[t.x, t.z].Count > 0 && !pictures[t.x, t.z].Any(IsTreePicture))
                .GroupBy(t => PictureKey(pictures[t.x, t.z]))
                .OrderByDescending(g => g.Count());
            foreach (IGrouping<string, (int x, int z)> group in groups)
            {
                foreach ((int x, int z) in group.Take(4))
                {
                    Brush brush = Take(x, z);
                    if (brush.Pieces.Count == 0 || brush.Pieces.Any(q => !q.IsFlat())) continue;
                    looks.Add((x, z, group.Count()));
                    break;
                }
                if (looks.Count >= most) break;
            }
            return looks;
        }

        private static float TileX(int x) => -MapTileset.HalfMap + x * MapTileset.TileWidth;

        /// <summary>Highest flat face over much of a tile, trees aside; top keeps decals.</summary>
        public float? GroundAt(int x, int z, bool top = false)
        {
            float x0 = TileX(x), z0 = TileX(z), w = MapTileset.TileWidth;
            Dictionary<float, float> areaAt = new Dictionary<float, float>();
            HashSet<float> notUnder = new HashSet<float>();
            int vertices = Mesh.Vertices.Count;
            foreach (MapMesh.Face face in Mesh.Faces)
            {
                float y0 = float.MaxValue, y1 = float.MinValue;
                foreach (int c in face.Corners)
                {
                    float y = Mesh.Vertices[c].Y;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                }
                if (y1 - y0 > 1e-3f || Outside(face, x0, z0, w) || IsTree(face)) continue;
                float area = 0;
                foreach (MapMesh.Face part in FaceCut.InsideBox(Mesh, face, x0, x0 + w, z0, z0 + w))
                    area += PlanArea(part);
                if (area <= 0) continue;
                float key = (float)Math.Round(y0, 4);
                areaAt[key] = areaAt.GetValueOrDefault(key) + area;
                if (!MapPictureNames.IsUnderTree(Mesh.NameOfPicture(Mesh.PictureFor(face.Material)), RomInfo.GameFamily)) notUnder.Add(key);
            }
            Mesh.Vertices.RemoveRange(vertices, Mesh.Vertices.Count - vertices);
            float best = float.MinValue;
            foreach (KeyValuePair<float, float> kv in areaAt)
                if (kv.Value >= 0.4f * w * w && kv.Key > best) best = kv.Key;
            // A decal lies just above its ground (HG grass01_a); water over its floor (*_un) is no decal.
            foreach (KeyValuePair<float, float> kv in areaAt.OrderByDescending(kv => kv.Key))
                if (!top && notUnder.Contains(kv.Key) && kv.Value >= 0.4f * w * w && kv.Key < best && best - kv.Key <= w / 8 + 1e-4f && best - kv.Key >= w / 64 - 1e-4f) best = kv.Key;
            return best == float.MinValue ? null : best;
        }

        private float PlanArea(MapMesh.Face f) => Area(f.Corners.Select(c => (Mesh.Vertices[c].X, Mesh.Vertices[c].Z)).ToList());

        // Seen from above.
        private static float Area(IReadOnlyList<(float x, float z)> corners)
        {
            float a = 0;
            for (int i = 0; i < corners.Count; i++)
            {
                (float x, float z) p = corners[i], q = corners[(i + 1) % corners.Count];
                a += p.x * q.z - q.x * p.z;
            }
            return Math.Abs(a) / 2;
        }

        public Brush Take(int x, int z, ISet<MapMesh.Face> skip = null)
        {
            float x0 = TileX(x), z0 = TileX(z), w = MapTileset.TileWidth;
            Brush brush = new Brush { Ground = GroundAt(x, z) ?? 0f, X0 = x0, Z0 = z0 };
            int vertices = Mesh.Vertices.Count;
            foreach (MapMesh.Face face in Mesh.Faces)
            {
                if (Outside(face, x0, z0, w) || (skip != null && skip.Contains(face))) continue;
                foreach (MapMesh.Face part in FaceCut.InsideBox(Mesh, face, x0, x0 + w, z0, z0 + w))
                    brush.Pieces.Add(PieceOf(face, part, x0, brush.Ground, z0));
            }
            Mesh.Vertices.RemoveRange(vertices, Mesh.Vertices.Count - vertices);
            return brush;
        }

        // The part's corners are kept relative to the brush's corner and ground.
        private Brush.Piece PieceOf(MapMesh.Face face, MapMesh.Face part, float x0, float ground, float z0)
        {
            (float s, float t) repeat = Repeat(face);
            bool known = face.Material >= 0;
            return new Brush.Piece
            {
                PeriodS = repeat.s, PeriodT = repeat.t,
                Picture = Mesh.NameOfPicture(Mesh.PictureFor(face.Material)),
                Colours = Mesh.NameOfColours(Mesh.ColoursFor(face.Material)),
                Look = known ? Mesh.LookOf(face.Material).Key : null,
                MaterialName = known ? Mesh.MaterialName(face.Material) : null,
                Record = known ? Mesh.LookOf(face.Material).Record : null,
                Corners = part.Corners.Select(c => (Mesh.Vertices[c].X - x0, Mesh.Vertices[c].Y - ground, Mesh.Vertices[c].Z - z0)).ToArray(),
                OnPicture = part.OnPicture, Colour = part.Colour, Normal = part.Normal, ColourLast = part.ColourLast,
            };
        }

        private bool Outside(MapMesh.Face face, float x0, float z0, float w)
        {
            const float Touch = 1e-5f;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (int c in face.Corners)
            {
                MapMesh.Vertex v = Mesh.Vertices[c];
                if (v.X < minX) minX = v.X;
                if (v.X > maxX) maxX = v.X;
                if (v.Z < minZ) minZ = v.Z;
                if (v.Z > maxZ) maxZ = v.Z;
            }
            return maxX <= x0 + Touch || minX >= x0 + w - Touch || maxZ <= z0 + Touch || minZ >= z0 + w - Touch;
        }

        private (float s, float t) Repeat(MapMesh.Face face)
        {
            (float s, float t, bool repeatS, bool repeatT) = FaceCut.PicturePeriod(Mesh, face);
            return (repeatS ? s : 0f, repeatT ? t : 0f);
        }

        public (int material, int shape) MaterialFor(Brush.Piece piece)
        {
            (int material, int shape) loose = (-1, -1);
            for (int m = 0; m < Mesh.MaterialCount; m++)
            {
                if (Mesh.NameOfPicture(Mesh.PictureFor(m)) != piece.Picture) continue;
                if (Mesh.NameOfColours(Mesh.ColoursFor(m)) != piece.Colours) continue;
                int shape = Mesh.ShapeDrawnWith(m);
                if (shape < 0) continue;
                if (Mesh.LookOf(m).Key == piece.Look) return (m, shape);
                if (loose.material < 0) loose = (m, shape);
            }
            return loose;
        }

        private string AddMaterial(Brush.Piece piece)
        {
            if (piece.Record == null) return "a piece has no material to copy";
            byte[] now = Mesh.Save(out string whynot);
            NsbmdFile file = now == null ? null : NsbmdFile.Read(now, out whynot);
            byte[] made = file == null ? null : NsbmdAdd.With(file, piece.MaterialName, piece.Record, piece.Picture, piece.Colours, out _, out _, out whynot);
            MapMesh mesh = made == null ? null : MapMesh.Read(made, out whynot);
            if (mesh == null) return whynot;
            Mesh = mesh;
            return null;
        }

        public string Put(Brush brush, int x, int z, List<(int x, int z)> painted = null, float? at = null, bool fillTrees = true, bool onTop = false,
                          bool clear = true)
        {
            if (OnLayer is (int number, Dictionary<string, int> of))
            {
                foreach (Brush.Piece piece in brush.Pieces)
                    if (piece.Picture != null && of.TryGetValue(piece.Picture, out int its) && its != number) return $"{piece.Picture} belongs to layer {its}.";
                if (number > 1 && Holds(x, z, brush)) return null;
                float? had = number > 1 ? GroundAt(x, z) : null;
                at = number == 1 ? LayerHeight(x, z, 1, of) ?? at : had + (Flush(brush) ? (number - 2) * MapTileset.TileWidth / 16 : 0f);
                ClearLayer(x, z, number, of, brush.Pieces.Any(p => IsTreePicture(p.Picture)));
                if (number > 1 && FloorAfterClearing(x, z, had, of) is string noFloor) return noFloor;
                foreach (Brush.Piece piece in brush.Pieces) if (piece.Picture != null) of.TryAdd(piece.Picture, number);
                (onTop, clear, fillTrees) = (number > 1, false, false);
            }
            if (onTop && Holds(x, z, brush)) return null;
            // New materials draw last; water goes in before the band laid over it.
            foreach (Brush.Piece piece in brush.Pieces.OrderBy(p => p.Corners.Min(c => c.y)))
                if (MaterialFor(piece).material < 0 && AddMaterial(piece) is string whynot) return $"{piece.Picture} couldn't be added: {whynot}";
            List<(Brush.Piece piece, int material, int shape)> found = new List<(Brush.Piece, int, int)>();
            foreach (Brush.Piece piece in brush.Pieces)
            {
                (int material, int shape) = MaterialFor(piece);
                found.Add((piece, material, shape));
            }

            Queue<(int x, int z)> todo = new Queue<(int x, int z)>();
            HashSet<(int x, int z)> done = new HashSet<(int x, int z)>();
            todo.Enqueue((x, z));
            while (todo.Count > 0)
            {
                (int tx, int tz) = todo.Dequeue();
                bool refill = (tx, tz) != (x, z);
                if (refill && TreeStands(tx, tz)) continue;
                if (!done.Add((tx, tz))) continue;
                // Retail decals (HG flowers, Pt tree bases) sit 1/16 tile above the ground they cover.
                float ground = ((refill ? GroundAt(tx, tz) ?? at : at ?? GroundAt(tx, tz, top: onTop)) ?? brush.Ground) + (onTop && Flush(brush) ? MapTileset.TileWidth / 16 : 0f);
                TreesTaken.Clear();
                if (!onTop && clear) Clear(new[] { (tx, tz) });
                if (fillTrees && !onTop && !refill) foreach ((int x, int z) tile in TreesTaken) todo.Enqueue(tile);
                PlaceAt(found, brush, tx, tz, ground);
            }
            painted?.AddRange(done);
            return null;
        }

        // A freed tile under another tree stays, or refilling takes it. Rows use ClearTree's blocks.
        public bool TreeStands(int x, int z) => SingleTrees().Any(t => t.Footing.Contains((x, z)))
            || Mesh.Faces.Any(f => IsTreeRow(f) && RowBlocks(f) is (bool alongX, int bx, int bz, int from, int to)
                && (alongX ? z / 2 == bz && x / 2 >= from && x / 2 <= to : x / 2 == bx && z / 2 >= from && z / 2 <= to));

        private static bool Flush(Brush brush) => brush.Pieces.Any(p => p.Corners.All(c => Math.Abs(c.y) < 0.001f));

        private bool Holds(int x, int z, Brush brush)
        {
            HashSet<string> here = new HashSet<string>(Take(x, z).Pieces.Select(Print));
            return brush.Pieces.All(p => here.Contains(Print(p)));
            static string Print(Brush.Piece p) => p.Picture + string.Concat(p.Corners.Select(c => $",{c.x:0.##},{c.z:0.##}"));
        }

        public string PaintKind(EdgeKit kit, IEnumerable<(int x, int z)> tiles, List<(int x, int z, byte collision, byte type)> painted,
                                Func<int, int, byte> typeAt, ref float? rim)
        {
            tiles = WithTreesUnder(tiles);
            HashSet<string>[,] pictures = PicturesByTile();
            bool[,] kind = new bool[Size, Size];
            for (int z = 0; z < Size; z++)
                for (int x = 0; x < Size; x++) kind[x, z] = kit.IsKind(pictures[x, z], typeAt?.Invoke(x, z));
            HashSet<(int x, int z)> touched = new HashSet<(int x, int z)>();
            foreach ((int x, int z) in tiles)
            {
                if (!MapFile.OnMap(x, z)) continue;
                kind[x, z] = true;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (MapFile.OnMap(x + dx, z + dz)) touched.Add((x + dx, z + dz));
            }
            bool Kind(int x, int z) => !MapFile.OnMap(x, z) || kind[x, z];
            if (rim == null)
            {
                rim = MapPaint.Median(touched.Where(t => !kind[t.x, t.z]).Select(t => GroundAt(t.x, t.z)).OfType<float>());
            }
            float? at = rim;
            foreach ((int x, int z) in touched.Where(t => kind[t.x, t.z]).ToList())
            {
                Brush brush = kit.For(EdgeKit.Mask((dx, dz) => Kind(x + dx, z + dz)));
                if (brush == null) continue;
                List<(int x, int z)> filled = new List<(int x, int z)>();
                // A ledge sits on the ground with no banks. Turns bring their own.
                bool ledge = kit.Core.Count == 0;
                if (ledge)
                {
                    foreach (string picture in kit.Edges) ClearPicture(x, z, picture);
                    brush = new Brush { Pieces = brush.Pieces.Where(p => kit.Edges.Contains(p.Picture)).ToList(), Ground = brush.Ground,
                                        Collision = brush.Collision, Type = brush.Type, X0 = brush.X0, Z0 = brush.Z0 };
                }
                if (Put(brush, x, z, filled, at + kit.LevelWithMiddle(brush), clear: !ledge) is string whynot) return whynot;
                painted.AddRange(filled.Select(f => (f.x, f.z, brush.Collision, brush.Type)));
            }
            return kit.Core.Count == 0 ? null : Ring(kit, touched.Where(t => !kind[t.x, t.z]), pictures, Kind, null, painted);
        }

        // Keeps only bank pieces, since a learned ring can carry a bridge or whatever stood there.
        private static Brush ShoreOnly(EdgeKit kit, Brush ring, Brush plain)
        {
            if (ring == null) return null;
            List<Brush.Piece> shore = ring.Pieces.Where(p => kit.Edges.Contains(p.Picture) || kit.Core.Contains(p.Picture)
                || plain?.Pieces.Any(q => q.Picture == p.Picture) == true).ToList();
            if (shore.Count == ring.Pieces.Count) return ring;
            return shore.Count == 0 ? null
                : new Brush { Pieces = shore, Ground = ring.Ground, Collision = ring.Collision, Type = ring.Type, X0 = ring.X0, Z0 = ring.Z0 };
        }

        private string Ring(EdgeKit kit, IEnumerable<(int x, int z)> beside, HashSet<string>[,] pictures, Func<int, int, bool> kind,
                            Brush plain, List<(int x, int z, byte collision, byte type)> painted, Func<int, int, string, bool> keep = null)
        {
            foreach ((int x, int z) in beside.ToList())
            {
                Brush learned = ShoreOnly(kit, kit.RingFor(EdgeKit.Mask((dx, dz) => kind(x + dx, z + dz))), plain);
                bool besideKindInMap = MapFile.TileAndAround(x, z)
                    .Any(t => t != (x, z) && MapFile.OnMap(t.x, t.z) && kind(t.x, t.z));
                // Banks laid while the water was still beside it go once it is all filled in.
                if (!besideKindInMap && !kind(x, z))
                {
                    // Only pieces lying on other ground: a path edge tile's edge picture is its ground.
                    if (pictures[x, z].All(p => kit.Edges.Contains(p) || kit.Core.Contains(p))) continue;
                    foreach (string bank in pictures[x, z].Where(p => kit.Edges.Contains(p) && !kit.Core.Contains(p) && keep?.Invoke(x, z, p) != true).ToList())
                        ClearPicture(x, z, bank);
                    continue;
                }
                Brush ring = learned ?? (pictures[x, z].Any(kit.Edges.Contains) ? plain : null);
                // Water typed otherwise (a waterfall row) still shows the kit's surface: it is no shore.
                if (ring == null || pictures[x, z].Any(p => kit.Core.Contains(p) && !kit.RingsCarry(p) && ring.Pieces.All(q => q.Picture != p))
                    || GroundAt(x, z) is not float floor || TreeStands(x, z)) continue;
                foreach (string own in pictures[x, z].Where(p => (kit.Core.Contains(p) || kit.Edges.Contains(p)) && keep?.Invoke(x, z, p) != true
                             && (learned != null || ring.Pieces.All(q => q.Picture != p))).ToList())
                    ClearPicture(x, z, own);
                HashSet<string> fits = new HashSet<string>(kit.Core.Concat(kit.Edges).Concat(ring.Pieces.Select(p => p.Picture))
                    .Concat(plain?.Pieces.Select(p => p.Picture) ?? Enumerable.Empty<string>()));
                List<Brush.Piece> here = Take(x, z).Pieces;
                bool clean = here.All(p => fits.Contains(p.Picture)) && ring.HasGround(_ => true);
                Brush lay = clean ? ring : new Brush
                {
                    Ground = ring.Ground, X0 = ring.X0, Z0 = ring.Z0,
                    Pieces = ring.Pieces.Where(p => here.All(h => h.Picture != p.Picture)).ToList(),
                };
                if (lay.Pieces.Count == 0) continue;
                List<(int x, int z)> filled = new List<(int x, int z)>();
                if (Put(lay, x, z, filled, floor, fillTrees: false, clear: clean) is string whynot) return whynot;
                if (clean) painted.AddRange(filled.Select(f => (f.x, f.z, ring.Collision, ring.Type)));
            }
            return null;
        }

        public string Retrim(IEnumerable<EdgeKit> kits, IReadOnlyCollection<(int x, int z)> tiles, List<(int x, int z, byte collision, byte type)> painted,
                             Func<int, int, byte> typeAt, Brush plain = null, HashSet<string>[,] before = null, Func<int, int, byte> typeBefore = null,
                             bool keepTiles = false, Func<int, int, bool> mayRedo = null)
        {
            HashSet<string>[,] pictures = PicturesByTile();
            foreach (EdgeKit kit in kits.Where(k => k.Core.Count > 0 && k.Raises == 0))
            {
                bool Kind(int x, int z) => !MapFile.OnMap(x, z) || kit.IsKind(pictures[x, z], typeAt(x, z));
                List<(int x, int z)> cut = tiles.Where(t => !Kind(t.x, t.z)
                    && (before == null || kit.IsKind(before[t.x, t.z], typeBefore?.Invoke(t.x, t.z)))).ToList();
                HashSet<(int x, int z)> redo = new HashSet<(int x, int z)>();
                foreach ((int x, int z) in cut)
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                            if (MapFile.OnMap(x + dx, z + dz) && Kind(x + dx, z + dz) && !tiles.Contains((x + dx, z + dz))
                                && (mayRedo == null || mayRedo(x + dx, z + dz)))
                                redo.Add((x + dx, z + dz));
                if (!cut.Any(t => GroundAt(t.x, t.z) != null)) continue;
                foreach ((int x, int z) in redo)
                {
                    int mask = EdgeKit.Mask((dx, dz) => Kind(x + dx, z + dz));
                    Brush brush = kit.For(mask);
                    if (brush == null || TreeStands(x, z)) continue;
                    brush = ClosestDepth(kit, mask, brush, x, z);
                    List<(int x, int z)> filled = new List<(int x, int z)>();
                    if (KeepingCore(kit, brush, x, z) is not float level) continue;
                    if (Put(brush, x, z, filled, level) is string whynot) return whynot;
                    painted.AddRange(filled.Select(f => (f.x, f.z, brush.Collision, brush.Type)));
                }
                pictures = PicturesByTile();
                IEnumerable<(int x, int z)> beside = cut.SelectMany(t => MapFile.TileAndAround(t.x, t.z))
                    .Where(t => MapFile.OnMap(t.x, t.z) && !Kind(t.x, t.z)).Distinct();
                bool SharedBesideItsKind(int x, int z, string p) => kits.Any(k => k != kit && (k.Core.Contains(p) || k.Edges.Contains(p))
                    && MapFile.TileAndAround(x, z)
                        .Any(t => MapFile.OnMap(t.x, t.z) && pictures[t.x, t.z].Overlaps(k.Core)));
                if (mayRedo != null) beside = beside.Where(t => tiles.Contains(t) || mayRedo(t.x, t.z));
                if (!keepTiles && Ring(kit, beside, pictures, Kind, plain, painted, SharedBesideItsKind) is string refused) return refused;
                pictures = PicturesByTile();
            }
            return null;
        }

        private List<(int x, int z)> WithTreesUnder(IEnumerable<(int x, int z)> tiles)
        {
            List<(int x, int z)> all = tiles.ToList();
            foreach (Tree tree in SingleTrees().Where(t => t.Footing.Any(all.Contains)))
                all.AddRange(tree.Footing.Where(f => !all.Contains(f)));
            return all;
        }

        public List<(int x, int z, int seen)> TreeLooks(int most)
            => SingleTrees().Where(t => t.Footing.Count > 0)
                .GroupBy(t => string.Join("+", t.Faces.Select(f => Mesh.NameOfPicture(Mesh.PictureFor(f.Material))).Distinct().OrderBy(p => p, StringComparer.Ordinal)) + $"#{t.Footing.Count}")
                .OrderByDescending(g => g.Count()).Take(most).Select(g => (g.First().Footing[0].x, g.First().Footing[0].z, g.Count())).ToList();

        private sealed class Tree
        {
            public List<MapMesh.Face> Faces;
            public List<(int x, int z)> Footing;
        }

        // A tree's faces share a footing: its bottom two rows, less the 1/16 tile retail trees overhang.
        private List<Tree> SingleTrees()
        {
            float w = MapTileset.TileWidth, pad = w / 8;
            List<MapMesh.Face> faces = Mesh.Faces.Where(f => IsTree(f) && !IsTreeRow(f) && TilesUnder(f) is (int x0, int x1, int z0, int z1)
                && x1 - x0 < 4 && z1 - z0 < 4).ToList();
            (float x0, float x1, float z0, float z1) Padded(float x0, float x1, float z0, float z1)
                => x1 - x0 < pad ? (x0 - pad, x1 + pad, z0, z1) : z1 - z0 < pad ? (x0, x1, z0 - pad, z1 + pad) : (x0, x1, z0, z1);
            (float x0, float x1, float z0, float z1)[] box = faces.Select(f => Padded(f.Corners.Min(c => Mesh.Vertices[c].X), f.Corners.Max(c => Mesh.Vertices[c].X),
                f.Corners.Min(c => Mesh.Vertices[c].Z), f.Corners.Max(c => Mesh.Vertices[c].Z))).ToArray();
            float Area(int i) => (box[i].x1 - box[i].x0) * (box[i].z1 - box[i].z0);
            int[] group = Enumerable.Range(0, faces.Count).ToArray();
            int Root(int i) => group[i] == i ? i : group[i] = Root(group[i]);
            for (int a = 0; a < faces.Count; a++)
                for (int b = a + 1; b < faces.Count; b++)
                {
                    float ox = Math.Min(box[a].x1, box[b].x1) - Math.Max(box[a].x0, box[b].x0);
                    float oz = Math.Min(box[a].z1, box[b].z1) - Math.Max(box[a].z0, box[b].z0);
                    if (ox > 0 && oz > 0 && ox * oz > Math.Min(Area(a), Area(b)) / 2) group[Root(a)] = Root(b);
                }
            List<Tree> trees = new List<Tree>();
            foreach (IGrouping<int, int> tree in Enumerable.Range(0, faces.Count).GroupBy(Root))
            {
                float minX = tree.Min(i => box[i].x0), maxX = tree.Max(i => box[i].x1), minZ = tree.Min(i => box[i].z0), maxZ = tree.Max(i => box[i].z1);
                int wide = maxX - minX >= 1.5f * w ? 2 : 1, deep = maxZ - minZ >= 1.5f * w ? 2 : 1;
                int z1 = TileOf(maxZ - w / 4), x0 = TileOf((minX + maxX) / 2) - wide / 2;
                List<(int x, int z)> footing = new List<(int x, int z)>();
                for (int z = z1 - deep + 1; z <= z1; z++)
                    for (int x = x0; x < x0 + wide; x++)
                        if (MapFile.OnMap(x, z)) footing.Add((x, z));
                trees.Add(new Tree { Faces = tree.Select(i => faces[i]).ToList(), Footing = footing });
            }
            return trees.GroupBy(t => string.Join(" ", t.Footing))
                .Select(g => new Tree { Faces = g.SelectMany(t => t.Faces).ToList(), Footing = g.First().Footing }).ToList();
        }

        public HashSet<string>[,] PicturesByTile()
        {
            HashSet<string>[,] grid = new HashSet<string>[Size, Size];
            for (int z = 0; z < Size; z++)
                for (int x = 0; x < Size; x++) grid[x, z] = new HashSet<string>();
            foreach (MapMesh.Face face in Mesh.Faces)
            {
                string picture = Mesh.NameOfPicture(Mesh.PictureFor(face.Material));
                if (picture == null) continue;
                (int x0, int x1, int z0, int z1) = TilesUnder(face);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) grid[x, z].Add(picture);
            }
            return grid;
        }

        /// <summary>Lone trees whose bottom-right tile is on the tiles.</summary>
        public List<(int x, int z, Brush tree, List<MapMesh.Face> faces)> TreesOn(ICollection<(int x, int z)> tiles)
        {
            List<(int x, int z, Brush tree, List<MapMesh.Face> faces)> found = new List<(int x, int z, Brush tree, List<MapMesh.Face> faces)>();
            foreach (Tree tree in SingleTrees())
            {
                int x0 = tree.Footing.Min(f => f.x), z0 = tree.Footing.Min(f => f.z);
                if (!tiles.Contains((tree.Footing.Max(f => f.x), tree.Footing.Max(f => f.z)))) continue;
                if (TakeTree(x0, z0) is Brush brush) found.Add((x0, z0, brush, tree.Faces));
            }
            return found;
        }

        public Brush TakeTree(int x, int z)
        {
            Tree standing = SingleTrees().FirstOrDefault(t => t.Footing.Contains((x, z)));
            if (standing == null) return null;
            List<MapMesh.Face> tree = standing.Faces;
            float x0 = TileX(standing.Footing.Min(f => f.x)), z0 = TileX(standing.Footing.Min(f => f.z));
            Brush brush = new Brush { Ground = GroundAt(x, z) ?? tree.Min(f => f.Corners.Min(c => Mesh.Vertices[c].Y)), X0 = x0, Z0 = z0 };
            foreach (MapMesh.Face face in tree) brush.Pieces.Add(PieceOf(face, face, x0, brush.Ground, z0));
            return brush;
        }

        // Nearer the field camera so planted canopies never share a plane.
        private const float PlantedNearer = MapTileset.TileWidth / 16f;

        public string PlantTree(Brush tree, int x, int z)
        {
            foreach (Brush.Piece piece in tree.Pieces)
                if (MaterialFor(piece).material < 0 && AddMaterial(piece) is string whynot) return $"{piece.Picture} couldn't be added: {whynot}";
            int bx = x / 2, bz = z / 2;
            float ground = Enumerable.Range(0, 4).Select(i => GroundAt(bx * 2 + i % 2, bz * 2 + i / 2)).Where(g => g != null).Select(g => g.Value).DefaultIfEmpty(tree.Ground).Max();
            (int x, int z)[] block = { (bx * 2, bz * 2), (bx * 2 + 1, bz * 2), (bx * 2, bz * 2 + 1), (bx * 2 + 1, bz * 2 + 1) };
            foreach (Tree old in SingleTrees().Where(t => t.Footing.Any(block.Contains)))
                foreach (MapMesh.Face face in old.Faces) Mesh.Replace(face, Array.Empty<MapMesh.Face>());
            List<(Brush.Piece piece, int material, int shape)> found = tree.Pieces.Select(p => { (int m, int s) = MaterialFor(p); return (p, m, s); }).ToList();
            double down = Math.Abs(FieldCamera.EntriesFor(RomInfo.GameFamily)[0].PitchDegrees) * Math.PI / 180;
            float up = PlantedNearer * (float)Math.Sin(down), south = PlantedNearer * (float)Math.Cos(down);
            PlaceAt(found, tree, bx * 2, bz * 2, ground + up, south);
            return null;
        }

        private void PlaceAt(List<(Brush.Piece piece, int material, int shape)> found, Brush brush, int x, int z, float ground, float south = 0f)
        {
            float x0 = TileX(x), z0 = TileX(z) + south;
            List<MapMesh.Face> faces = new List<MapMesh.Face>();
            foreach ((Brush.Piece piece, int material, int shape) in found)
            {
                int[] corners = new int[piece.Corners.Length];
                for (int k = 0; k < corners.Length; k++)
                {
                    corners[k] = Mesh.Vertices.Count;
                    (float px, float py, float pz) = piece.Corners[k];
                    Mesh.Vertices.Add(new MapMesh.Vertex { X = x0 + px, Y = ground + py, Z = z0 + pz });
                }
                faces.Add(new MapMesh.Face
                {
                    Shape = shape, Run = -1, Material = material, Corners = corners,
                    OnPicture = piece.PictureMovedBy(TileX(x) - brush.X0, TileX(z) - brush.Z0), Colour = piece.Colour, Normal = piece.Normal, ColourLast = piece.ColourLast,
                });
            }
            Mesh.Add(faces);
        }
    }
}
