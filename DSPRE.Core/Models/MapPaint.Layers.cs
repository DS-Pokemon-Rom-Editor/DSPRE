using System;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.Models
{
    public sealed partial class MapPaint
    {
        public const int MostLayers = 9;

        /// <summary>The layer painted, with the map's layers; null picks the layer per tile</summary>
        public (int number, Dictionary<string, int> of)? OnLayer { get; set; }

        /// <summary>Laid on layer 1 where clearing a higher layer took a tile's only ground.</summary>
        public Brush LayerFloor { get; set; }

        // Some maps keep ground on layer 2 (HG road01 over road01_r); clearing it must leave no hole.
        private string FloorAfterClearing(int x, int z, float? had, Dictionary<string, int> of)
        {
            if (had == null || LayerFloor == null || GroundAt(x, z) != null) return null;
            (int number, Dictionary<string, int> of)? was = OnLayer;
            OnLayer = (1, of);
            try { return Put(LayerFloor, x, z, at: had); }
            finally { OnLayer = was; }
        }

        private sealed class Spread
        {
            public string Picture;
            public float Low = float.MaxValue, X0 = float.MaxValue, X1 = float.MinValue, Z0 = float.MaxValue, Z1 = float.MinValue;
            public bool Lying, Tree;
        }

        // Everything is layer 1; a decal or tree on another texture goes one above it
        public Dictionary<string, int> PictureLayers()
        {
            Dictionary<string, int> layer = new Dictionary<string, int>();
            Dictionary<(string under, string over), int> seen = new Dictionary<(string under, string over), int>();
            HashSet<(string a, string b)> oneTree = new HashSet<(string a, string b)>();
            List<MapMesh.Face>[,] onTile = FacesByTile();
            float w = MapTileset.TileWidth, flush = w / 64, lift = w / 8;
            for (int z = 0; z < Size; z++)
                for (int x = 0; x < Size; x++)
                {
                    if (onTile[x, z] == null) continue;
                    List<Spread> here = SpreadsOn(onTile[x, z], TileX(x), TileX(z));
                    foreach (Spread s in here) layer.TryAdd(s.Picture, 1);
                    List<string> trees = here.Where(s => s.Tree).Select(s => s.Picture).ToList();
                    foreach (string a in trees) foreach (string b in trees) if (a != b) oneTree.Add((a, b));
                    foreach (Spread over in here.Where(s => s.Lying || s.Tree))
                        foreach (Spread under in here.Where(u => u != over && u.Lying && !u.Tree))
                        {
                            float gap = over.Low - under.Low;
                            bool lies = over.Tree ? Math.Abs(gap) <= lift : gap > flush && gap <= lift;
                            if (lies && Overlap(over, under) > 0.01f * w * w)
                                seen[(under.Picture, over.Picture)] = seen.GetValueOrDefault((under.Picture, over.Picture)) + 1;
                        }
                }
            // Pictures stacked both ways on different tiles keep the way seen most; no loops.
            Dictionary<string, List<string>> above = new Dictionary<string, List<string>>();
            foreach (((string under, string over), int _) in seen.OrderByDescending(kv => kv.Value))
            {
                if (Reaches(above, over, under)) continue;
                (above.TryGetValue(under, out List<string> next) ? next : above[under] = new List<string>()).Add(over);
            }
            for (int pass = 0; pass < MostLayers; pass++)
                foreach (KeyValuePair<string, List<string>> kv in above)
                    foreach (string over in kv.Value)
                        layer[over] = Math.Min(MostLayers, Math.Max(layer[over], layer[kv.Key] + 1));
            // A tree's parts (trunk, canopy, top) share one layer.
            for (int pass = 0; pass < MostLayers; pass++)
                foreach ((string a, string b) in oneTree) layer[a] = Math.Max(layer[a], layer[b]);
            return layer;
        }

        private static bool Reaches(Dictionary<string, List<string>> above, string from, string to)
        {
            Stack<string> todo = new Stack<string>(new[] { from });
            HashSet<string> been = new HashSet<string>();
            while (todo.Count > 0)
            {
                string at = todo.Pop();
                if (at == to) return true;
                if (!been.Add(at) || !above.TryGetValue(at, out List<string> next)) continue;
                foreach (string n in next) todo.Push(n);
            }
            return false;
        }

        private List<MapMesh.Face>[,] FacesByTile()
        {
            List<MapMesh.Face>[,] onTile = new List<MapMesh.Face>[Size, Size];
            foreach (MapMesh.Face face in Mesh.Faces)
            {
                (int x0, int x1, int z0, int z1) = TilesUnder(face);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        (onTile[x, z] ??= new List<MapMesh.Face>()).Add(face);
            }
            return onTile;
        }

        private List<Spread> SpreadsOn(List<MapMesh.Face> faces, float x0, float z0)
        {
            float w = MapTileset.TileWidth;
            Dictionary<string, Spread> byPicture = new Dictionary<string, Spread>();
            foreach (MapMesh.Face face in faces)
            {
                string picture = PictureOf(face);
                if (!byPicture.TryGetValue(picture, out Spread s)) byPicture[picture] = s = new Spread { Picture = picture };
                bool lying = Lying(face), tree = IsTree(face);
                if (!lying && !tree) continue;
                s.Lying |= lying;
                s.Tree |= tree;
                foreach (int c in face.Corners)
                {
                    MapMesh.Vertex v = Mesh.Vertices[c];
                    s.Low = Math.Min(s.Low, v.Y);
                    s.X0 = Math.Min(s.X0, Math.Clamp(v.X, x0, x0 + w)); s.X1 = Math.Max(s.X1, Math.Clamp(v.X, x0, x0 + w));
                    s.Z0 = Math.Min(s.Z0, Math.Clamp(v.Z, z0, z0 + w)); s.Z1 = Math.Max(s.Z1, Math.Clamp(v.Z, z0, z0 + w));
                }
            }
            return byPicture.Values.ToList();
        }

        private static float Overlap(Spread a, Spread b)
            => Math.Max(0, Math.Min(a.X1, b.X1) - Math.Max(a.X0, b.X0)) * Math.Max(0, Math.Min(a.Z1, b.Z1) - Math.Max(a.Z0, b.Z0));

        public string PictureOf(MapMesh.Face face) => face.Material < 0 ? "" : Mesh.NameOfPicture(Mesh.PictureFor(face.Material)) ?? "";

        private bool Lying(MapMesh.Face face)
        {
            MapMesh.Vertex a = Mesh.Vertices[face.Corners[0]], b = Mesh.Vertices[face.Corners[1]], c = Mesh.Vertices[face.Corners[2]];
            float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            float length = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            return length > 1e-9f && Math.Abs(ny) / length >= 0.7f;
        }

        public static bool IsTreeFloor(string picture) => MapPictureNames.IsTreeFloor(picture, RomInfo.GameFamily);

        public bool HasAbove(int x, int z, int layer, Dictionary<string, int> layers) => Mesh.Faces.Any(f =>
        {
            (int x0, int x1, int z0, int z1) = TilesUnder(f);
            return x >= x0 && x <= x1 && z >= z0 && z <= z1 && layers.GetValueOrDefault(PictureOf(f), 1) > layer;
        });

        public HashSet<MapMesh.Face> NotOnLayer(int layer, Dictionary<string, int> layers)
            => new HashSet<MapMesh.Face>(Mesh.Faces.Where(f => layers.GetValueOrDefault(PictureOf(f), 1) != layer));

        private float? LayerHeight(int x, int z, int layer, Dictionary<string, int> layers)
        {
            float? high = null;
            float w = MapTileset.TileWidth;
            int vertices = Mesh.Vertices.Count;
            foreach (MapMesh.Face face in Mesh.Faces)
            {
                if (layers.GetValueOrDefault(PictureOf(face), 1) != layer || !Lying(face)) continue;
                (int x0, int x1, int z0, int z1) = TilesUnder(face);
                if (x < x0 || x > x1 || z < z0 || z > z1) continue;
                float low = face.Corners.Min(c => Mesh.Vertices[c].Y), top = face.Corners.Max(c => Mesh.Vertices[c].Y);
                float area = FaceCut.InsideBox(Mesh, face, TileX(x), TileX(x) + w, TileX(z), TileX(z) + w).Sum(PlanArea);
                if (top - low < 1e-3f && area >= 0.4f * w * w && (high == null || low > high)) high = low;
            }
            Mesh.Vertices.RemoveRange(vertices, Mesh.Vertices.Count - vertices);
            return high;
        }

        public int ClearLayer(int x, int z, int layer, Dictionary<string, int> layers, bool trees = true)
        {
            // Tree rows go by painted block; marking it for good drops other layers on later strokes
            bool was = _painted[z * Size + x];
            _painted[z * Size + x] = true;
            try { return ClearLayerOn(x, z, layer, layers, trees); }
            finally { _painted[z * Size + x] = was; }
        }

        private int ClearLayerOn(int x, int z, int layer, Dictionary<string, int> layers, bool takeTrees)
        {
            bool On(MapMesh.Face f) => layers.GetValueOrDefault(PictureOf(f), 1) == layer;
            HashSet<int> now = new HashSet<int> { z * Size + x };
            int changed = 0;
            float w = MapTileset.TileWidth, x0t = TileX(x), z0t = TileX(z);
            float Covers(MapMesh.Face f)
            {
                float fx0 = f.Corners.Min(c => Mesh.Vertices[c].X), fx1 = f.Corners.Max(c => Mesh.Vertices[c].X);
                float fz0 = f.Corners.Min(c => Mesh.Vertices[c].Z), fz1 = f.Corners.Max(c => Mesh.Vertices[c].Z);
                return Math.Max(0, Math.Min(fx1, x0t + w) - Math.Max(fx0, x0t)) * Math.Max(0, Math.Min(fz1, z0t + w) - Math.Max(fz0, z0t));
            }
            List<Tree> trees = takeTrees ? SingleTrees().Where(t => t.Faces.Any(On)).ToList() : new List<Tree>();
            List<Tree> standing = trees.Where(t => t.Footing.Contains((x, z))).ToList();
            if (standing.Count == 0)
                standing = trees.Where(t => t.Faces.Sum(Covers) >= w * w / 4).OrderByDescending(t => t.Faces.Sum(Covers)).Take(1).ToList();
            foreach (Tree tree in standing)
            {
                foreach ((int x0, int x1, int z0, int z1) in tree.Faces.Select(f => TilesUnder(f, MapTileset.TileWidth / 8)))
                    for (int tz = Math.Max(0, z0); tz <= Math.Min(Size - 1, z1); tz++)
                        for (int tx = Math.Max(0, x0); tx <= Math.Min(Size - 1, x1); tx++)
                            if (!tree.Footing.Contains((tx, tz)) && !CanopyTaken.Contains((tx, tz))) CanopyTaken.Add((tx, tz));
                foreach (MapMesh.Face face in tree.Faces) Mesh.Replace(face, Array.Empty<MapMesh.Face>());
                TreesTaken.AddRange(tree.Footing.Where(f => !TreesTaken.Contains(f)));
                changed++;
            }
            foreach (MapMesh.Face face in Mesh.Faces.ToList())
            {
                if (!On(face)) continue;
                (int x0, int x1, int z0, int z1) = TilesUnder(face);
                if (x < x0 || x > x1 || z < z0 || z > z1) continue;
                if (IsTree(face)) { if (takeTrees && IsTreeRow(face) && ClearTree(face, now)) changed++; continue; }
                changed++;
                List<MapMesh.Face> parts = new List<MapMesh.Face>();
                foreach ((int rx0, int rx1, int rz0, int rz1) in Rectangles(x0, x1, z0, z1, (tx, tz) => tx != x || tz != z))
                    parts.AddRange(FaceCut.InsideBox(Mesh, face, LowEdge(rx0), HighEdge(rx1), LowEdge(rz0), HighEdge(rz1)));
                Mesh.Replace(face, parts);
            }
            return changed;
        }
    }
}
