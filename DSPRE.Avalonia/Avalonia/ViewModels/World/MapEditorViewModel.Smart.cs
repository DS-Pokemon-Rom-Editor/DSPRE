using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.Models;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        private SmartDrawing _smart;
        private readonly Dictionary<int, TileBrush.Stamp> _smartTiles = new Dictionary<int, TileBrush.Stamp>();
        private HashSet<string> _smartPrints = new HashSet<string>();

        private int _smartPick = -1;

        public void PickSmartByKey()
        {
            if (Tileset.SmartDrawings.Count > 0) SmartPick = Math.Max(0, _smartPick);
            else GroundNote = "This tileset has no smart drawings.";
        }
        public int SmartPick
        {
            get => _smartPick;
            set
            {
                // The list writes -1 while it reloads, as after adding textures; the drawing stays picked.
                if (value < 0 && _smart != null) return;
                if (!Set(ref _smartPick, value) || value < 0) return;
                Tileset.SmartIndex = value;
                PickSmart(value);
            }
        }

        public bool HasSmartDrawings => Tileset.SmartDrawings.Count > 0;

        private bool _smartInverted;
        public bool SmartInverted { get => _smartInverted; set => Set(ref _smartInverted, value); }


        private void PickSmart(int index)
        {
            MapTileset set = Tileset.Tileset;
            if (!_terrainMode || set == null || index >= set.SmartDrawings.Count) return;
            SmartDrawing drawing = set.SmartDrawings[index];
            if (drawing.IsEmpty) { GroundNote = "This smart drawing has no tiles."; return; }
            _smartTiles.Clear();
            foreach (int tile in drawing.Tiles)
                if (TileBrush.Of(set, tile, 0, out _) is TileBrush.Stamp stamp) _smartTiles[tile] = stamp;
            _smartPrints = new HashSet<string>(_smartTiles.Values.SelectMany(s => s.Squares).Select(q => MapPaint.PictureKey(q.Brush.Pieces.Select(p => p.Picture))).Where(p => p.Length > 0));
            Unpick();
            DropStamp();
            _smart = drawing;
            OnTop = false;
            GroundMode = true;
            GroundNote = "Drag to paint with the smart drawing.";
            CardForSmart(index);
            Run(OfferSmartPicturesAsync, "Copying the textures failed.");
        }

        private async System.Threading.Tasks.Task OfferSmartPicturesAsync()
        {
            await OfferTilePicturesAsync("This smart drawing", _smartTiles.Values.ToList(), (-1 - _smartPick, _mapTilesetIndex));
        }

        private void DropSmart()
        {
            _smart = null;
            if (_smartPick < 0) return;
            _smartPick = -1;
            OnPropertyChanged(nameof(SmartPick));
        }

        private void SmartAt(int cellIndex, IEnumerable<(int x, int z)> tiles)
        {
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = Layered(map);
            List<(int x, int z)> painted = tiles.Where(t => MapFile.OnMap(t.x, t.z)).ToList();
            if (paint == null || _smart == null || painted.Count == 0) return;
            HashSet<string>[,] pictures = paint.PicturesByTile();
            HashSet<(int x, int z)> stroke = new HashSet<(int x, int z)>(painted);
            bool Belongs(int x, int z) => MapFile.OnMap(x, z) && (stroke.Contains((x, z)) || _smartPrints.Contains(MapPaint.PictureKey(pictures[x, z])));
            HashSet<(int x, int z)> redo = new HashSet<(int x, int z)>();
            foreach ((int x, int z) in painted)
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (Belongs(x + dx, z + dz)) redo.Add((x + dx, z + dz));

            List<(int x, int z, byte? collision, byte? type)> laid = new List<(int x, int z, byte? collision, byte? type)>();
            string refused = null;
            foreach ((int x, int z) in redo)
            {
                int tile = _smart.PieceAt(Belongs, x, z, _smartInverted || _strokeInverted);
                if (!_smartTiles.TryGetValue(tile, out TileBrush.Stamp stamp))
                {
                    if (tile < 0 || TileBrush.Of(Tileset.Tileset, tile, 0, out _) is not TileBrush.Stamp made) continue;
                    _smartTiles[tile] = stamp = made;
                    _smartPrints.UnionWith(made.Squares.Select(q => MapPaint.PictureKey(q.Brush.Pieces.Select(p => p.Picture))).Where(p => p.Length > 0));
                }
                float? at = paint.GroundAt(x, z);
                foreach (TileBrush.Square q in stamp.Squares)
                {
                    int px = x - stamp.FootX + q.Dx, pz = z - stamp.FootZ + q.Dz;
                    if (!MapFile.OnMap(px, pz)) continue;
                    List<(int x, int z)> put = new List<(int x, int z)>();
                    if ((refused = paint.Put(q.Brush, px, pz, put, at)) != null) break;
                    laid.AddRange(put.Select(p => (p.x, p.z, q.Collision, q.Type)));
                }
                if (refused != null) break;
            }
            if (refused != null) { _painters.Remove(map); GroundNote = refused; return; }
            if (!KeepPainted(map, paint)) return;
            foreach ((int x, int z, byte? collision, byte? type) in laid)
            {
                if (_copyPermissions && SetsWalls(map, paint, x, z)) SetWalls(cellIndex, map, x, z, collision, type);
                _strokePainted.Add((cellIndex, x, z));
            }
            Painted(cellIndex, cell, map, laid.Select(l => (l.x, l.z)));
        }
    }
}
