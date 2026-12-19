using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.Avalonia.Gl;
using DSPRE.Models;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        public (float x, float y, float z, float wide, float deep)? OwnMapsArea()
        {
            if (!IsHeaderView || Model3D == null) return null;
            List<NsbmdRenderModel.CellPlacement> own = _headerCells.Where(c => !c.Neighbour)
                .Select(c => Model3D.TryCellPlacement(c.CellX, c.CellY, out NsbmdRenderModel.CellPlacement p) ? p : (NsbmdRenderModel.CellPlacement?)null)
                .OfType<NsbmdRenderModel.CellPlacement>().ToList();
            if (own.Count == 0) return null;
            float x0 = own.Min(p => p.OriginX), x1 = own.Max(p => p.OriginX + p.Width), z0 = own.Min(p => p.OriginZ), z1 = own.Max(p => p.OriginZ + p.Height);
            float mx = (x0 + x1) / 2, mz = (z0 + z1) / 2;
            (float lowX, float y, float lowZ) = Model3D.ToNormalized(x0, Model3D.SurfaceY(mx, mz), z0);
            (float highX, float _, float highZ) = Model3D.ToNormalized(x1, Model3D.SurfaceY(mx, mz), z1);
            return ((lowX + highX) / 2, y, (lowZ + highZ) / 2, Math.Abs(highX - lowX), Math.Abs(highZ - lowZ));
        }
        private int HeightOverlay
        {
            get { int at = OverlayModes.IndexOf("Ground height"); return at >= 0 ? at : -2; }
        }

        private bool _wireframe;
        public bool Wireframe { get => _wireframe; set { if (Set(ref _wireframe, value)) RebuildOverlay(); } }

        private bool _mapEdges;
        public bool MapEdges { get => _mapEdges; set { if (Set(ref _mapEdges, value)) RebuildOverlay(); } }

        private int _beforeHeights;

        public void ToggleHeights() => ShowHeights = !ShowHeights;

        public bool ShowHeights
        {
            get => _overlayModeIndex == HeightOverlay;
            set
            {
                if (value == ShowHeights || HeightOverlay < 0) return;
                if (value) _beforeHeights = _overlayModeIndex;
                OverlayModeIndex = value ? HeightOverlay : _beforeHeights;
            }
        }

        private readonly Dictionary<MapFile, (byte[] model, byte[,] levels)> _heightsOf = new Dictionary<MapFile, (byte[] model, byte[,] levels)>();

        // Ground height of the model per tile, from -4 (blue) to 12 tiles (red); 0 where no ground.
        private byte[,] HeightLevels(MapFile map)
        {
            if (map != null && _heightsOf.TryGetValue(map, out (byte[] model, byte[,] levels) had) && ReferenceEquals(had.model, map.MapModelData)) return had.levels;
            byte[,] levels = new byte[32, 32];
            MapPaint paint = map == null ? null : PainterFor(map);
            if (paint == null) return levels;
            for (int row = 0; row < 32; row++)
                for (int col = 0; col < 32; col++)
                    if (paint.GroundAt(col, row) is float h) levels[row, col] = (byte)(1 + Math.Clamp((h / MapTileset.TileWidth + 4f) / 16f, 0f, 1f) * 254f);
            if (_heightsOf.Count > 64) _heightsOf.Clear();
            _heightsOf[map] = (map.MapModelData, levels);
            return levels;
        }

        private static (float r, float g, float b) HeightRgb(byte level)
        {
            if (level == 0) return (0.35f, 0.35f, 0.35f);
            float t = (level - 1) / 254f;
            return t < 0.5f ? (0f, t * 2f, 1f - t * 2f) : ((t - 0.5f) * 2f, 1f - (t - 0.5f) * 2f, 0f);
        }

        // PDSMS's level column: Auto lets Raise and Lower pick the level, a number fixes it.
        public IReadOnlyList<string> LevelColumn { get; } = new[] { "Auto" }.Concat(Enumerable.Range(-15, 31).Reverse().Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray();

        public int LevelColumnIndex
        {
            get => !_exactLevel ? 0 : Array.IndexOf(LevelColumn.ToArray(), _level.ToString(System.Globalization.CultureInfo.InvariantCulture)) is int at && at > 0 ? at : -1;
            set
            {
                if (value < 0 || value >= LevelColumn.Count) return;
                ExactLevel = value > 0;
                if (value > 0) Level = int.Parse(LevelColumn[value], System.Globalization.CultureInfo.InvariantCulture);
                OnPropertyChanged();
            }
        }

        private (byte[] rgba, int w, int h)? _trace;
        public bool HasTraceImage => _trace != null;

        private int _traceOpacity = 50;
        public int TraceOpacity { get => _traceOpacity; set { if (Set(ref _traceOpacity, Math.Clamp(value, 5, 100))) TraceChanged?.Invoke(this, EventArgs.Empty); } }

        public event EventHandler TraceChanged;

        public async System.Threading.Tasks.Task LoadTraceImageAsync()
        {
            string path = await DialogHelper.OpenFileAsync(_owner as global::Avalonia.Controls.Window, "Image to trace", new[] { DialogHelper.PngFilter });
            if (path == null) return;
            if (!AnyPng.TryReadRgbaFile(path, out byte[] rgba, out int w, out int h, out _)) { StatusText = GroundNote = "That image couldn't be read."; return; }
            _trace = (rgba, w, h);
            OnPropertyChanged(nameof(HasTraceImage));
            TraceChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ClearTraceImage()
        {
            _trace = null;
            OnPropertyChanged(nameof(HasTraceImage));
            TraceChanged?.Invoke(this, EventArgs.Empty);
        }

        // The image covers the maps shown, flat over the top of the scene.
        public IReadOnlyList<NsbmdGlControl.SpriteInstance> TraceSprites()
        {
            if (_trace is not (byte[] rgba, int w, int h) || Model3D is not NsbmdRenderModel m) return null;
            IEnumerable<(int x, int y)> cells = IsHeaderView ? _headerCells.Select(c => (c.CellX, c.CellY)) : new[] { (0, 0) };
            List<NsbmdRenderModel.CellPlacement> placed = new List<NsbmdRenderModel.CellPlacement>();
            foreach ((int x, int y) in cells)
                if (m.TryCellPlacement(x, y, out NsbmdRenderModel.CellPlacement cp)) placed.Add(cp);
            if (placed.Count == 0) return null;
            float x0 = placed.Min(c => c.OriginX), z0 = placed.Min(c => c.OriginZ);
            float x1 = placed.Max(c => c.OriginX + c.Width), z1 = placed.Max(c => c.OriginZ + c.Height);
            float top = (m.HasMapBounds ? m.MapMaxY : m.RawMaxY) + NsbmdGeometry.TileSize * 0.1f;
            (float ax, float ay, float az) = m.ToNormalized(x0, top, z0);
            (float bx, float by, float bz) = m.ToNormalized(x1, top, z1);
            return new[]
            {
                new NsbmdGlControl.SpriteInstance
                {
                    Cx = (ax + bx) / 2, Cy = ay, Cz = (az + bz) / 2, HalfW = Math.Abs(bx - ax) / 2, HalfH = Math.Abs(bz - az) / 2,
                    Rgba = rgba, Width = w, Height = h, LiesFlat = true, Alpha = _traceOpacity / 100f,
                },
            };
        }

        private void FinishOverlay()
        {
            if (_terrainMode && (_wireframe || _mapEdges) && Model3D != null)
            {
                List<float> v = OverlayMesh == null ? new List<float>() : new List<float>(OverlayMesh);
                if (_wireframe) AppendWireframe(v, Model3D);
                if (_mapEdges) AppendMapEdges(v, Model3D);
                OverlayMesh = v.ToArray();
                OverlayVertexCount = v.Count / 8;
            }
            OverlayChanged?.Invoke(this, EventArgs.Empty);
        }

        private void AppendMapEdges(List<float> v, NsbmdRenderModel m)
        {
            float top = m.HasMapBounds ? m.MapMaxY : m.RawMaxY;
            IEnumerable<(int x, int y)> cells = IsHeaderView ? _headerCells.Select(c => (c.CellX, c.CellY)) : new[] { (0, 0) };
            foreach ((int x, int y) in cells)
                if (m.TryCellPlacement(x, y, out NsbmdRenderModel.CellPlacement cp)) AppendCellOutline(v, m, cp, top + cp.Width * 0.0015f);
        }

        // Each polygon's edges as thin bands inside it, lifted off the surface.
        private static void AppendWireframe(List<float> v, NsbmdRenderModel m)
        {
            float lift = NsbmdGeometry.TileSize * 0.02f;
            foreach (float[] p in m.Polygons)
            {
                int n = p.Length / 3;
                if (n < 3) continue;
                (float x, float y, float z)[] c = Enumerable.Range(0, n).Select(i => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2])).ToArray();
                (float x, float y, float z) mid = (c.Average(q => q.x), c.Average(q => q.y), c.Average(q => q.z));
                (float x, float y, float z) e1 = (c[1].x - c[0].x, c[1].y - c[0].y, c[1].z - c[0].z), e2 = (c[2].x - c[0].x, c[2].y - c[0].y, c[2].z - c[0].z);
                (float x, float y, float z) nrm = (e1.y * e2.z - e1.z * e2.y, e1.z * e2.x - e1.x * e2.z, e1.x * e2.y - e1.y * e2.x);
                float len = MathF.Sqrt(nrm.x * nrm.x + nrm.y * nrm.y + nrm.z * nrm.z);
                if (len < 1e-6f) continue;
                (float x, float y, float z) up = (nrm.x / len * lift, nrm.y / len * lift, nrm.z / len * lift);
                float band = NsbmdGeometry.TileSize * 0.05f;
                (float x, float y, float z) Lifted((float x, float y, float z) q, bool inner)
                {
                    float d = MathF.Sqrt((mid.x - q.x) * (mid.x - q.x) + (mid.y - q.y) * (mid.y - q.y) + (mid.z - q.z) * (mid.z - q.z));
                    float k = inner && d > 1e-6f ? Math.Min(0.5f, band / d) : 0f;
                    return (q.x + (mid.x - q.x) * k + up.x, q.y + (mid.y - q.y) * k + up.y, q.z + (mid.z - q.z) * k + up.z);
                }
                for (int i = 0; i < n; i++)
                {
                    (float x, float y, float z) a = c[i], b = c[(i + 1) % n];
                    (float x, float y, float z) a0 = Lifted(a, false), b0 = Lifted(b, false), b1 = Lifted(b, true), a1 = Lifted(a, true);
                    AddQuad(v, m.ToNormalized(a0.x, a0.y, a0.z), m.ToNormalized(b0.x, b0.y, b0.z), m.ToNormalized(b1.x, b1.y, b1.z),
                        m.ToNormalized(a1.x, a1.y, a1.z), 0.9f, 0.95f, 1f);
                }
            }
        }
    }
}
