using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using DSPRE.Models;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        public MapTilesViewModel Tileset { get; } = new MapTilesViewModel { AppendsHere = false };

        public bool HasTileset => Tileset.Ready;
        private void RaiseTilesetTips() { OnPropertyChanged(nameof(AppendTip)); OnPropertyChanged(nameof(ExportTilesetTip)); }
        public string AppendTip => HasTileset ? "Add another tileset's tiles" : "Needs a tileset first";
        public string ExportTilesetTip => HasTileset ? "The tileset as .obj" : "Needs a tileset first";
        public string BuildHereTip => IsSingleMap ? "Replaces the single map shown" : "Needs the Single map view";

        public bool HasPdsmsMap => Tileset.ProjectMaps.Count > 0;

        public bool BuildPdsmsMap(bool bringInBuildings)
        {
            if (!IsSingleMap || _map == null || !HasPdsmsMap) return false;
            AimTileset();
            Tileset.Apply(bringInBuildings);
            _painters.Remove(_map);
            BuildPreview();
            RefreshBuildings();
            MarkDirty();
            OnPropertyChanged(nameof(Collisions));
            OnPropertyChanged(nameof(Types));
            MapLoaded?.Invoke(this, EventArgs.Empty);
            RefillTerrain();
            GroundNote = Tileset.Warning ?? Tileset.Note;
            return true;
        }

        private bool _holdTileQuestions;

        /// <summary>Builds the chosen PDSMS map here; the import review to show, or null.</summary>
        public async Task<MapImportReviewViewModel> BuildPdsmsMapAsync(Func<bool> stillOpen)
        {
            global::Avalonia.Controls.Window owner = _owner as global::Avalonia.Controls.Window;
            if (!await DialogHelper.AskYesNoAsync("Replace this map with the PDSMS map? Ctrl+Z puts it back.", "PDSMS map", owner)) return null;
            (byte[,] collisions, byte[,] types) permissionsBefore = PermissionsNow();
            bool built = false;
            // A build picks a tile midway, so that tile's question waits for the build's.
            _holdTileQuestions = true;
            try
            {
                await Tileset.ApplyAskingAsync(owner, stillOpen, bringIn => built = BuildPdsmsMap(bringIn));
                if (built) await OneTextureQuestionAsync(OfferBuiltPicturesNowAsync);
            }
            finally { _holdTileQuestions = false; }
            return built ? ReviewImport(permissionsBefore) : null;
        }

        private async Task OfferBuiltPicturesNowAsync()
        {
            // The picked tile's textures go in the same question, so it isn't asked again right after.
            IEnumerable<string> picked = _stamp?.Squares.SelectMany(q => q.Brush.Pieces).Select(p => p.Picture).Where(p => !string.IsNullOrEmpty(p));
            if (_stampKey is (int tile, byte _)) _askedTiles.Add((tile, _mapTilesetIndex));
            if (!Tileset.HasOwnPictures || ReviewTextures == null || Tileset.PlanPicturesInUseAnd(picked) is not MapTilesViewModel.TexturePlan plan) return;
            if (!await ReviewAsync(plan)) return;
            string failed = PutPictures(plan);
            GroundNote = failed ?? Tileset.Note;
            BuildPreview();
            MapLoaded?.Invoke(this, EventArgs.Empty);
            RefillTerrain();
        }

        private bool _onTop;
        public bool OnTop { get => _onTop; set => Set(ref _onTop, value); }

        private bool _copyPermissions = true;
        public bool CopyPermissions { get => _copyPermissions; set => Set(ref _copyPermissions, value); }

        public Func<MapTilesViewModel.TexturePlan, Task<bool>> ReviewTextures { get; set; }

        // With the review dialog skipped by setting, the pack question is asked here.
        private async Task<bool> ReviewAsync(MapTilesViewModel.TexturePlan plan)
        {
            Answer choice = SettingsManager.Settings.TilesetTexturesChoice;
            if (choice == Answer.No) return false;
            // Textures that don't fit, or names already taken, always get the review.
            if (choice == Answer.Ask || plan.TooBig || plan.Pictures.Any(p => p.Clash)) return await ReviewTextures(plan);
            if (!plan.AskOwnPack) return true;
            DialogHelper.MsgResult where = await DialogHelper.AskThreeWayAsync(
                $"Only this area uses map textures {plan.OwnPack}. Add the tileset's textures to it, or make new map textures?", "Add textures",
                $"Add to map textures {plan.OwnPack}", "New map textures", "Leave them grey", _owner as global::Avalonia.Controls.Window);
            plan.IntoOwnPack = where == DialogHelper.MsgResult.Yes;
            return where != DialogHelper.MsgResult.Cancel;
        }

        private TileBrush.Stamp _stamp;
        private (int tile, byte turn)? _stampKey;
        private (int cell, int x, int z)? _stampFrom;
        private readonly HashSet<(int tile, int pack)> _askedTiles = new HashSet<(int tile, int pack)>();
        private bool _watchingTileset, _importing;

        private void WatchTileset()
        {
            if (_watchingTileset) return;
            _watchingTileset = true;
            Tileset.PropertyChanged += OnTilesetChanged;
            Tileset.Changed += (_, _) => { if (!_importing && _stamp != null && _stampKey != null) { _stampKey = null; PickTilesetTile(offer: false); } };
        }

        private void OnTilesetChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MapTilesViewModel.Ready)) { OnPropertyChanged(nameof(HasTileset)); OnPropertyChanged(nameof(HasSmartDrawings)); RaiseTilesetTips(); }
            if (!_importing && e.PropertyName is nameof(MapTilesViewModel.Brush) or nameof(MapTilesViewModel.Turn)) PickTilesetTile();
            else if (!_importing && _smartPick >= 0 && e.PropertyName == nameof(MapTilesViewModel.SmartIndex)) SmartPick = Tileset.SmartIndex;
            else if (!_importing && _stamp != null && _stampKey != null && e.PropertyName is string edited
                     && edited is not (nameof(MapTilesViewModel.TileSearch) or nameof(MapTilesViewModel.TileViewIndex))
                     && (edited.StartsWith("Cell") || edited.StartsWith("Tile") || edited.StartsWith("Look") || edited.StartsWith("Collision")))
            { _stampKey = null; PickTilesetTile(); }
        }

        private void AimTileset()
        {
            (MapFile map, HeaderMapCell cell) = IsHeaderView ? MapAt(Math.Max(0, SelectedHeaderMapIndex)) : (_map, null);
            if (map == null) return;
            byte area = cell?.AreaId ?? (byte)Math.Max(0, (int)_areaId);
            Tileset.Textures = Textures;
            if (Tileset.Tileset == null) Tileset.Open(map, area, GameFamily);
            else Tileset.Retarget(map, area, GameFamily);
            int index = cell?.MapIndex ?? _selectedMapIndex;
            Tileset.AreasOfMap = () => AreasUsingMap(cell?.MapIndex ?? index, out _);
        }

        // The tileset list refills while it changes; that must not pick a tile.
        private void WhileImporting(Action change)
        {
            _importing = true;
            try { change(); }
            finally { _importing = false; }
        }

        private string PutPictures(MapTilesViewModel.TexturePlan plan)
        {
            int keep = Tileset.Brush;
            string failed = null;
            WhileImporting(() => { failed = Tileset.PutPicturesIntoTheRom(plan); if (Tileset.Brush != keep) Tileset.Brush = keep; });
            return failed;
        }

        private void TilesetChanged(bool replaced)
        {
            Tileset.Brush = -1;
            if (replaced) { OnPropertyChanged(nameof(HasTileset)); OnPropertyChanged(nameof(HasPdsmsMap)); RaiseTilesetTips(); }
            OnPropertyChanged(nameof(HasSmartDrawings));
            GroundNote = Tileset.Warning ?? Tileset.Note;
        }

        public bool HasTileStamp => _stamp != null && _stampKey != null;

        public void AppendTiles(string path)
        {
            WhileImporting(() => Tileset.AddTilesFrom(path));
            TilesetChanged(replaced: false);
        }

        public void AppendMapTiles(int mapIndex)
        {
            if (mapIndex < 0) return;
            MapFile other;
            try { other = new MapFile(new System.IO.MemoryStream(_archive.Read(mapIndex) ?? throw new System.IO.FileNotFoundException($"Map {mapIndex} is missing.")), GameFamily, false, false); }
            catch (Exception ex) { GroundNote = $"Map {mapIndex} couldn't be read: {ex.Message}"; return; }
            if (!HasTileset) TilesetFromMap();
            WhileImporting(() => Tileset.AddTilesFromMap(other, $"map {mapIndex}"));
            TilesetChanged(replaced: false);
        }

        public void TilesetFromMap()
        {
            WatchTileset();
            AimTileset();
            WhileImporting(Tileset.TakeApart);
            TilesetChanged(replaced: true);
        }

        public void ImportTileset(string path)
        {
            WatchTileset();
            AimTileset();
            WhileImporting(() => Tileset.BringIn(path));
            TilesetChanged(replaced: true);
        }

        // Another brush was picked; the tileset list lets go so the same tile can be picked again.
        private void DropStamp()
        {
            _pasting = false;
            LetGoOfLibraryPick();
            if (_stamp == null && _stampKey == null) return;
            _stamp = null;
            _stampKey = null;
            StampChanged();
            Tileset.Brush = -1;
        }

        // A refresh after the tileset changes keeps the same tile, so only a pick asks about its textures.
        private void PickTilesetTile(bool offer = true)
        {
            MapTileset set = Tileset.Tileset;
            if (!_terrainMode || set == null || Tileset.Brush < 0 || Tileset.Brush >= set.Tiles.Count) return;
            (int tile, byte turn) key = (Tileset.Brush, (byte)Tileset.Turn);
            if (_stamp != null && _stampKey == key) return;
            TileBrush.Stamp stamp = TileBrush.Of(set, key.tile, key.turn, out string whynot);
            if (stamp == null) { GroundNote = whynot; return; }
            Unpick();
            DropSmart();
            LetGoOfLibraryPick();
            _pasting = false;
            _stamp = stamp;
            _stampKey = key;
            StampChanged();
            OnTop = !stamp.Squares.Any(q => q.Brush.HasGround(Solid));
            CardForStamp(set, key.tile, stamp);
            GroundMode = true;
            GroundNote = $"{set.Tiles[key.tile].Name}: click or drag to place it.";
            if (offer) DrawAfterPick();
            if (offer) Run(() => OfferTilePicturesAsync(set.Tiles[key.tile].Name, new[] { stamp }, (key.tile, _mapTilesetIndex)), "Copying the textures failed.");
        }

        // See-through texels make a decal, not ground; a texture the area lacks counts as solid
        private bool Solid(MapPaint.Brush.Piece piece)
        {
            UsePicturesOf(_mapTilesetIndex);
            if (!Tileset.Picture(piece.Picture, piece.Colours ?? "", out byte[] rgba, out _, out _)
                && !Pictures.Get(piece.Picture, piece.Colours ?? "", out rgba, out _, out _)) return true;
            for (int i = 3; i < rgba.Length; i += 4) if (rgba[i] < 255) return false;
            return true;
        }

        // Tileset textures go in through its texture plan; the rest are copied from other areas
        private Task OfferTilePicturesAsync(string label, IReadOnlyCollection<TileBrush.Stamp> stamps, (int tile, int pack) asked)
            => stamps.Count == 0 || _holdTileQuestions || !_askedTiles.Add(asked) ? Task.CompletedTask : OneTextureQuestionAsync(() => OfferTilePicturesNowAsync(label, stamps));

        private async Task OfferTilePicturesNowAsync(string label, IReadOnlyCollection<TileBrush.Stamp> stamps)
        {
            byte[] bytes = MapPack(_mapTilesetIndex);
            if (bytes == null) return;
            List<(string picture, string colours)> wanted = stamps.SelectMany(s => s.Squares).SelectMany(q => q.Brush.Pieces)
                .Where(p => !string.IsNullOrEmpty(p.Picture)).Select(p => (p.Picture, p.Colours ?? "")).Distinct().ToList();
            List<(string picture, string colours)> lacking = PictureCopy.Lacking(bytes, wanted);
            if (lacking.Count == 0) return;
            MapTileset set = Tileset.Tileset;
            List<string> own = lacking.Select(l => l.picture).Where(p => set != null && set.PictureFiles.ContainsKey(p)).Distinct().ToList();
            if (own.Count > 0 && ReviewTextures != null && Tileset.PlanPictures(own) is MapTilesViewModel.TexturePlan plan)
            {
                if (!await ReviewAsync(plan)) { GroundNote = "The tile shows grey without its textures."; return; }
                if (PutPictures(plan) is string failed) { GroundNote = failed; return; }
                GroundNote = Tileset.Note;
                MeasureTextures();
            }
            List<(string picture, string colours)> rest = lacking.Where(l => !own.Contains(l.picture)).ToList();
            if (rest.Count > 0 && _area != null) await LendPicturesNowAsync(label, rest, othersToo: true);
        }

        private (int col, int row, int across, int down) StampBounds(int col, int row)
        {
            int ox = col - _stamp.FootX - (_stamp.Across - 1) / 2, oz = row - _stamp.FootZ - (_stamp.Down - 1) / 2;
            IEnumerable<(int Dx, int Dz)> all = _stamp.Squares.Select(q => (q.Dx, q.Dz)).Concat(_stamp.Trees.SelectMany(t => new[] { (t.Dx, t.Dz), (t.Dx + 1, t.Dz + 1) }));
            if (!all.Any()) return (col, row, 1, 1);
            int minX = all.Min(q => q.Dx), minZ = all.Min(q => q.Dz);
            return (ox + minX, oz + minZ, all.Max(q => q.Dx) - minX + 1, all.Max(q => q.Dz) - minZ + 1);
        }

        // Tree rows clear in 2 x 2 blocks, so clear the whole stamp once, not per square
        private string LayStamp(MapPaint paint, int ox, int oz, float? at, List<(int x, int z, byte? collision, byte? type)> laid, List<(int x, int z)> filled)
        {
            List<(TileBrush.Square q, int x, int z)> squares = _stamp.Squares.Select(q => (q, x: ox + q.Dx, z: oz + q.Dz))
                .Where(s => MapFile.OnMap(s.x, s.z)).ToList();
            bool once = !_onTop && _paintLayer == 0 && squares.Count > 1;
            List<(int x, int z)> spilled = new List<(int x, int z)>();
            if (once)
            {
                HashSet<(int x, int z)> cleared = new HashSet<(int x, int z)>(squares.Select(s => (s.x, s.z)));
                List<(int x, int z)> next = cleared.ToList();
                while (next.Count > 0)
                {
                    paint.TreesTaken.Clear();
                    paint.Clear(next);
                    next = paint.TreesTaken.Where(cleared.Add).ToList();
                    spilled.AddRange(next);
                }
            }
            foreach ((TileBrush.Square q, int x, int z) in squares)
            {
                List<(int x, int z)> put = new List<(int x, int z)>();
                if (paint.Put(q.Brush, x, z, put, at, onTop: _onTop, clear: !once) is string refused) return refused;
                filled.AddRange(put);
                laid.AddRange(put.Select(p => (p.x, p.z, q.Collision, q.Type)));
            }
            foreach ((int x, int z) in spilled)
            {
                TileBrush.Square near = squares.OrderBy(s => Math.Abs(s.x - x) + Math.Abs(s.z - z)).First().q;
                if (paint.Put(near.Brush, x, z, filled, at, fillTrees: false, clear: false) is string refused) return refused;
            }
            return null;
        }

        private static IEnumerable<(string picture, string colours)> StampPictures(TileBrush.Stamp stamp)
            => stamp.Squares.SelectMany(q => q.Brush.Pieces).Concat(stamp.Trees.SelectMany(t => t.Tree.Pieces))
                .Where(p => !string.IsNullOrEmpty(p.Picture)).Select(p => (p.Picture, p.Colours ?? "")).Distinct();

        private sealed record PlacedTile(MapFile Map, int X0, int Z0, int X1, int Z1, HashSet<string> Pictures, bool OnTop);
        private readonly List<PlacedTile> _placed = new List<PlacedTile>();

        private void StampAt(int cellIndex, int col, int row)
        {
            if (_stampFrom is (int c0, int x0, int z0) && c0 == cellIndex)
            {
                if (((col - x0) % _stamp.Across + _stamp.Across) % _stamp.Across != 0
                    || ((row - z0) % _stamp.Down + _stamp.Down) % _stamp.Down != 0) return;
            }
            else _stampFrom = (cellIndex, col, row);
            if (!_strokeTiles.Add((cellIndex, col, row))) return;
            if (OtherAreaLacks(cellIndex, StampPictures(_stamp)) is string lacks) { GroundNote = lacks; return; }

            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = Layered(map);
            if (paint == null) return;
            int ox = col - _stamp.FootX - (_stamp.Across - 1) / 2, oz = row - _stamp.FootZ - (_stamp.Down - 1) / 2;
            List<(int x, int z, byte? collision, byte? type)> laid = new List<(int x, int z, byte? collision, byte? type)>();
            List<(int x, int z)> filled = new List<(int x, int z)>();
            string refused = null;
            float? at = paint.GroundAt(Math.Clamp(col, 0, MapFile.MapSize - 1), Math.Clamp(row, 0, MapFile.MapSize - 1));
            HashSet<string>[,] before = paint.PicturesByTile();
            refused = LayStamp(paint, ox, oz, at, laid, filled);
            foreach ((int dx, int dz, MapPaint.Brush tree) in _stamp.Trees)
            {
                int x = ox + dx, z = oz + dz;
                if (refused != null || !MapFile.OnMap(x, z)) continue;
                refused = paint.PlantTree(tree, x, z);
            }
            List<(int x, int z, byte collision, byte type)> trimmed = new List<(int x, int z, byte collision, byte type)>();
            Dictionary<(int x, int z), byte?> newType = laid.GroupBy(l => (l.x, l.z)).ToDictionary(g => g.Key, g => g.Last().type);
            if (refused == null && _kits != null && !_onTop && _paintLayer == 0)
                refused = paint.Retrim(_kits, filled, trimmed, (x, z) => newType.TryGetValue((x, z), out byte? t) && t != null ? t.Value : map.Types[z, x],
                                       before: before, typeBefore: (x, z) => map.Types[z, x], keepTiles: true);
            if (refused != null) { _painters.Remove(map); GroundNote = refused; return; }
            if (!KeepPainted(map, paint)) return;
            foreach ((int x, int z, byte? collision, byte? type) in laid)
            {
                if (_copyPermissions && SetsWalls(map, paint, x, z)) SetWalls(cellIndex, map, x, z, collision, type);
                _strokeTiles.Add((cellIndex, x, z));
                _strokePainted.Add((cellIndex, x, z));
            }
            foreach ((int x, int z, byte collision, byte type) in trimmed)
            {
                if (_copyPermissions) SetWalls(cellIndex, map, x, z, collision, type);
                _strokePainted.Add((cellIndex, x, z));
            }
            _placed.Add(new PlacedTile(map, ox, oz, ox + _stamp.Across - 1, oz + _stamp.Down - 1, StampPictures(_stamp).Select(p => p.picture).ToHashSet(), _onTop));
            Painted(cellIndex, cell, map, _onTop ? null : filled);
        }
    }
}
