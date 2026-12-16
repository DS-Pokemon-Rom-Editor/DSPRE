using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DSPRE.Avalonia.Gl;
using DSPRE.Models;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.World
{
    public sealed class LayerRow
    {
        public int Number { get; init; }
        public string Label { get; init; }
        public string Pictures { get; init; }
        public global::Avalonia.Media.Imaging.Bitmap Thumbnail { get; init; }
        public bool CanHide => Number > 0;
        public Action Toggled { get; init; }

        private bool _shown = true;
        public bool Shown
        {
            get => _shown;
            set { if (_shown == value) return; _shown = value; Toggled?.Invoke(); }
        }

        public override string ToString() => Number == 0 ? Label : $"Layer {Label}: {Pictures}";
    }

    public partial class MapEditorViewModel
    {
        public ObservableCollection<LayerRow> LayerRows { get; } = new ObservableCollection<LayerRow>();
        private readonly HashSet<int> _hiddenLayers = new HashSet<int>();
        private readonly Dictionary<MapFile, (byte[] bytes, Dictionary<string, int> layers)> _layersOf
            = new Dictionary<MapFile, (byte[] bytes, Dictionary<string, int> layers)>();

        public event EventHandler LayerViewChanged;

        /// <summary>Fades for hidden and dimmed layers by scene key; null shows all.</summary>
        public Dictionary<int, float> LayerFades { get; private set; }

        private int _paintLayer, _pickedLayer;
        private bool _refillingLayers;
        /// <summary>0 picks the layer per tile; 1 to 9 paint that layer only</summary>
        public int PaintLayer
        {
            get => _paintLayer;
            set
            {
                if (value < 0) return;
                // A map with fewer layers shows fewer rows; the pick comes back on the next map that has it.
                if (!_refillingLayers) _pickedLayer = value;
                if (Set(ref _paintLayer, value)) ShowLayerFades();
            }
        }

        private bool _dimLayers = true;
        public bool DimLayers { get => _dimLayers; set { if (Set(ref _dimLayers, value)) ShowLayerFades(); } }

        private Dictionary<string, int> LayersOf(MapFile map, MapPaint paint)
        {
            if (map?.MapModelData == null || paint == null) return null;
            if (_layersOf.TryGetValue(map, out (byte[] bytes, Dictionary<string, int> layers) had) && ReferenceEquals(had.bytes, map.MapModelData))
                return had.layers;
            Dictionary<string, int> made = paint.PictureLayers();
            if (_layersOf.Count > 64) _layersOf.Clear();
            _layersOf[map] = (map.MapModelData, made);
            return made;
        }

        // Plain painting goes to the picked layer; edges, hills and trees ignore it
        private MapPaint Layered(MapFile map)
        {
            MapPaint paint = PainterFor(map);
            if (paint == null) return null;
            if (_paintLayer > 1 && _kits == null) { GroundNote = "Still reading this map's ground."; return null; }
            if (_paintLayer > 0) paint.OnLayer = (_paintLayer, LayersOf(map, paint));
            paint.LayerFloor = _paintLayer > 1 && _kits != null ? paint.UsualGround(map.PermissionAt, _kits) : null;
            return paint;
        }

        // A layer sets walls and type only when nothing on a higher layer stays over it.
        private bool SetsWalls(MapFile map, MapPaint paint, int x, int z)
            => _paintLayer == 0 || LayersOf(map, paint) is not Dictionary<string, int> layers || !paint.HasAbove(x, z, _paintLayer, layers);

        private HashSet<MapMesh.Face> OffLayer(MapFile map, MapPaint paint)
            => _paintLayer > 0 && LayersOf(map, paint) is Dictionary<string, int> layers ? paint.NotOnLayer(_paintLayer, layers) : null;

        private void FadeNeighbours()
        {
            if (!IsHeaderView || Model3D == null || !_headerCells.Any(c => c.Neighbour)) return;
            LayerFades = new Dictionary<int, float>();
            foreach (HeaderMapCell cell in _headerCells.Where(c => c.Neighbour))
                if (Model3D.MapKeys.TryGetValue((cell.CellX, cell.CellY), out int first) && Model3D.MapKeyCounts.TryGetValue((cell.CellX, cell.CellY), out int count))
                    for (int m = first; m < first + count; m++) LayerFades[m] = NeighbourFade;
            HashSet<(int x, int y)> faded = _headerCells.Where(c => c.Neighbour).Select(c => (c.CellX, c.CellY)).ToHashSet();
            foreach (NsbmdRenderModel.BuildingMaterials b in Model3D.Buildings.Where(b => faded.Contains((b.CellX, b.CellY))))
                for (int m = b.FirstKey; m < b.FirstKey + Math.Max(1, b.Count); m++) LayerFades[m] = NeighbourFade;
        }

        private const float NeighbourFade = 0.35f;

        public void RefreshLayers()
        {
            if (_showOriginal)
            {
                LayerFades = null;
                LayerViewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }
            (MapFile map, HeaderMapCell _) = IsHeaderView ? MapAt(_selectedHeaderMap) : (_map, null);
            Dictionary<string, int> layers = _terrainMode ? LayersOf(map, PainterFor(map)) : null;
            _refillingLayers = true;
            LayerRows.Clear();
            LayerRows.Add(new LayerRow { Number = 0, Label = "Auto", Pictures = "Ground replaces, see-through goes on top" });
            int most = layers == null || layers.Count == 0 ? 0 : layers.Values.Max();
            for (int n = 1; n <= Math.Min(MapPaint.MostLayers, most + 1); n++)
            {
                List<string> on = layers?.Where(kv => kv.Value == n && kv.Key.Length > 0).Select(kv => kv.Key).OrderBy(p => p).ToList() ?? new List<string>();
                string names = on.Count == 0 ? "Empty" : string.Join(", ", on.Take(3)) + (on.Count > 3 ? $" +{on.Count - 3}" : "");
                int number = n;
                LayerRows.Add(new LayerRow
                {
                    Number = n, Label = n.ToString(), Pictures = names, Thumbnail = on.Count == 0 ? null : LayerThumbnail(map, on[0]),
                    Shown = !_hiddenLayers.Contains(n),
                    Toggled = () => { if (!_hiddenLayers.Remove(number)) _hiddenLayers.Add(number); ShowLayerFades(); },
                });
            }
            _paintLayer = -1;
            PaintLayer = Math.Min(_pickedLayer, LayerRows.Count - 1);
            _refillingLayers = false;
            ShowLayerFades();
        }

        private readonly Dictionary<string, global::Avalonia.Media.Imaging.Bitmap> _layerThumbs = new Dictionary<string, global::Avalonia.Media.Imaging.Bitmap>();

        private global::Avalonia.Media.Imaging.Bitmap LayerThumbnail(MapFile map, string picture)
        {
            MapMesh mesh = PainterFor(map)?.Mesh;
            if (mesh?.Faces.FirstOrDefault(f => mesh.PictureName(f.Material) == picture) is not MapMesh.Face face) return null;
            HeaderMapCell cell = IsHeaderView ? _headerCells.FirstOrDefault(c => ReferenceEquals(c.Map, map)) : null;
            int pack = cell != null ? Textures.PackOf(cell.AreaId) : _mapTilesetIndex;
            string palette = mesh.ColoursName(face.Material), key = $"{pack}|{picture}|{palette}";
            if (_layerThumbs.TryGetValue(key, out global::Avalonia.Media.Imaging.Bitmap made)) return made;
            UsePicturesOf(pack);
            made = _held.Get(picture, palette, out byte[] rgba, out int w, out int h) && rgba != null ? ImageConverter.FromRgba(rgba, w, h) : null;
            _layerThumbs[key] = made;
            return made;
        }

        private void ShowLayerFades()
        {
            bool dim = _dimLayers && _paintLayer > 0;
            LayerFades = null;
            FadeNeighbours();
            if (_terrainMode && !_showOriginal && Model3D != null && (dim || _hiddenLayers.Count > 0))
            {
                LayerFades ??= new Dictionary<int, float>();
                IEnumerable<(MapFile map, int cellX, int cellY)> shown = IsHeaderView
                    ? _headerCells.Select(c => (c.Map, c.CellX, c.CellY)) : new[] { (_map, 0, 0) };
                foreach ((MapFile map, int cellX, int cellY) in shown)
                {
                    MapPaint paint = PainterFor(map);
                    if (paint == null || LayersOf(map, paint) is not Dictionary<string, int> layers
                        || !Model3D.MapKeys.TryGetValue((cellX, cellY), out int first)) continue;
                    for (int m = 0; m < paint.Mesh.MaterialCount; m++)
                    {
                        int layer = layers.GetValueOrDefault(paint.Mesh.NameOfPicture(paint.Mesh.PictureFor(m)) ?? "", 1);
                        float fade = _hiddenLayers.Contains(layer) ? 0f : dim && layer != _paintLayer ? 0.3f : 1f;
                        if (fade < 1f) LayerFades[first + m] = LayerFades.GetValueOrDefault(first + m, 1f) * fade;
                    }
                }
            }
            LayerViewChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
