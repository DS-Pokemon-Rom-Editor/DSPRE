using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DSPRE.Avalonia.Gl;
using DSPRE.Models;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.World
{
    public enum TerrainTool { Paint, Erase, Fill, Line, Rectangle, Ellipse, Select, Lasso, Wand, Details, Pick }

    public sealed class TerrainToolRow
    {
        public TerrainTool Tool { get; init; }
        public string Icon { get; init; }
        public string Tip { get; init; }
        public string Key { get; init; }
        public override string ToString() => Tip;
    }

    public sealed class TilePieceRow
    {
        public string Picture { get; init; }
    }

    public partial class MapEditorViewModel
    {
        public System.Collections.ObjectModel.ObservableCollection<TilePieceRow> TilePieces { get; } = new System.Collections.ObjectModel.ObservableCollection<TilePieceRow>();
        public string TilePiecesTitle { get; private set; } = "";
        public bool HasTilePieces => TilePieces.Count > 0;
        private (int cell, int x, int z)? _piecesAt;

        private void ClearPieces()
        {
            _piecesAt = null;
            TilePieces.Clear();
            OnPropertyChanged(nameof(HasTilePieces));
        }

        private void ListPieces(int cellIndex, int col, int row)
        {
            _piecesAt = (cellIndex, col, row);
            TilePieces.Clear();
            MapPaint paint = PainterFor(MapAt(cellIndex).map);
            if (paint != null)
                foreach (string picture in paint.Take(col, row).Pieces.Select(p => p.Picture).Where(p => !string.IsNullOrEmpty(p)).Distinct())
                    TilePieces.Add(new TilePieceRow { Picture = picture });
            TilePiecesTitle = $"Tile {col}, {row}";
            OnPropertyChanged(nameof(TilePiecesTitle));
            OnPropertyChanged(nameof(HasTilePieces));
        }

        public void RemovePiece(TilePieceRow row) => Run(() => RemovePieceAsync(row), "Removing the texture failed.");

        private async Task RemovePieceAsync(TilePieceRow row)
        {
            if (row == null || _piecesAt is not (int cellIndex, int x, int z) || !await MayChangeAsync(cellIndex)) return;
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = PainterFor(map);
            if (paint == null || paint.ClearPicture(x, z, row.Picture) == 0 || !KeepPainted(map, paint)) return;
            if (cell != null) cell.Dirty = true;
            MarkDirty();
            RedrawGround();
            ListPieces(cellIndex, x, z);
        }
        public IReadOnlyList<TerrainToolRow> TerrainTools { get; } = new[]
        {
            new TerrainToolRow { Tool = TerrainTool.Paint, Icon = "pencil", Tip = "Draw (E)", Key = "E" },
            new TerrainToolRow { Tool = TerrainTool.Erase, Icon = "eraser", Tip = "Erase (C)", Key = "C" },
            new TerrainToolRow { Tool = TerrainTool.Fill, Icon = "bucket", Tip = "Fill (K, middle-click)", Key = "K" },
            new TerrainToolRow { Tool = TerrainTool.Line, Icon = "line", Tip = "Line" },
            new TerrainToolRow { Tool = TerrainTool.Rectangle, Icon = "rectangle", Tip = "Rectangle" },
            new TerrainToolRow { Tool = TerrainTool.Ellipse, Icon = "ellipse", Tip = "Ellipse" },
            new TerrainToolRow { Tool = TerrainTool.Select, Icon = "select", Tip = "Select (M, Shift+drag)", Key = "M" },
            new TerrainToolRow { Tool = TerrainTool.Lasso, Icon = "lasso", Tip = "Lasso" },
            new TerrainToolRow { Tool = TerrainTool.Wand, Icon = "wand", Tip = "Magic wand" },
            new TerrainToolRow { Tool = TerrainTool.Details, Icon = "target", Tip = "Shape details" },
            new TerrainToolRow { Tool = TerrainTool.Pick, Icon = "picker", Tip = "Pick from map (I, right-click)", Key = "I" },
        };

        public bool PickToolByKey(string key)
        {
            int at = TerrainTools.ToList().FindIndex(t => t.Key == key);
            if (at >= 0) TerrainToolIndex = at;
            return at >= 0;
        }

        private int _terrainToolIndex;
        public int TerrainToolIndex
        {
            get => _terrainToolIndex;
            set
            {
                if (value < 0 || value >= TerrainTools.Count || !Set(ref _terrainToolIndex, value)) return;
                _shapeFrom = null;
                _lasso.Clear();
                _preview = null;
                BuildMarks();
                if (DetailsTool) FillDetailKinds();
                OnPropertyChanged(nameof(DetailsTool));
            }
        }

        // Held for one stroke: Shift-drag selects, middle-click fills (PDSMS).
        private TerrainTool? _strokeTool;
        private bool _strokeInverted, _pasting;
        private int _toolBeforePaste;

        private TerrainTool CurrentTool => _strokeTool ?? TerrainTools[_terrainToolIndex].Tool;

        public event EventHandler ResetCameraAsked;

        // Terrain's keys, in PDSMS's layout. True when the key did something.
        public bool PressTerrainKey(string key, bool ctrl)
        {
            switch (key)
            {
                case "C" when ctrl: CopySelection(); return true;
                case "X" when ctrl: CutSelection(); return true;
                case "V" when ctrl: Paste(); return true;
                case "A" when ctrl: SelectAll(); return true;
                case "D" when ctrl: SelectNone(); return true;
                case "F" when ctrl: FillSelection(); return true;
                case "Delete": DeleteSelection(); return true;
                case "Escape": StepBack(); return true;
                case "R" when !ctrl && HasTileStamp: Tileset.Turn++; return true;
                case "G" when !ctrl: ShowTileGrid = !ShowTileGrid; return true;
                case "W" when !ctrl: Wireframe = !Wireframe; return true;
                case "H" when !ctrl: ToggleHeights(); return true;
                case "B" when !ctrl: MapEdges = !MapEdges; return true;
                case "F" when !ctrl: ResetCameraAsked?.Invoke(this, EventArgs.Empty); return true;
                case "S" when !ctrl: PickSmartByKey(); return true;
                case "Space": Flat2D = !Flat2D; return true;
                case "D1" or "D2" or "D3" or "D4" or "D5" when !ctrl: PaletteTab = key[1] - '1'; return true;
                default: return !ctrl && PickToolByKey(key);
            }
        }

        public sealed record MenuAction(string Header, string Keys, Action Run);

        /// <summary>The selection's right-click menu; a null is a separator.</summary>
        public IReadOnlyList<MenuAction> SelectionActions => new[]
        {
            new MenuAction("Copy", "Ctrl+C", CopySelection),
            new MenuAction("Cut", "Ctrl+X", CutSelection),
            new MenuAction("Paste", "Ctrl+V", Paste),
            new MenuAction("Delete", "Delete", DeleteSelection),
            new MenuAction("Fill with the brush", "Ctrl+F", FillSelection),
            null,
            new MenuAction("Rotate", null, () => TransformSelection(SelectionTurn.Rotate)),
            new MenuAction("Flip horizontal", null, () => TransformSelection(SelectionTurn.FlipAcross)),
            new MenuAction("Flip vertical", null, () => TransformSelection(SelectionTurn.FlipDown)),
            null,
            new MenuAction("Select none", "Ctrl+D", SelectNone),
        };

        public void BeginStroke(bool shift, bool middle, bool right, bool ctrl = false)
        {
            _declinedMap = -1;
            _kept.Clear();
            _strokeStart = _lastStep;
            (_inStroke, _strokeCaptured) = (true, false);
            if (_showOriginal) ShowOriginal = false;
            if (DetailsTool && !middle && !right)
            {
                (_detailRank, _detailStep, _strokeTool) = (-1, ctrl ? 0 : shift ? -1 : 1, null);
                return;
            }
            _strokeTool = shift ? TerrainTool.Select : middle ? TerrainTool.Fill : null;
            _strokeInverted = right;
        }

        public bool RightDragPaints => _terrainMode && _smart != null;

        public void SelectAll()
        {
            int cellIndex = Math.Max(0, _hover.cell);
            Select(cellIndex, new HashSet<(int x, int z)>(Enumerable.Range(0, MapFile.MapSize * MapFile.MapSize).Select(i => (i % MapFile.MapSize, i / MapFile.MapSize))));
        }

        // Esc (PDSMS): stop pasting and go back to the tool before it, then drop the selection, then Draw.
        public void StepBack()
        {
            if (_pasting)
            {
                DropStamp();
                if (TerrainToolIndex == 0) TerrainToolIndex = _toolBeforePaste;
                Card = new BrushCard { Title = "Nothing picked", Detail = "Pick a tile, or right-click one on the map." };
                GroundNote = "";
                return;
            }
            if (_selection != null) { SelectNone(); return; }
            TerrainToolIndex = 0;
        }

        public bool InSelection(int cellIndex, int col, int row)
            => _selection is (int c, HashSet<(int x, int z)> tiles) && c == cellIndex && tiles.Contains((col, row));

        private (int cell, int col, int row)? _shapeFrom;
        private readonly List<(int col, int row)> _lasso = new List<(int col, int row)>();
        private (int cell, HashSet<(int x, int z)> tiles)? _preview, _selection;
        private TileBrush.Stamp _clipboard;

        public bool HasSelection => _selection != null;
        public bool HasClipboard => _clipboard != null;

        private bool UseTool(int cellIndex, int col, int row)
        {
            if (!_terrainMode || CurrentTool == TerrainTool.Paint) return false;
            if (!MapFile.OnMap(col, row)) return true;
            switch (CurrentTool)
            {
                case TerrainTool.Erase:
                    (int start, int size) = Square;
                    EraseTiles(cellIndex, Enumerable.Range(0, size * size).Select(i => (col + start + i % size, row + start + i / size)).ToList());
                    break;
                case TerrainTool.Fill:
                    if (_shapeFrom != null) break;
                    _shapeFrom = (cellIndex, col, row);
                    ApplyBrush(cellIndex, SameLook(cellIndex, col, row));
                    break;
                case TerrainTool.Wand:
                    if (_shapeFrom != null) break;
                    _shapeFrom = (cellIndex, col, row);
                    Select(cellIndex, SameLook(cellIndex, col, row));
                    break;
                case TerrainTool.Details:
                    ShapeDetail(cellIndex, col, row);
                    break;
                case TerrainTool.Pick:
                    PickGround(cellIndex, col, row);
                    break;
                case TerrainTool.Lasso:
                    if (_shapeFrom is not (int lassoCell, _, _) || lassoCell != cellIndex) { _shapeFrom = (cellIndex, col, row); _lasso.Clear(); }
                    if (_lasso.Count == 0 || _lasso[^1] != (col, row)) _lasso.Add((col, row));
                    _preview = (cellIndex, Lassoed(_lasso));
                    BuildMarks();
                    break;
                default:
                    if (_shapeFrom is not (int c0, int x0, int z0) || c0 != cellIndex) { _shapeFrom = (cellIndex, col, row); (c0, x0, z0) = (cellIndex, col, row); }
                    _preview = (cellIndex, Shape(CurrentTool, x0, z0, col, row));
                    BuildMarks();
                    break;
            }
            return true;
        }

        // Shapes and selections are drawn while dragging and land when the button comes up.
        private void FinishTool()
        {
            if (_preview is (int cell, HashSet<(int x, int z)> tiles))
            {
                if (CurrentTool is TerrainTool.Select or TerrainTool.Lasso) Select(cell, tiles);
                else ApplyBrush(cell, tiles);
            }
            _preview = null;
            _shapeFrom = null;
            _lasso.Clear();
        }

        private static IEnumerable<(int x, int z)> TileLine(int x0, int z0, int x1, int z1, int first)
        {
            int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(z1 - z0)), over = Math.Max(1, steps);
            for (int i = first; i <= Math.Max(first, steps); i++)
                yield return (x0 + (int)Math.Round((x1 - x0) * (double)i / over), z0 + (int)Math.Round((z1 - z0) * (double)i / over));
        }

        private static HashSet<(int x, int z)> Shape(TerrainTool tool, int x0, int z0, int x1, int z1)
        {
            HashSet<(int x, int z)> tiles = new HashSet<(int x, int z)>();
            if (tool == TerrainTool.Line) return new HashSet<(int x, int z)>(TileLine(x0, z0, x1, z1, 0));
            int left = Math.Min(x0, x1), right = Math.Max(x0, x1), top = Math.Min(z0, z1), bottom = Math.Max(z0, z1);
            double cx = (left + right) / 2.0, cz = (top + bottom) / 2.0, rx = (right - left + 1) / 2.0, rz = (bottom - top + 1) / 2.0;
            for (int z = top; z <= bottom; z++)
                for (int x = left; x <= right; x++)
                    if (tool != TerrainTool.Ellipse || Math.Pow((x - cx) / rx, 2) + Math.Pow((z - cz) / rz, 2) <= 1.0) tiles.Add((x, z));
            return tiles;
        }

        private static HashSet<(int x, int z)> Lassoed(List<(int col, int row)> path)
        {
            HashSet<(int x, int z)> tiles = new HashSet<(int x, int z)>(path);
            if (path.Count < 3) return tiles;
            for (int z = path.Min(p => p.row); z <= path.Max(p => p.row); z++)
                for (int x = path.Min(p => p.col); x <= path.Max(p => p.col); x++)
                {
                    bool inside = false;
                    for (int i = 0, j = path.Count - 1; i < path.Count; j = i++)
                        if ((path[i].row > z) != (path[j].row > z)
                            && x < (path[j].col - path[i].col) * (double)(z - path[i].row) / (path[j].row - path[i].row) + path[i].col) inside = !inside;
                    if (inside) tiles.Add((x, z));
                }
            return tiles;
        }

        // Joined tiles that look the same and lie at the same height, as the fill and the wand take them.
        private HashSet<(int x, int z)> SameLook(int cellIndex, int col, int row)
        {
            MapPaint paint = PainterFor(MapAt(cellIndex).map);
            HashSet<(int x, int z)> found = new HashSet<(int x, int z)>();
            if (paint == null) return found;
            HashSet<string>[,] pictures = paint.PicturesByTile();
            if (_paintLayer > 0 && LayersOf(MapAt(cellIndex).map, paint) is Dictionary<string, int> layers)
                foreach (HashSet<string> here in pictures) here?.RemoveWhere(p => layers.GetValueOrDefault(p, 1) != _paintLayer);
            string Look(int x, int z) => MapPaint.PictureKey(pictures[x, z]) + $"@{paint.GroundAt(x, z) ?? -9f:0.000}";
            string want = Look(col, row);
            Queue<(int x, int z)> todo = new Queue<(int x, int z)>();
            todo.Enqueue((col, row));
            while (todo.Count > 0)
            {
                (int x, int z) = todo.Dequeue();
                if (!MapFile.OnMap(x, z) || found.Contains((x, z)) || Look(x, z) != want) continue;
                found.Add((x, z));
                todo.Enqueue((x + 1, z)); todo.Enqueue((x - 1, z)); todo.Enqueue((x, z + 1)); todo.Enqueue((x, z - 1));
            }
            return found;
        }

        private void ApplyBrush(int cellIndex, IEnumerable<(int x, int z)> tiles)
        {
            List<(int col, int row)> list = tiles.Where(t => MapFile.OnMap(t.x, t.z)).ToList();
            if (list.Count == 0) return;
            if (_treeMode) { foreach ((int c, int r) in list.Where(t => t.col % 2 == 0 && t.row % 2 == 0)) PlantTreeAt(cellIndex, c, r); return; }
            if (_kitMode) { PaintKitAt(cellIndex, list); return; }
            if (_smart != null) { SmartAt(cellIndex, list); return; }
            if (_stamp != null)
            {
                _stampFrom = (cellIndex, list.Min(t => t.col), list.Min(t => t.row));
                foreach ((int c, int r) in list) StampAt(cellIndex, c, r);
                return;
            }
            if (_brush == null) { GroundNote = "Pick something to paint with first."; return; }
            PaintGroundTiles(cellIndex, list);
        }

        // Erasing lays the map's plain ground, so nothing is left open to the void below the map.
        private void EraseTiles(int cellIndex, IEnumerable<(int x, int z)> tiles)
        {
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = Layered(map);
            List<(int x, int z)> list = tiles.Where(t => MapFile.OnMap(t.x, t.z) && _strokeTiles.Add((cellIndex, t.x, t.z))).ToList();
            if (paint == null || list.Count == 0) return;
            if (_paintLayer == 0 && (list = EraseOnWater(cellIndex, map, paint, list)).Count == 0) return;
            if (_paintLayer > 1)
            {
                Dictionary<string, int> layers = LayersOf(map, paint);
                paint.TreesTaken.Clear();
                paint.CanopyTaken.Clear();
                Dictionary<(int x, int z), float?> floorAt = list.ToDictionary(t => t, t => paint.GroundAt(t.x, t.z));
                List<(int x, int z)> cleared = list.Where(t => paint.ClearLayer(t.x, t.z, _paintLayer, layers) > 0).ToList();
                if (cleared.Count == 0) return;
                MapPaint.Brush plain = _kits == null ? null : paint.UsualGround(map.PermissionAt, _kits);
                List<(int x, int z)> freed = paint.TreesTaken.Where(t => plain != null && !paint.TreeStands(t.x, t.z)).ToList();
                // Canopy squares walled like the footing were the tree's walls too.
                HashSet<(byte, byte)> treeWalls = paint.TreesTaken.Select(t => (map.Collisions[t.z, t.x], map.Types[t.z, t.x])).ToHashSet();
                HashSet<string>[,] left = paint.PicturesByTile();
                freed.AddRange(paint.CanopyTaken.Where(t => plain != null && !freed.Contains(t) && !paint.TreeStands(t.x, t.z)
                    && !left[t.x, t.z].Any(MapPaint.IsTreePicture) && TilePermissions.IsBlocked(map.Collisions[t.z, t.x])
                    && treeWalls.Contains((map.Collisions[t.z, t.x], map.Types[t.z, t.x]))));
                // Where a tree stood, the plain ground's walls come back and its shadow goes.
                HashSet<string>[,] pictures = paint.PicturesByTile();
                paint.OnLayer = (1, layers);
                foreach ((int x, int z) in freed.Where(t => pictures[t.x, t.z].Any(MapPaint.IsTreeFloor)))
                    if (paint.Put(plain, x, z) is string whynot) { _painters.Remove(map); GroundNote = whynot; return; }
                foreach ((int x, int z) in cleared.Where(t => plain != null && _paintLayer > 1 && floorAt[t] != null && paint.GroundAt(t.x, t.z) == null))
                    if (paint.Put(plain, x, z, at: floorAt[(x, z)]) is string whynot) { _painters.Remove(map); GroundNote = whynot; return; }
                paint.OnLayer = null;
                if (!KeepPainted(map, paint)) return;
                foreach ((int x, int z) in freed) SetWalls(cellIndex, map, x, z, plain.Collision, plain.Type);
                LikeTheirLooks(cellIndex, map, paint, cleared.Except(freed).ToList());
                foreach ((int x, int z) in list.Concat(freed)) _strokePainted.Add((cellIndex, x, z));
                Painted(cellIndex, cell, map);
                return;
            }
            bool Near(int x, int z) => list.Any(t => Math.Abs(t.x - x) <= 3 && Math.Abs(t.z - z) <= 3);
            MapPaint.Brush ground = _kits == null ? null : paint.UsualGround(map.PermissionAt, _kits, near: Near) ?? paint.UsualGround(map.PermissionAt, _kits)
                ?? paint.UsualGround(map.PermissionAt, _kits, anyKind: true);
            List<(int x, int z)> filled = new List<(int x, int z)>();
            List<(int x, int z, byte collision, byte type)> trimmed = new List<(int x, int z, byte collision, byte type)>();
            string refused = null;
            HashSet<(int x, int z)> gap = new HashSet<(int x, int z)>(list);
            float? levelAround = _paintLayer != 0 ? null : MapPaint.Median(gap.SelectMany(t => MapFile.TileAndAround(t.x, t.z)).Distinct()
                .Where(t => MapFile.OnMap(t.x, t.z) && !gap.Contains(t)).Select(t => paint.GroundAt(t.x, t.z)).OfType<float>());
            HashSet<string>[,] before = paint.PicturesByTile();
            if (ground == null && _paintLayer == 1) foreach ((int x, int z) in list) paint.ClearLayer(x, z, 1, LayersOf(map, paint), false);
            else if (ground == null) paint.Clear(list);
            else foreach ((int x, int z) in list) if ((refused = paint.Put(ground, x, z, filled, levelAround)) != null) break;
            if (refused == null && ground != null && _paintLayer == 0)
                refused = paint.Retrim(_kits, filled, trimmed, (x, z) => filled.Contains((x, z)) ? ground.Type : map.Types[z, x], ground,
                                       before, (x, z) => map.Types[z, x]);
            if (refused != null) { _painters.Remove(map); GroundNote = refused; return; }
            if (!KeepPainted(map, paint)) return;
            foreach ((int x, int z) in filled) { SetWalls(cellIndex, map, x, z, ground.Collision, ground.Type); _strokePainted.Add((cellIndex, x, z)); }
            foreach ((int x, int z, byte collision, byte type) in trimmed) { SetWalls(cellIndex, map, x, z, collision, type); _strokePainted.Add((cellIndex, x, z)); }
            Painted(cellIndex, cell, map, filled.Concat(trimmed.Select(t => (t.x, t.z))));
        }

        // Erasing water clears what lies on it. Land in water comes from a ground brush.
        private List<(int x, int z)> EraseOnWater(int cellIndex, MapFile map, MapPaint paint, List<(int x, int z)> list)
        {
            if (_kits == null) return list;
            HashSet<string> water = _kits.Where(k => k.Types != null && k.Types.Any(t => TilePermissions.IsSurfWater(t, RomInfo.GameFamily)))
                .SelectMany(k => k.Core).ToHashSet();
            HashSet<string>[,] pictures = paint.PicturesByTile();
            List<(int x, int z)> wet = list.Where(t => pictures[t.x, t.z].Overlaps(water)).ToList();
            if (wet.Count == 0) return list;
            Dictionary<string, int> layers = LayersOf(map, paint);
            int surface = water.Where(layers.ContainsKey).Select(p => layers[p]).DefaultIfEmpty(1).Max();
            int top = layers.Count == 0 ? 1 : layers.Values.Max();
            List<(int x, int z)> cleared = wet.Where(t => Enumerable.Range(surface + 1, Math.Max(0, top - surface))
                .Sum(n => paint.ClearLayer(t.x, t.z, n, layers)) > 0).ToList();
            if (cleared.Count > 0 && KeepPainted(map, paint))
            {
                LikeTheirLooks(cellIndex, map, paint, cleared);
                foreach ((int x, int z) in cleared) _strokePainted.Add((cellIndex, x, z));
                Painted(cellIndex, MapAt(cellIndex).cell, map);
            }
            return list.Except(wet).ToList();
        }

        // A cleared tile takes the walls and type of tiles that look the same: a rock gone leaves sea.
        private void LikeTheirLooks(int cellIndex, MapFile map, MapPaint paint, List<(int x, int z)> cleared)
        {
            HashSet<string>[,] pictures = paint.PicturesByTile();
            string Look(int x, int z) => MapPaint.PictureKey(pictures[x, z]);
            HashSet<(int x, int z)> skip = new HashSet<(int x, int z)>(cleared);
            Dictionary<string, (byte collision, byte type)> usual = Enumerable.Range(0, MapFile.MapSize * MapFile.MapSize).Select(i => (x: i % MapFile.MapSize, z: i / MapFile.MapSize))
                .Where(t => !skip.Contains(t)).GroupBy(t => Look(t.x, t.z))
                .ToDictionary(g => g.Key, g => g.GroupBy(t => (map.Collisions[t.z, t.x], map.Types[t.z, t.x])).OrderByDescending(h => h.Count()).First().Key);
            foreach ((int x, int z) in cleared)
                if (usual.TryGetValue(Look(x, z), out (byte collision, byte type) walls)) SetWalls(cellIndex, map, x, z, walls.collision, walls.type);
        }

        private void Select(int cellIndex, HashSet<(int x, int z)> tiles)
        {
            _selection = tiles.Count == 0 ? null : (cellIndex, tiles);
            OnPropertyChanged(nameof(HasSelection));
            GroundNote = tiles.Count == 0 ? "" : $"{Plural.Of(tiles.Count, "tile")} selected (right-click for Copy and Cut).";
            BuildMarks();
        }

        public void SelectNone() => Select(-1, new HashSet<(int x, int z)>());

        public void CopySelection()
        {
            if (_selection is not (int cellIndex, HashSet<(int x, int z)> tiles)) return;
            (MapFile map, HeaderMapCell _) = MapAt(cellIndex);
            MapPaint paint = PainterFor(map);
            if (paint == null) return;
            int x0 = tiles.Min(t => t.x), z0 = tiles.Min(t => t.z);
            float floor = paint.GroundAt(x0, z0) ?? 0f;
            List<(int x, int z, MapPaint.Brush tree, List<MapMesh.Face> faces)> trees = paint.TreesOn(tiles);
            HashSet<MapMesh.Face> whole = new HashSet<MapMesh.Face>(trees.SelectMany(t => t.faces));
            if (OffLayer(map, paint) is HashSet<MapMesh.Face> off)
            {
                trees.RemoveAll(t => off.Contains(t.faces[0]));
                whole.UnionWith(off);
            }
            _clipboard = new TileBrush.Stamp
            {
                Across = tiles.Max(t => t.x) - x0 + 1, Down = tiles.Max(t => t.z) - z0 + 1,
                Trees = trees.Select(t => (t.x - x0, t.z - z0, t.tree)).ToList(),
                Squares = tiles.Select(t =>
                {
                    MapPaint.Brush brush = paint.Take(t.x, t.z, whole);
                    foreach (MapPaint.Brush.Piece piece in brush.Pieces)
                        piece.Corners = piece.Corners.Select(c => (c.x, c.y + brush.Ground - floor, c.z)).ToArray();
                    brush.Ground = 0f;
                    return new TileBrush.Square { Dx = t.x - x0, Dz = t.z - z0, Brush = brush, Collision = map.Collisions[t.z, t.x], Type = map.Types[t.z, t.x] };
                }).ToList(),
            };
            OnPropertyChanged(nameof(HasClipboard));
            GroundNote = $"Copied {Plural.Of(tiles.Count, "tile")}.";
        }

        public void CutSelection()
        {
            CopySelection();
            DeleteSelection();
        }

        public void DeleteSelection() => Run(DeleteSelectionAsync, "Deleting the selection failed.");

        private async Task DeleteSelectionAsync()
        {
            if (_selection is not (int cellIndex, HashSet<(int x, int z)> tiles) || !await MayChangeAsync(cellIndex)) return;
            EraseTiles(cellIndex, tiles);
            EndGroundStroke();
        }

        public void FillSelection() => Run(FillSelectionAsync, "Filling the selection failed.");

        private async Task FillSelectionAsync()
        {
            if (_selection is not (int cellIndex, HashSet<(int x, int z)> tiles) || !await MayChangeAsync(cellIndex)) return;
            ApplyBrush(cellIndex, tiles);
            EndGroundStroke();
        }

        // The clipboard becomes the brush: each click lays it down, centred on the tile clicked.
        public void Paste()
        {
            if (_clipboard == null) return;
            if (!_pasting) _toolBeforePaste = TerrainToolIndex;
            Unpick();
            DropSmart();
            _stamp = _clipboard;
            _stampKey = null;
            StampChanged();
            OnTop = false;
            TerrainToolIndex = 0;
            GroundMode = true;
            GroundNote = "Click to paste.";
            _pasting = true;
            CardForClipboard(_clipboard);
        }

        public enum SelectionTurn { Rotate, FlipAcross, FlipDown }

        public void TransformSelection(SelectionTurn how) => Run(() => TransformSelectionAsync(how), "Turning the selection failed.");

        private async Task TransformSelectionAsync(SelectionTurn how)
        {
            if (_selection is not (int cellIndex, HashSet<(int x, int z)> tiles) || !await MayChangeAsync(cellIndex)) return;
            // Turning goes through a copy, but what the user copied stays ready to paste.
            TileBrush.Stamp held = _clipboard;
            CopySelection();
            TileBrush.Stamp selected = _clipboard;
            _clipboard = held;
            OnPropertyChanged(nameof(HasClipboard));
            if (selected == null) return;
            int x0 = tiles.Min(t => t.x), z0 = tiles.Min(t => t.z);
            TileBrush.Stamp turned = Transformed(selected, how);
            EraseTiles(cellIndex, tiles);
            _strokeTiles.Clear();
            TileBrush.Stamp keep = _stamp;
            _stamp = turned;
            bool onTop = _onTop;
            _onTop = false;
            _stampFrom = null;
            int across = turned.Across, down = turned.Down;
            StampAt(cellIndex, x0 + (across - 1) / 2, z0 + (down - 1) / 2);
            _stamp = keep;
            _onTop = onTop;
            EndGroundStroke();
            Select(cellIndex, new HashSet<(int x, int z)>(turned.Squares.Select(q => (x0 + q.Dx, z0 + q.Dz))));
        }

        private static TileBrush.Stamp Transformed(TileBrush.Stamp from, SelectionTurn how)
        {
            float w = MapTileset.TileWidth;
            bool turn = how == SelectionTurn.Rotate, mirror = !turn;
            TileBrush.Stamp to = new TileBrush.Stamp { Across = turn ? from.Down : from.Across, Down = turn ? from.Across : from.Down };
            // Trees keep facing the camera; only their 2x2 blocks move.
            to.Trees = from.Trees.Select(t => how switch
            {
                SelectionTurn.Rotate => (from.Down - 2 - t.Dz, t.Dx, t.Tree),
                SelectionTurn.FlipAcross => (from.Across - 2 - t.Dx, t.Dz, t.Tree),
                _ => (t.Dx, from.Down - 2 - t.Dz, t.Tree),
            }).ToList();
            to.Squares = from.Squares.Select(q =>
            {
                (int dx, int dz) = how switch
                {
                    SelectionTurn.Rotate => (from.Down - 1 - q.Dz, q.Dx),
                    SelectionTurn.FlipAcross => (from.Across - 1 - q.Dx, q.Dz),
                    _ => (q.Dx, from.Down - 1 - q.Dz),
                };
                MapPaint.Brush brush = new MapPaint.Brush { Ground = q.Brush.Ground, Collision = q.Brush.Collision, Type = q.Brush.Type };
                foreach (MapPaint.Brush.Piece p in q.Brush.Pieces)
                {
                    (float x, float y, float z)[] corners = p.Corners.Select(c => how switch
                    {
                        SelectionTurn.Rotate => (w - c.z, c.y, c.x),
                        SelectionTurn.FlipAcross => (w - c.x, c.y, c.z),
                        _ => (c.x, c.y, w - c.z),
                    }).ToArray();
                    // A mirror turns the faces inside out, so their corners run the other way.
                    int[] order = Enumerable.Range(0, corners.Length).ToArray();
                    if (mirror) Array.Reverse(order);
                    MapPaint.Brush.Piece moved = p.With(order.Select(i => corners[i]).ToArray());
                    moved.Anchored = false;
                    moved.OnPicture = p.OnPicture == null ? null : order.Select(i => p.OnPicture[i]).ToArray();
                    moved.Colour = p.Colour == null ? null : order.Select(i => p.Colour[i]).ToArray();
                    moved.Normal = p.Normal == null ? null : order.Select(i => TurnNormal(p.Normal[i], how)).ToArray();
                    moved.ColourLast = p.ColourLast == null ? null : order.Select(i => p.ColourLast[i]).ToArray();
                    brush.Pieces.Add(moved);
                }
                return new TileBrush.Square { Dx = dx, Dz = dz, Brush = brush, Collision = q.Collision, Type = q.Type };
            }).ToList();
            return to;
        }

        // A display-list normal packs three signed 10-bit parts: x, y, z from the low bits.
        private static int TurnNormal(int packed, SelectionTurn how)
        {
            if (packed < 0) return packed;
            static int Part(int n, int at) => ((n >> at) & 0x3FF) << 22 >> 22;
            static int Neg(int n) => Math.Min(511, -n);
            int x = Part(packed, 0), y = Part(packed, 10), z = Part(packed, 20);
            (x, z) = how switch
            {
                SelectionTurn.Rotate => (Neg(z), x),
                SelectionTurn.FlipAcross => (Neg(x), z),
                _ => (x, Neg(z)),
            };
            return (x & 0x3FF) | (y & 0x3FF) << 10 | (z & 0x3FF) << 20;
        }

        private void AddToolMarks(List<float> v)
        {
            if (_preview is (int pc, HashSet<(int x, int z)> pt)) Outline(v, pc, pt, 1f, 0.85f, 0.2f);
            if (_selection is (int sc, HashSet<(int x, int z)> st)) Outline(v, sc, st, 0.3f, 0.75f, 1f);
        }

        private void Outline(List<float> v, int cellIndex, HashSet<(int x, int z)> tiles, float r, float g, float b, float lift = 0.05f)
        {
            (int ci, int cx, int cy) = PaintableCells().FirstOrDefault(c => c.cellIndex == cellIndex);
            if (ci != cellIndex || Model3D == null || !Model3D.TryCellPlacement(cx, cy, out NsbmdRenderModel.CellPlacement cp)) return;
            NsbmdRenderModel m = Model3D;
            float tsx = cp.Width / MapFile.MapSize, tsz = cp.Height / MapFile.MapSize, w = tsx * 0.1f;
            foreach ((int x, int z) in tiles)
            {
                float x0 = cp.OriginX + x * tsx, x1 = x0 + tsx, z0 = cp.OriginZ + z * tsz, z1 = z0 + tsz;
                float y = m.SurfaceY((x0 + x1) / 2, (z0 + z1) / 2) + tsx * lift;
                void Bar(float ax, float az, float bx, float bz) => Flat(v, m, ax, az, bx, bz, y, r, g, b);
                if (!tiles.Contains((x, z - 1))) Bar(x0, z0, x1, z0 + w);
                if (!tiles.Contains((x, z + 1))) Bar(x0, z1 - w, x1, z1);
                if (!tiles.Contains((x - 1, z))) Bar(x0, z0, x0 + w, z1);
                if (!tiles.Contains((x + 1, z))) Bar(x1 - w, z0, x1, z1);
            }
        }
    }
}
