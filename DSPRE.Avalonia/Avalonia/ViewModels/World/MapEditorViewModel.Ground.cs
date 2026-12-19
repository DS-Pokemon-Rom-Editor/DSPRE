using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using DSPRE.Avalonia.Gl;
using DSPRE.Models;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        private bool _groundMode;
        public bool GroundMode
        {
            get => _groundMode;
            set
            {
                if (!Set(ref _groundMode, value)) return;
                OnPropertyChanged(nameof(ShowGroundNote));
                OnPropertyChanged(nameof(ShowBrushSize));
                OnPropertyChanged(nameof(ShowsCopyPermissions));
                if (value) { TreeMode = false; KitMode = false; PaintMode = true; if (_overlayModeIndex != HeightOverlay) OverlayModeIndex = 0; }
                if (_brush == null) GroundNote = "Right-click a tile to pick it as the brush.";
            }
        }

        private bool _treeMode;
        public bool TreeMode
        {
            get => _treeMode;
            set
            {
                if (!Set(ref _treeMode, value)) return;
                if (value) { GroundMode = false; KitMode = false; PaintMode = true; if (_overlayModeIndex != HeightOverlay) OverlayModeIndex = 0; GroundNote = _tree == null ? "Right-click a tree to pick it." : GroundNote; }
                OnPropertyChanged(nameof(ShowGroundNote));
                OnPropertyChanged(nameof(ShowBrushSize));
            }
        }

        public bool ShowGroundNote => _groundMode || _treeMode || _kitMode;

        public bool ShowsBrushCursor => PaintMode && Model3D != null;

        public float[] CursorMesh { get; private set; }
        public int CursorVertexCount { get; private set; }
        public event EventHandler CursorChanged;
        private (int cell, int col, int row) _hover = (-1, -1, -1);

        public void HoverTile(int cellIndex, int col, int row)
        {
            if (_treeMode && col >= 0) { col = col / 2 * 2; row = row / 2 * 2; }
            if (_hover == (cellIndex, col, row)) return;
            _hover = (cellIndex, col, row);
            if (_terrainMode) DescribeHover();
            BuildMarks();
        }

        public void BuildMarks()
        {
            (int cellIndex, int col, int row) = _hover;
            (int start, int size) = _treeMode ? (0, 2) : _groundMode || _kitMode ? Square : (0, 1);
            int across = size, down = size;
            if (_groundMode && _stamp != null && col >= 0) (col, row, across, down) = StampBounds(col, row);
            else { col += start; row += start; }
            List<float> v = new List<float>(48);
            if (PaintMode && Gating.Gates.Shows("Beta.MapPainting")) AddWalkMarks(v);
            AddToolMarks(v);
            AddOriginalMarks(v);
            (int ci, int cx, int cy) = PaintableCells().FirstOrDefault(c => c.cellIndex == cellIndex);
            if (col >= 0 && ci == cellIndex && Model3D != null && Model3D.TryCellPlacement(cx, cy, out NsbmdRenderModel.CellPlacement cp))
            {
                NsbmdRenderModel m = Model3D;
                float tsx = cp.Width / MapFile.MapSize, tsz = cp.Height / MapFile.MapSize;
                float x0 = cp.OriginX + col * tsx, x1 = x0 + across * tsx, z0 = cp.OriginZ + row * tsz, z1 = z0 + down * tsz;
                float y = new[] { (x0, z0), (x1, z0), (x0, z1), (x1, z1), ((x0 + x1) / 2, (z0 + z1) / 2) }.Max(c => m.SurfaceY(c.Item1, c.Item2)) + tsx * 0.05f;
                float w = tsx * 0.12f;
                void Bar(float ax, float az, float bx, float bz) => Flat(v, m, ax, az, bx, bz, y, 1f, 0.85f, 0.2f);
                Bar(x0, z0, x1, z0 + w);
                Bar(x0, z1 - w, x1, z1);
                Bar(x0, z0, x0 + w, z1);
                Bar(x1 - w, z0, x1, z1);
            }
            CursorMesh = v.Count == 0 ? null : v.ToArray();
            CursorVertexCount = v.Count / 8;
            CursorChanged?.Invoke(this, EventArgs.Empty);
        }

        private bool _kitMode;
        public bool KitMode
        {
            get => _kitMode;
            set
            {
                if (!Set(ref _kitMode, value)) return;
                if (value) { GroundMode = false; TreeMode = false; PaintMode = true; if (_overlayModeIndex != HeightOverlay) OverlayModeIndex = 0; _ = LoadKitsAsync(); }
                OnPropertyChanged(nameof(ShowGroundNote));
                OnPropertyChanged(nameof(ShowBrushSize));
                OnPropertyChanged(nameof(ShowTop));
                OnPropertyChanged(nameof(ShowLevel));
                OnPropertyChanged(nameof(ShowRamp));
            }
        }


        private int _kitIndex;
        public int KitIndex
        {
            get => _kitIndex;
            set
            {
                if (!Set(ref _kitIndex, value)) return;
                OnPropertyChanged(nameof(ShowTop));
                OnPropertyChanged(nameof(ShowLevel));
                OnPropertyChanged(nameof(ShowRamp));
                bool twoWide = _kits != null && value >= 0 && value < _kits.Count && _kits[value].TwoWide;
                if (Set(ref _brushSize, twoWide && _chosenSize == 0 ? 1 : _chosenSize, nameof(BrushSize))) BuildMarks();
                if (!_autoPick) _ = OfferPicturesAsync(picked: true);
            }
        }
        private bool _autoPick;

        // Asked once per pack for each path or water.
        private readonly HashSet<(string kit, int pack)> _asked = new HashSet<(string kit, int pack)>();
        private readonly Dictionary<(string kit, int pack), bool> _lacks = new Dictionary<(string kit, int pack), bool>();

        private bool LacksPictures(EdgeKit kit)
        {
            if (_lacks.TryGetValue((kit.Name, _mapTilesetIndex), out bool lacks)) return lacks;
            byte[] bytes = MapPack(_mapTilesetIndex);
            return _lacks[(kit.Name, _mapTilesetIndex)] = bytes != null && PictureCopy.Lacking(bytes, kit.Pictures()).Count > 0;
        }

        // Other areas get copies only after the map is changed everywhere.
        private bool OthersStillLack(string label, List<(string picture, string colours)> wanted)
            => !_asked.Contains(("others " + label, _mapTilesetIndex)) && OthersLack(wanted);

        private bool OthersLack(List<(string picture, string colours)> wanted)
        {
            if (!_shareSettled.Contains(ShownMapIndex())) return false;
            string key = $"others {ShownMapIndex()} " + string.Join(",", wanted.Select(w => w.picture));
            if (_lacks.TryGetValue((key, _mapTilesetIndex), out bool lacks)) return lacks;
            return _lacks[(key, _mapTilesetIndex)] = OtherAreasOfShownMap(_areaId).Select(a => Textures.PackOf(a)).Distinct().Where(p => p != _mapTilesetIndex)
                .Any(p => MapPack(p) is byte[] bytes && PictureCopy.Lacking(bytes, wanted).Count > 0);
        }

        private async Task OfferPicturesAsync(bool picked)
        {
            if (CurrentKit is not EdgeKit kit || _area == null || _mapTilesetIndex < 0) return;
            bool own = _asked.Add((kit.Name, _mapTilesetIndex));
            bool others = !picked && OthersStillLack(kit.Name, kit.Pictures().ToList()) && _asked.Add(("others " + kit.Name, _mapTilesetIndex));
            if (!own && !others) return;
            await LendPicturesAsync(kit.Name, kit.Pictures(), othersToo: !picked);
        }

        private bool _lending;
        private readonly System.Threading.SemaphoreSlim _textureAsk = new System.Threading.SemaphoreSlim(1, 1);

        // Texture questions wait their turn: each reads the pack only after the one before has changed it.
        private async Task OneTextureQuestionAsync(Func<Task> ask)
        {
            await _textureAsk.WaitAsync();
            _lending = true;
            try { await ask(); }
            finally { _lending = false; _textureAsk.Release(); }
        }

        private Task LendPicturesAsync(string label, IEnumerable<(string picture, string colours)> wanted, bool othersToo = true)
            => _area == null || _mapTilesetIndex < 0 ? Task.CompletedTask : OneTextureQuestionAsync(() => LendPicturesNowAsync(label, wanted, othersToo));

        private async Task LendPicturesNowAsync(string label, IEnumerable<(string picture, string colours)> wanted, bool othersToo)
        {
            int pack = _mapTilesetIndex;
            byte area = _areaId;
            byte[] bytes = MapPack(pack);
            List<(string picture, string colours)> lacking = bytes == null ? new List<(string picture, string colours)>() : PictureCopy.Lacking(bytes, wanted);
            if (bytes == null) return;
            if (lacking.Count == 0)
            {
                if (othersToo && await LendToAreasAsync(OtherAreasOfShownMap(area), pack, wanted.ToList()) is int helped && helped > 0)
                {
                    _lacks.Clear();
                    GroundNote = $"Added the textures for {label} to {Plural.Of(helped, "other area")} showing this map.";
                }
                return;
            }
            List<string> copied = new List<string>();
            NsbtxWriter.Result made = await PreviewFileGate.RunAsync(() => PictureCopy.AddTo(bytes, lacking, copied,
                picture => _lendFrom.TryGetValue(picture, out int from) ? from : -1));
            if (made.Whynot != null) { GroundNote = $"{label}'s textures couldn't be copied: {made.Whynot}"; return; }
            NsbtxWriter.Contents had = NsbtxWriter.Read(bytes), grown = NsbtxWriter.Read(made.Bytes);
            byte[] buildingPack = BuildingModelTextureSets.UploadedFor(_area);
            NsbtxWriter.Contents buildings = buildingPack == null ? null : NsbtxWriter.Read(buildingPack);
            bool shared = SharedPack(pack, area);
            int palettesOnly = lacking.Count(l => had.Textures.Contains(l.picture)), textures = lacking.Count - palettesOnly;
            string what = string.Join(" and ", new[] { textures > 0 ? Plural.Of(textures, "texture") : null, palettesOnly > 0 ? Plural.Of(palettesOnly, "palette") : null }.Where(w => w != null));
            string need = $"{label} needs {what} that map textures {pack} lacks: {string.Join(", ", copied)}.\n\n";
            string size = "\n\n" + (textures > 0
                ? $"Map textures grow from {had.TextureBytes / 1024.0:0.0} KB to {grown.TextureBytes / 1024.0:0.0} KB, {(grown.TextureBytes + (buildings?.TextureBytes ?? 0)) / 1024.0:0.0} KB with buildings. The field holds {MapFile.FieldTextureBytes / 1024} KB."
                : $"Palettes grow from {had.PaletteBytes / 1024.0:0.0} KB to {grown.PaletteBytes / 1024.0:0.0} KB, {(grown.PaletteBytes + (buildings?.PaletteBytes ?? 0)) / 1024.0:0.0} KB with buildings. The field holds {MapFile.FieldPaletteBytes / 1024} KB.");
            bool over = grown.TextureBytes + (buildings?.TextureBytes ?? 0) > MapFile.FieldTextureBytes
                     || grown.PaletteBytes + (buildings?.PaletteBytes ?? 0) > MapFile.FieldPaletteBytes;
            if (over) size += "\n\nThat is more than the field holds, so some textures may show garbled.";
            List<byte> alsoShown = othersToo ? OtherAreasOfShownMap(area) : new List<byte>();
            if (alsoShown.Count > 0) size += $"\n\nThe map also shows in area {string.Join(", ", alsoShown)}, so the textures go there too.";
            global::Avalonia.Controls.Window owner = _owner as global::Avalonia.Controls.Window;
            Answer copy = shared ? SettingsManager.Settings.SharedPackTexturesChoice : SettingsManager.Settings.OwnPackTexturesChoice;
            Answer place = SettingsManager.Settings.OwnPackPlaceChoice;
            // A shared pack grows only as a copy; one only this area uses can also grow in place.
            bool intoPack = !shared && place != Answer.No;
            bool go = copy != Answer.No;
            if (go && !shared && place == Answer.Ask)
            {
                DialogHelper.MsgResult where = await DialogHelper.AskThreeWayAsync(need + $"Only area {area} uses map textures {pack}. Add them to it, or make new map textures?" + size,
                    "Add textures", $"Add to map textures {pack}", "New map textures", "Leave them grey", owner);
                go = where != DialogHelper.MsgResult.Cancel;
                intoPack = where == DialogHelper.MsgResult.Yes;
            }
            else if (copy == Answer.Ask)
                go = await DialogHelper.AskYesNoAsync(need + (intoPack ? $"Add them to map textures {pack}? Only area {area} uses it."
                                                                       : $"Copy them into new map textures for area {area}?") + size, "Add textures", owner);
            if (!go)
            {
                GroundNote = $"{label} shows grey without its textures.";
                return;
            }
            // The question waits for the user; another map or pack may be shown by now.
            if (_mapTilesetIndex != pack || _areaId != area || !(MapPack(pack) ?? new byte[0]).AsSpan().SequenceEqual(bytes))
            {
                GroundNote = $"Map textures {pack} changed meanwhile, so nothing was copied.";
                return;
            }
            int newPack = pack;
            if (intoPack) Textures.PutPack(pack, made.Bytes);
            else Textures.PointArea(area, newPack = Textures.AddPack(made.Bytes));
            int others = await LendToAreasAsync(alsoShown, pack, wanted.ToList());
            _lacks.Clear();
            MeasureTextures();
            RebuildPreview();
            string into = others > 0 ? $"map textures {newPack} and {Plural.Of(others, "other area")}" : $"map textures {newPack}";
            GroundNote = TexturesTooBig ? $"Added {what} to {into}, but the textures are more than the field holds." : $"Added {what} to {into}.";
        }

        private int ShownMapIndex() => IsHeaderView ? MapIndexOfCell(Math.Max(0, SelectedHeaderMapIndex)) : _selectedMapIndex;

        private List<byte> OtherAreasOfShownMap(byte area)
            => ShownMapIndex() is int mapIndex && mapIndex >= 0 ? AreasUsingMap(mapIndex, out _).Where(a => a != area).ToList() : new List<byte>();

        // A map other areas also show draws grey there unless their map textures get the copies too.
        private async Task<int> LendToAreasAsync(List<byte> areas, int donePack, List<(string picture, string colours)> wanted)
        {
            int done = 0;
            HashSet<int> packs = new HashSet<int> { donePack };
            foreach (byte other in areas)
            {
                int areaPack = Textures.PackOf(other);
                if (!packs.Add(areaPack) || MapPack(areaPack) is not byte[] bytes) continue;
                List<(string picture, string colours)> lacking = PictureCopy.Lacking(bytes, wanted);
                if (lacking.Count == 0) continue;
                NsbtxWriter.Result made = await PreviewFileGate.RunAsync(() => PictureCopy.AddTo(bytes, lacking, new List<string>(),
                    picture => _lendFrom.TryGetValue(picture, out int from) ? from : -1));
                if (made.Whynot != null) { AppLogger.Warn($"Textures for area {other}: {made.Whynot}"); continue; }
                if (SharedPack(areaPack, other)) Textures.PointArea(other, Textures.AddPack(made.Bytes));
                else Textures.PutPack(areaPack, made.Bytes);
                done++;
            }
            return done;
        }

        // Tiles taken from other maps keep their textures' names; the pack copies them like Terrain's.
        private async Task OfferBorrowedPicturesAsync(MapFile map)
        {
            NsbmdFile file = map?.MapModelData == null ? null : NsbmdFile.Read(map.MapModelData, out _);
            byte[] pack = MapPack(_mapTilesetIndex);
            if (file == null || pack == null) return;
            List<(string picture, string colours)> wanted = Enumerable.Range(0, file.MaterialCount)
                .Select(m => (file.Pictures.FirstOrDefault(p => p.Materials.Contains(m))?.Name, file.Colours.FirstOrDefault(c => c.Materials.Contains(m))?.Name ?? ""))
                .Where(w => w.Item1 != null).Distinct().ToList();
            Dictionary<string, List<int>> holders = await PreviewFileGate.RunAsync(() => PictureCopy.Holders.Value);
            List<(string picture, string colours)> lent = PictureCopy.Lacking(pack, wanted).Where(l => holders.ContainsKey(l.picture)).ToList();
            if (lent.Count == 0 || !_asked.Add((string.Join(",", lent.Select(l => l.picture)), _mapTilesetIndex))) return;
            await LendPicturesAsync("The map", lent);
        }

        // Copied textures went away, so the questions about them may be asked again.
        private void ForgetCopiedTextures()
        {
            _asked.Clear();
            _lacks.Clear();
            ForgetPictures();
        }

        private bool SharedPack(int pack, byte area)
        {
            foreach (int i in ArchiveMembers.Ids(DirNames.AreaData))
            {
                if (i == area) continue;
                try { if (Textures.PackOf((byte)i) == pack) return true; }
                catch (Exception ex) { AppLogger.WarnOnce("MapEditorViewModel.SharedPack", ex); return true; }
            }
            return false;
        }

        private List<EdgeKit> _kits;
        private readonly Dictionary<MapFile, float?> _strokeRim = new Dictionary<MapFile, float?>();
        private readonly Dictionary<MapFile, MapPaint.TerrainStroke> _strokeTerrain = new Dictionary<MapFile, MapPaint.TerrainStroke>();
        private (int cell, MapPaint.TerrainStroke stroke)? _strokeAcross;

        public ObservableCollection<string> TopNames { get; } = new ObservableCollection<string> { "Grass top", "Rock top" };

        private int _topIndex;
        public int TopIndex { get => _topIndex; set => Set(ref _topIndex, value); }

        public ObservableCollection<string> RampNames { get; } = new ObservableCollection<string> { "Steps", "Slope" };
        private int _rampIndex;
        public int RampIndex
        {
            get => _rampIndex;
            set { if (Set(ref _rampIndex, Math.Max(0, value))) GroundNote = _rampIndex == 1 ? "Drag along a cliff to slope it." : "Drag along a cliff to put stairs in."; }
        }
        private EdgeKit CurrentKit => _kits != null && _kitIndex >= 0 && _kitIndex < _kits.Count ? _kits[_kitIndex] : null;

        public bool ShowRamp => _kitMode && CurrentKit is EdgeKit k && k.Walkable && k.Raises > 0;

        private bool _exactLevel;
        public bool ExactLevel { get => _exactLevel; set { if (Set(ref _exactLevel, value)) { OnPropertyChanged(nameof(ShowTop)); OnPropertyChanged(nameof(LevelColumnIndex)); } } }

        private int _level = 1;
        public int Level { get => _level; set { if (Set(ref _level, Math.Clamp(value, -15, 15))) OnPropertyChanged(nameof(LevelColumnIndex)); } }

        public bool ShowLevel => _kitMode && ShapesTerrain;

        public bool ShowTop => _kitMode && ShapesTerrain && (!CurrentKit.Lowers || _exactLevel);

        private bool ShapesTerrain => CurrentKit is EdgeKit k && k.Raises > 0 && !k.Walkable;

        // A neighbouring map of this header's layout, for terrain that runs past a map's edge.
        private (int cell, MapPaint paint, int x, int z, float rise)? Neighbour(int cellIndex, int x, int z)
        {
            if (cellIndex < 0 || cellIndex >= _headerCells.Count) return null;
            HeaderMapCell from = _headerCells[cellIndex];
            int cx = from.CellX + (int)Math.Floor(x / (double)MapFile.MapSize), cy = from.CellY + (int)Math.Floor(z / (double)MapFile.MapSize);
            int found = _headerCells.FindIndex(c => c.CellX == cx && c.CellY == cy);
            if (found < 0 || !Paintable(_headerCells[found]) || found != cellIndex && HoldForSharing(found)) return null;
            if (CurrentKit is EdgeKit crossing && OtherAreaLacks(found, crossing.Pictures()) != null) return null;
            MapPaint paint = PainterFor(_headerCells[found].Map);
            if (paint == null) return null;
            return (found, paint, ((x % MapFile.MapSize) + MapFile.MapSize) % MapFile.MapSize, ((z % MapFile.MapSize) + MapFile.MapSize) % MapFile.MapSize, _headerCells[found].AltitudeY - from.AltitudeY);
        }

        // A kit whose textures this pack lacks asks to copy them first.
        private EdgeKit KitToPaint()
        {
            if (CurrentKit is not EdgeKit kit || _lending) return null;
            bool own = !_asked.Contains((kit.Name, _mapTilesetIndex)) && LacksPictures(kit);
            if (!own && !OthersStillLack(kit.Name, kit.Pictures().ToList())) return kit;
            if (_area == null)
            {
                GroundNote = $"Map {_selectedMapIndex} has no header: {kit.Name} shows grey.";
                return kit;
            }
            Run(() => OfferPicturesAsync(picked: false), "Copying the textures failed.");
            return null;
        }

        private void ShapeAt(int cellIndex, List<(int col, int row)> tiles)
        {
            if (KitToPaint() is not EdgeKit kit) return;
            if (OtherAreaLacks(cellIndex, kit.Pictures()) is string lacks) { GroundNote = lacks; return; }
            tiles = tiles.Where(t => _strokeTiles.Add((cellIndex, t.col, t.row))).ToList();
            if (tiles.Count == 0) return;
            (MapFile map, HeaderMapCell _) = MapAt(cellIndex);
            MapPaint paint = PainterFor(map);
            if (paint == null) return;
            List<(int x, int z, byte collision, byte type)> painted = new List<(int x, int z, byte collision, byte type)>();
            List<(int x, int z)> moved = new List<(int x, int z)>();
            MapPaint.Beyond beyond = (x, z) => Neighbour(cellIndex, x, z) is { } n ? (n.paint, n.x, n.z, n.rise) : null;
            if (_strokeAcross is (int from, MapPaint.TerrainStroke went) && from != cellIndex && from < _headerCells.Count)
                _strokeTerrain[map] = new MapPaint.TerrainStroke { Base = went.Base - (_headerCells[cellIndex].AltitudeY - _headerCells[from].AltitudeY), Target = went.Target };
            string refused = ShapeGround(map, paint, kit, tiles, painted, moved, beyond);
            if (_strokeTerrain.TryGetValue(map, out MapPaint.TerrainStroke now)) _strokeAcross = (cellIndex, now);
            Dictionary<int, (MapFile map, MapPaint paint)> touched = new Dictionary<int, (MapFile map, MapPaint paint)>();
            (int cell, int x, int z) Home((int x, int z) t) => MapFile.OnMap(t.x, t.z) ? (cellIndex, t.x, t.z)
                : Neighbour(cellIndex, t.x, t.z) is { } n ? (n.cell, n.x, n.z) : (-1, 0, 0);
            foreach ((int x, int z) in moved.Concat(painted.Select(p => (p.x, p.z))))
                if (Home((x, z)) is (int c, _, _) && c >= 0 && !touched.ContainsKey(c)) touched[c] = (_headerCells[c].Map, PainterFor(_headerCells[c].Map));
            if (refused != null || _strokeHeld)
            {
                foreach ((MapFile m, MapPaint _) in touched.Values.Append((map, paint))) _painters.Remove(m);
                if (_strokeHeld) foreach ((int col, int row) in tiles) _strokeTiles.Remove((cellIndex, col, row));
                else GroundNote = refused;
                return;
            }
            // Every touched map must fit before any changes, or a neighbour shows paint it never saves.
            List<(MapFile map, MapPaint paint, byte[] bytes)> fitted = new List<(MapFile map, MapPaint paint, byte[] bytes)>();
            foreach ((MapFile m, MapPaint p) in touched.Values)
            {
                if (PaintedBytes(m, p) is not byte[] made)
                {
                    foreach ((MapFile other, MapPaint _) in touched.Values) _painters.Remove(other);
                    return;
                }
                fitted.Add((m, p, made));
            }
            foreach ((MapFile m, MapPaint p, byte[] made) in fitted) Keep(m, p, made);
            foreach ((int x, int z, byte collision, byte type) in painted)
            {
                (int c, int lx, int lz) = Home((x, z));
                if (c < 0) continue;
                SetWalls(c, _headerCells[c].Map, lx, lz, collision, type);
                _strokePainted.Add((c, lx, lz));
            }
            foreach ((int x, int z) in moved.Concat(painted.Select(p => (p.x, p.z))))
            {
                (int c, int lx, int lz) = Home((x, z));
                if (c < 0) continue;
                MapFile m = _headerCells[c].Map;
                if (!_reground.TryGetValue(m, out HashSet<(int x, int z)> squares)) _reground[m] = squares = new HashSet<(int x, int z)>();
                squares.Add((lx, lz));
                _headerCells[c].Dirty = true;
                _strokeCells.Add(c);
            }
            SelectedHeaderMapIndex = cellIndex;
            MarkDirty();
            _strokeChanged = true;
            if (_sinceRedraw.ElapsedMilliseconds > Math.Max(150, 3 * _redrawMs)) RedrawGround();
        }

        private string ShapeGround(MapFile map, MapPaint paint, EdgeKit cliff, List<(int col, int row)> tiles, List<(int x, int z, byte collision, byte type)> painted,
                                   List<(int x, int z)> moved, MapPaint.Beyond beyond = null)
        {
            MapPaint.Brush ground = paint.UsualGround(map.PermissionAt, _kits);
            MapPaint.Brush top = _topIndex == 1 && !cliff.Lowers ? cliff.Middle : ground;
            MapPaint.TerrainStroke stroke = _strokeTerrain.TryGetValue(map, out MapPaint.TerrainStroke had) ? had : null;
            string refused;
            if (_exactLevel && ground != null)
            {
                // Levels count walls above the map's usual ground: raise what is lower, then lower what is higher.
                stroke ??= new MapPaint.TerrainStroke { Base = ground.Ground, Target = _level };
                refused = paint.Shape(cliff, top, ground, 1, tiles, painted, moved, ref stroke, beyond)
                    ?? paint.Shape(cliff, ground, ground, -1, tiles, painted, moved, ref stroke, beyond);
            }
            else refused = paint.Shape(cliff, top, ground, cliff.Lowers ? -1 : 1, tiles, painted, moved, ref stroke, beyond);
            if (stroke != null) _strokeTerrain[map] = stroke;
            return refused;
        }

        // Learned edges, answers and painters belong to one project.
        private void ForgetProjectPainting()
        {
            // Saved members stay in a store and would be written into the next project.
            _staged = new PendingArchiveWrites();
            _headersUsing.Clear();
            _walks = null;
            _platesToClear.Clear();
            _previewAreas.Clear();
            _kits = null;
            _asked.Clear();
            _lacks.Clear();
            _askedTiles.Clear();
            _shareSettled.Clear();
            _copies.Clear();
            _headersToSave.Clear();
            _hiddenLayers.Clear();
            ForgetPictures();
            ForgetShownMaps();
            ForgetBrushes();
            if (_terrainMode) _ = LoadKitsAsync();
        }

        private void ForgetBrushes()
        {
            DropStamp();
            DropSmart();
            GroundMode = TreeMode = KitMode = false;
            _brush = _tree = null;
            _clipboard = null;
            _terrainPick = null;
            _lendFrom.Clear();
            _libraryRead.Clear();
            _libraryReading.Clear();
            _libraryFailed.Clear();
            _libraryGeneration++;
            _libraryPacks = new Dictionary<MapTileset.Tile, int>();
            _libraryPictures = new Dictionary<string, (byte[] rgba, int w, int h)>();
            LibraryPick = null;
            HasLibrary = false;
            LibraryNote = "";
            Library.Open(null, 0, GameFamily);
            Tileset.Open(null, 0, GameFamily);
            OnPropertyChanged(nameof(HasClipboard));
        }

        private async Task LoadKitsAsync()
        {
            if (_kits != null) return;
            List<EdgeKit> kits = null;
            await BusyOverlay.RunAsync("Reading every map…", null,
                () => kits = MapKits.Learned.Value, _owner as global::Avalonia.Controls.Window);
            _kits = kits == null ? new List<EdgeKit>() : new List<EdgeKit>(kits);
            int raise = _kits.FindIndex(k => k.Raises > 0 && !k.Walkable);
            if (raise >= 0) _kits.Insert(raise + 1, _kits[raise].Lowering("Lower ground"));
            FillDetailKinds();
            _autoPick = true;
            KitIndex = -1;
            KitIndex = 0;
            _autoPick = false;
            GroundNote = _kits.Count == 0 ? "This game's maps have no paths, water or cliffs." : "Drag to paint, and edges join automatically.";
            if (_terrainMode) FillKinds();
        }

        private MapPaint.Brush _tree;
        private byte _treeCollision, _treeType;

        private string _groundNote = "";
        public string GroundNote
        {
            get => _groundNote;
            private set { if (Set(ref _groundNote, value) && !_terrainMode && !string.IsNullOrEmpty(value)) StatusText = value; }
        }

        private MapPaint.Brush _brush;
        private byte _brushCollision, _brushType;

        private readonly Dictionary<MapFile, (MapPaint paint, byte[] bytes)> _painters = new Dictionary<MapFile, (MapPaint, byte[])>();
        private readonly HashSet<(int cell, int col, int row)> _strokeTiles = new HashSet<(int, int, int)>();
        private readonly Stopwatch _sinceRedraw = Stopwatch.StartNew();
        private long _redrawMs;
        private bool _strokeChanged;
        private readonly HashSet<int> _strokeCells = new HashSet<int>();

        // Every paint step ends here, so walking heights and the grey-tile check see every map.
        private void Painted(int cellIndex, HeaderMapCell cell, MapFile map, IEnumerable<(int x, int z)> reground = null)
        {
            if (reground != null)
            {
                if (!_reground.TryGetValue(map, out HashSet<(int x, int z)> moved)) _reground[map] = moved = new HashSet<(int x, int z)>();
                moved.UnionWith(reground);
            }
            if (cell != null) { cell.Dirty = true; SelectedHeaderMapIndex = cellIndex; }
            MarkDirty();
            _strokeChanged = true;
            _strokeCells.Add(cellIndex);
            if (_sinceRedraw.ElapsedMilliseconds > Math.Max(150, 3 * _redrawMs)) RedrawGround();
        }

        private (MapFile map, HeaderMapCell cell) MapAt(int cellIndex)
        {
            if (IsHeaderView)
                return cellIndex >= 0 && cellIndex < _headerCells.Count ? (_headerCells[cellIndex].Map, _headerCells[cellIndex]) : (null, null);
            return (_map, null);
        }

        // Undo and the model window replace the model bytes, so drop a painter whose bytes changed
        private readonly HashSet<byte[]> _offsetModels = new HashSet<byte[]>(ReferenceEqualityComparer.Instance);

        private MapPaint PainterFor(MapFile map)
        {
            if (map?.MapModelData == null) return null;
            if (_painters.TryGetValue(map, out (MapPaint paint, byte[] bytes) had) && ReferenceEquals(had.bytes, map.MapModelData))
            {
                had.paint.OnLayer = null;
                return had.paint;
            }
            // Painting reads polygons without node offsets, so on these maps it would miss the drawn floor.
            if (_offsetModels.Contains(map.MapModelData) || NsbmdFile.Read(map.MapModelData, out _) is NsbmdFile { MovesNodes: true })
            {
                _offsetModels.Add(map.MapModelData);
                GroundNote = "This map's model moves its nodes, so Terrain can't paint it.";
                return null;
            }
            RememberOriginal(map);
            MapPaint made = MapPaint.Read(map.MapModelData, out string whynot);
            if (made == null) { GroundNote = "This map's model can't be painted: " + whynot; return null; }
            _painters[map] = (made, map.MapModelData);
            return made;
        }

        public void PickGround(int cellIndex, int col, int row, bool listPieces = false)
        {
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = PainterFor(map);
            if (paint == null) return;
            if (_terrainMode)
            {
                Unpick();
                DropStamp();
                DropSmart();
                if (listPieces) ListPieces(cellIndex, col, row);
                else ClearPieces();
                if (paint.TakeTree(col, row) != null) TreeMode = true;
                else GroundMode = true;
            }
            if (_treeMode)
            {
                MapPaint.Brush tree = paint.TakeTree(col, row);
                if (tree == null) { GroundNote = "No single tree stands there."; return; }
                _tree = tree;
                _treeCollision = map.Collisions[row, col];
                _treeType = map.Types[row, col];
                GroundNote = $"Tree from map {(cell != null ? cell.MapIndex : _selectedMapIndex)}.";
                CardForTaken(tree, _treeCollision, _treeType, col, row);
                return;
            }
            _brush = paint.Take(col, row, OffLayer(map, paint));
            _brushCollision = map.Collisions[row, col];
            _brushType = map.Types[row, col];
            string from = cell != null ? $"map {cell.MapIndex}" : $"map {_selectedMapIndex}";
            CardForTaken(_brush, _brushCollision, _brushType, col, row);
            GroundNote = _brush.Pieces.Count == 0
                ? $"Tile {col}, {row} of {from} is empty, so painting with it clears tiles."
                : $"Brush: tile {col}, {row} of {from}.";
        }

        // The pointer can skip tiles between moves, so a stroke paints the whole line from the last tile.
        private (int cell, int col, int row)? _strokeLast;

        public ObservableCollection<string> BrushSizes { get; } = new ObservableCollection<string> { "1×1", "2×2", "3×3", "5×5" };

        // Two-wide paths need 2×2, so keep the picked size for the next brush.
        private int _brushSize, _chosenSize;
        public int BrushSize { get => _brushSize; set { _chosenSize = value; if (Set(ref _brushSize, value)) BuildMarks(); } }

        public bool ShowBrushSize => (_groundMode || _kitMode) && _stamp == null;
        public bool HasStamp => _stamp != null;
        public bool ShowsCopyPermissions => _groundMode || _stamp != null;

        private void StampChanged()
        {
            OnPropertyChanged(nameof(ShowBrushSize));
            OnPropertyChanged(nameof(HasStamp));
            OnPropertyChanged(nameof(ShowsCopyPermissions));
        }

        private static readonly int[] BrushSpans = { 1, 2, 3, 5 };
        private (int from, int size) Square => (-(BrushSpans[_brushSize] - 1) / 2, BrushSpans[_brushSize]);

        public void PaintGround(int cellIndex, int col, int row)
        {
            if (_showOriginal) ShowOriginal = false;
            if (_treeMode) { PlantTreeAt(cellIndex, col, row); return; }
            if (_groundMode && _stamp != null) { StampAt(cellIndex, col, row); return; }
            if (!_kitMode && _smart == null && _brush == null) { GroundNote = "Right-click a tile to pick it as the brush first."; return; }
            // Layer numbers differ from map to map, so a stroke on one layer stays on its map.
            if (_paintLayer > 0 && !_kitMode && _smart == null && _strokeLast is (int startedOn, int _, int _) && startedOn != cellIndex) return;
            (int cell, int col, int row)? from = _strokeLast;
            _strokeLast = (cellIndex, col, row);
            List<(int col, int row)> line = new List<(int col, int row)> { (col, row) };
            if (from is (int fromCell, int c0, int r0) && fromCell == cellIndex) line = TileLine(c0, r0, col, row, 1).ToList();
            (int start, int size) = Square;
            bool acrossMaps = _kitMode && IsHeaderView && ShapesTerrain;
            List<(int col, int row)> tiles = line
                .SelectMany(t => Enumerable.Range(0, size * size).Select(i => (t.col + start + i % size, t.row + start + i / size)))
                .Where(t => acrossMaps || MapFile.OnMap(t.Item1, t.Item2)).Distinct().ToList();
            if (_groundMode && _smart != null) { SmartAt(cellIndex, tiles.Where(t => _strokeTiles.Add((cellIndex, t.col, t.row))).ToList()); return; }
            if (acrossMaps) { ShapeAt(cellIndex, tiles); return; }
            if (_kitMode) { PaintKitAt(cellIndex, tiles); return; }
            foreach ((int c, int r) in tiles) PaintGroundTile(cellIndex, c, r);
        }

        // A ground taken from another map asks once per pack to copy textures this pack lacks.
        private bool GroundToPaint()
        {
            if (_lending) return false;
            if (_brush == null || _area == null || _mapTilesetIndex < 0) return true;
            List<(string picture, string colours)> wanted = _brush.Pieces.Where(p => !string.IsNullOrEmpty(p.Picture))
                .Select(p => (p.Picture, p.Colours ?? "")).Distinct().ToList();
            string key = "ground " + string.Join(",", wanted.Select(w => w.picture));
            if (wanted.Count == 0) return true;
            if (!_lacks.TryGetValue((key, _mapTilesetIndex), out bool lacks))
                _lacks[(key, _mapTilesetIndex)] = lacks = MapPack(_mapTilesetIndex) is byte[] bytes && PictureCopy.Lacking(bytes, wanted).Count > 0;
            bool own = lacks && !_asked.Contains((key, _mapTilesetIndex));
            bool others = OthersStillLack(key, wanted);
            if (!own && !others) return true;
            _asked.Add((key, _mapTilesetIndex));
            if (others) _asked.Add(("others " + key, _mapTilesetIndex));
            Run(() => LendPicturesAsync(wanted[0].picture, wanted), "Copying the textures failed.");
            return false;
        }

        private void PaintGroundTile(int cellIndex, int col, int row) => PaintGroundTiles(cellIndex, new List<(int col, int row)> { (col, row) });

        // A shape lays all its tiles before trimming edges, so filled-in water leaves no banks inside.
        private void PaintGroundTiles(int cellIndex, List<(int col, int row)> tiles)
        {
            if (!GroundToPaint()) return;
            if (_brush != null && OtherAreaLacks(cellIndex, _brush.Pieces.Where(p => !string.IsNullOrEmpty(p.Picture))
                    .Select(p => (p.Picture, p.Colours ?? ""))) is string lacks) { GroundNote = lacks; return; }
            tiles = tiles.Where(t => _strokeTiles.Add((cellIndex, t.col, t.row))).ToList();
            if (tiles.Count == 0) return;
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = Layered(map);
            if (paint == null) return;

            List<(int x, int z)> filled = new List<(int x, int z)>();
            List<(int x, int z, byte collision, byte type)> trimmed = new List<(int x, int z, byte collision, byte type)>();
            HashSet<string>[,] before = paint.PicturesByTile();
            Dictionary<(int col, int row), float?> land = tiles.ToDictionary(t => t, t => LandOnWater(map, paint, t.col, t.row));
            // Water with no land beside it takes the level found at the shape's shores.
            float? shore = MapPaint.Median(land.Values.OfType<float>());
            foreach ((int col, int row) t in tiles.Where(t => land[t] == null && TilePermissions.IsSurfWater(map.Types[t.row, t.col], RomInfo.GameFamily)
                                                             && !TilePermissions.IsSurfWater(_brushType, RomInfo.GameFamily)))
                land[t] = shore;
            string refused = null;
            foreach ((int col, int row) in tiles)
                if ((refused = paint.Put(_brush, col, row, filled, land[(col, row)])) != null) break;
            if (refused == null && _kits != null && _paintLayer == 0)
                refused = paint.Retrim(_kits, filled, trimmed, (x, z) => filled.Contains((x, z)) ? _brushType : map.Types[z, x],
                                       before: before, typeBefore: (x, z) => map.Types[z, x]);
            if (refused != null)
            {
                _painters.Remove(map);
                GroundNote = refused;
                return;
            }
            if (!KeepPainted(map, paint)) return;
            foreach ((int x, int z) in filled)
            {
                if (_copyPermissions && SetsWalls(map, paint, x, z)) SetWalls(cellIndex, map, x, z, _brushCollision, _brushType);
                _strokeTiles.Add((cellIndex, x, z));
                _strokePainted.Add((cellIndex, x, z));
            }
            foreach ((int x, int z, byte collision, byte type) in trimmed)
            {
                if (_copyPermissions) SetWalls(cellIndex, map, x, z, collision, type);
                _strokePainted.Add((cellIndex, x, z));
            }
            Painted(cellIndex, cell, map);
        }

        // Missing textures are only copied into this area's map textures, so another area's map refuses.
        private string OtherAreaLacks(int cellIndex, IEnumerable<(string picture, string colours)> wanted)
        {
            HeaderMapCell cell = IsHeaderView && cellIndex >= 0 && cellIndex < _headerCells.Count ? _headerCells[cellIndex] : null;
            if (cell == null || cell.AreaId == _areaId) return null;
            List<(string picture, string colours)> list = wanted.ToList();
            string key = $"area {cell.AreaId} " + string.Join(",", list.Select(w => w.picture));
            if (!_lacks.TryGetValue((key, _mapTilesetIndex), out bool lacks))
            {
                int pack = Textures.PackOf(cell.AreaId);
                _lacks[(key, _mapTilesetIndex)] = lacks = pack != _mapTilesetIndex && MapPack(pack) is byte[] bytes && PictureCopy.Lacking(bytes, list).Count > 0;
            }
            if (!lacks) return null;
            return $"Map {cell.MapIndex}'s area lacks these textures, so paint it from header {cell.HeaderId}.";
        }

        // Land painted on water sits at the ground around it, not on the water's bed.
        private float? LandOnWater(MapFile map, MapPaint paint, int x, int z)
        {
            if (_kits == null || !TilePermissions.IsSurfWater(map.Types[z, x], RomInfo.GameFamily)
                || TilePermissions.IsSurfWater(_brushType, RomInfo.GameFamily)) return null;
            return MapPaint.Median(MapFile.TileAndAround(x, z).Where(t => MapFile.OnMap(t.x, t.z) && t != (x, z)
                && !TilePermissions.IsSurfWater(map.Types[t.z, t.x], RomInfo.GameFamily)).Select(t => paint.GroundAt(t.x, t.z)).OfType<float>());
        }

        private void PaintKitAt(int cellIndex, List<(int col, int row)> tiles)
        {
            if (KitToPaint() is not EdgeKit kit) return;
            if (OtherAreaLacks(cellIndex, kit.Pictures()) is string lacks) { GroundNote = lacks; return; }
            tiles = tiles.Where(t => _strokeTiles.Add((cellIndex, t.col, t.row))).ToList();
            if (tiles.Count == 0) return;
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = PainterFor(map);
            if (paint == null) return;
            List<(int x, int z, byte collision, byte type)> painted = new List<(int x, int z, byte collision, byte type)>();
            float? rim = _strokeRim.TryGetValue(map, out float? had) ? had : null;
            List<(int x, int z)> raised = new List<(int x, int z)>();
            List<BdhcBuild.Piece> platesBefore = map.KeptPlates?.ToList();
            string refused = kit.Walkable ? PlaceStairs(map, paint, kit, tiles, painted) : kit.Raises > 0
                ? ShapeGround(map, paint, kit, tiles, painted, raised)
                : paint.PaintKind(kit, tiles, painted, (x, z) => map.Types[z, x], ref rim);
            if (refused != null)
            {
                _painters.Remove(map);
                map.KeptPlates = platesBefore;
                GroundNote = refused;
                return;
            }
            _strokeRim[map] = rim;
            if (!KeepPainted(map, paint)) { map.KeptPlates = platesBefore; return; }
            foreach ((int x, int z, byte collision, byte type) in painted)
            {
                SetWalls(cellIndex, map, x, z, collision, type);
                _strokePainted.Add((cellIndex, x, z));
            }
            Painted(cellIndex, cell, map, raised.Concat(painted.Select(t => (t.x, t.z))));
        }

        // Stairs get separate sloped plates; the terrain builder only lays gentler slopes
        private string PlaceStairs(MapFile map, MapPaint paint, EdgeKit stairs, List<(int col, int row)> tiles, List<(int x, int z, byte collision, byte type)> set)
        {
            EdgeKit cliff = _kits.FirstOrDefault(k => k.Raises > 0 && !k.Walkable && !k.Lowers);
            if (cliff == null) return "This game's maps have no cliffs to put stairs on.";
            MapPaint.Brush ground = _rampIndex == 1 ? paint.UsualGround(map.PermissionAt, _kits) : null;
            foreach ((int x, int z) in tiles)
            {
                float foot;
                (int x, int z) uphill;
                string whynot = _rampIndex == 1 ? paint.Slope(ground, cliff, x, z, set, out foot, out uphill)
                    : paint.Stair(stairs, cliff, x, z, set, out foot, out uphill);
                if (whynot != null) { GroundNote = whynot; continue; }
                float height = _rampIndex == 1 ? cliff.Raises : stairs.Raises, rise = height * BdhcBuild.UnitsPerModel;
                map.KeptPlates.RemoveAll(p => BdhcBuild.SquaresUnder(p).Contains((x, z)));
                map.KeptPlates.Add(BdhcBuild.Square(x, z, (foot + height / 2) * BdhcBuild.UnitsPerModel, uphill.x * rise, uphill.z * rise));
            }
            return null;
        }

        private void PlantTreeAt(int cellIndex, int col, int row)
        {
            if (_tree == null) { GroundNote = "Right-click a tree to pick it first."; return; }
            if (!_strokeTiles.Add((cellIndex, col / 2 * 2, row / 2 * 2))) return;
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = PainterFor(map);
            if (paint == null) return;
            TerrainRow mixed = _mixTrees && _terrainPick is (TerrainPart.Tree, _) && TerrainTrees.Count > 1 ? MixedTree() : null;
            MapPaint.Brush tree = mixed?.Brush ?? _tree;
            byte collision = mixed?.Collision ?? _treeCollision, type = mixed?.Type ?? _treeType;
            if (paint.PlantTree(tree, col, row) is string refused) { _painters.Remove(map); GroundNote = refused; return; }
            if (!KeepPainted(map, paint)) return;
            for (int z = row / 2 * 2; z <= Math.Min(MapFile.MapSize - 1, row / 2 * 2 + 1); z++)
                for (int x = col / 2 * 2; x <= Math.Min(MapFile.MapSize - 1, col / 2 * 2 + 1); x++)
                {
                    SetWalls(cellIndex, map, x, z, collision, type);
                    _strokePainted.Add((cellIndex, x, z));
                }
            Painted(cellIndex, cell, map);
        }

        private bool KeepPainted(MapFile map, MapPaint paint)
        {
            if (PaintedBytes(map, paint) is not byte[] bytes) return false;
            bool unchanged = map.MapModelData != null && bytes.AsSpan().SequenceEqual(map.MapModelData);
            if (unchanged) { _painters[map] = (paint, map.MapModelData); return true; }
            Keep(map, paint, bytes);
            return true;
        }

        private byte[] PaintedBytes(MapFile map, MapPaint paint)
        {
            byte[] bytes = paint.Save(out string whynot);
            if (bytes != null && bytes.Length <= MapFile.ModelRoom) return bytes;
            _painters.Remove(map);
            GroundNote = bytes == null ? "The tile couldn't be painted: " + whynot
                : $"The model would be {bytes.Length:n0} bytes, but the game has room for {MapFile.ModelRoom:n0}.";
            return null;
        }

        private void Keep(MapFile map, MapPaint paint, byte[] bytes)
        {
            map.LoadMapModel(bytes, showMessages: false);
            _painters[map] = (paint, map.MapModelData);
            CountMap();
        }

        public bool TexturesTooBig { get; private set; }

        // Read when the packs change, not per stroke: map and building textures share the field's memory.
        private void MeasureTextures()
        {
            (int tex, int pal) Size(byte[] pack) => pack != null && NsbtxWriter.Read(pack) is NsbtxWriter.Contents c ? (c.TextureBytes, c.PaletteBytes) : (0, 0);
            byte[] map = MapPack(_mapTilesetIndex);
            byte[] buildings = BuildingModelTextureSets.UploadedFor(_area);
            (int mapTex, int mapPal) = Size(map);
            (int bldTex, int bldPal) = Size(buildings);
            int tex = mapTex + bldTex, pal = mapPal + bldPal;
            TexturesFull = Math.Min(1.0, tex / (double)MapFile.FieldTextureBytes);
            PalettesFull = Math.Min(1.0, pal / (double)MapFile.FieldPaletteBytes);
            TexturesText = map == null ? "" : $"{tex / 1024}/{MapFile.FieldTextureBytes / 1024} KB";
            PalettesText = map == null ? "" : $"{Math.Max(1, pal / 1024)}/{MapFile.FieldPaletteBytes / 1024} KB";
            foreach (string name in new[] { nameof(TexturesFull), nameof(PalettesFull), nameof(TexturesText), nameof(PalettesText), nameof(TexturesBar), nameof(PalettesBar) })
                OnPropertyChanged(name);
            TexturesTooBig = tex > MapFile.FieldTextureBytes || pal > MapFile.FieldPaletteBytes;
            OnPropertyChanged(nameof(TexturesTooBig));
        }

        public void EndGroundStroke()
        {
            FinishTool();
            _strokeHeld = false;
            _strokeTool = null;
            _strokeInverted = false;
            _strokeTiles.Clear();
            _strokeRim.Clear();
            _strokeTerrain.Clear();
            _strokeAcross = null;
            _strokeLast = null;
            _stampFrom = null;
            if (_strokeChanged) RedrawGround();
            foreach (int cellIndex in _strokeCells)
            {
                (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
                int pack = cell == null || cell.AreaId == _areaId ? _mapTilesetIndex : Textures.PackOf(cell.AreaId);
                if (map != null && MapImportCheck.Note(map, pack, MapPack(pack)) is string grey) GroundNote = grey;
            }
            _strokeCells.Clear();
            if (Reground()) RecordUndo();
            else TakeBackStroke();
            _inStroke = false;
            NoteWalks();
        }

        // Squares whose ground moved in this stroke, per map, so the walking heights follow the model.
        private readonly Dictionary<MapFile, HashSet<(int x, int z)>> _reground = new Dictionary<MapFile, HashSet<(int x, int z)>>();

        private bool Reground()
        {
            bool followed = true;
            foreach ((MapFile map, HashSet<(int x, int z)> squares) in _reground)
            {
                MapMesh mesh = map.MapModelData == null ? null : MapMesh.Read(map.MapModelData, out _);
                MapPaint paint = PainterFor(map);
                if (mesh == null || paint == null || squares.Count == 0) continue;
                byte[] terrain = BdhcBuild.ForMap(mesh, map.Collisions, map.Bdhc, out string whynot, map.KeptPlates,
                    (c, r) => squares.Contains((c, r)), (c, r) => squares.Contains((c, r)) && paint.GroundAt(c, r) is float g ? g * BdhcBuild.UnitsPerModel : null);
                if (terrain != null) map.Bdhc = terrain;
                else { GroundNote = "Stroke undone because the walking heights couldn't follow: " + whynot; followed = false; }
            }
            _reground.Clear();
            return followed;
        }

        private void RedrawGround()
        {
            _strokeChanged = false;
            Stopwatch took = Stopwatch.StartNew();
            RebuildPreview();
            PaintedTile?.Invoke(this, EventArgs.Empty);
            _redrawMs = took.ElapsedMilliseconds;
            _sinceRedraw.Restart();
        }
    }
}
