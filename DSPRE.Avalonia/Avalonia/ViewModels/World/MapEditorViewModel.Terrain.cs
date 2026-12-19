using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DSPRE.Models;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;
using AvBitmap = global::Avalonia.Media.Imaging.Bitmap;

namespace DSPRE.Avalonia.ViewModels.World
{
    public sealed class TerrainRow : System.ComponentModel.INotifyPropertyChanged
    {
        private AvBitmap _picture;
        public string Name { get; init; }
        public string Tip { get; init; }
        // Screen readers hear the textures with the count, not the count alone.
        public string Label => $"{Name ?? string.Join(" + ", Brush?.Pieces.Select(p => p.Picture).Where(p => p != null).Distinct().Take(3) ?? [])}, {Tip}";
        public AvBitmap Picture { get => _picture; init => _picture = value; }
        internal IReadOnlyList<(AvBitmap Picture, int Frames)> Flip { get; init; }
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        internal void ShowStep(long step)
        {
            if (Flipbook.At(Flip, step) is not AvBitmap at || at == _picture) return;
            _picture = at;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Picture)));
        }
        public Action<TerrainRow> Choose { get; init; }
        public bool Chosen { get; init; }
        public bool Picked { get => Chosen; set { if (value && !Chosen) Choose?.Invoke(this); } }
        internal TerrainPart Part { get; init; }
        internal int Index { get; init; }
        internal string Key { get; init; }
        internal MapPaint.Brush Brush { get; init; }
        internal byte Collision { get; init; }
        internal byte Type { get; init; }
        internal int Seen { get; init; }

        // A still picture replaces the flipbook.
        internal TerrainRow With(AvBitmap picture = null, string tip = null, bool? chosen = null) => new TerrainRow
        {
            Name = Name, Tip = tip ?? Tip, Picture = picture ?? Picture, Part = Part, Index = Index, Key = Key, Flip = picture == null ? Flip : null,
            Brush = Brush, Collision = Collision, Type = Type, Chosen = chosen ?? Chosen, Choose = Choose, Seen = Seen,
        };
    }

    internal enum TerrainPart { Ground, Kind, Tree }

    public partial class MapEditorViewModel
    {
        private const int GroundLooks = 24, TreeLooks = 12, Thumb = 48, TerrainTab = 4;

        public ObservableCollection<TerrainRow> TerrainGround { get; } = new ObservableCollection<TerrainRow>();
        public ObservableCollection<TerrainRow> TerrainKinds { get; } = new ObservableCollection<TerrainRow>();
        public ObservableCollection<TerrainRow> TerrainTrees { get; } = new ObservableCollection<TerrainRow>();

        // Planted trees are picked from the area's trees, weighted by use
        private bool _mixTrees;
        public bool MixTrees { get => _mixTrees; set => Set(ref _mixTrees, value); }
        public bool CanMixTrees => TerrainTrees.Count > 1;
        private readonly Random _treeDice = new Random();

        private TerrainRow MixedTree()
        {
            int roll = _treeDice.Next(Math.Max(1, TerrainTrees.Sum(t => Math.Max(1, t.Seen))));
            foreach (TerrainRow tree in TerrainTrees)
                if ((roll -= Math.Max(1, tree.Seen)) < 0) return tree;
            return TerrainTrees.LastOrDefault();
        }

        private (TerrainPart part, string key)? _terrainPick;
        private PackPictures _held;
        private int _picturesFor = -1;
        private readonly Dictionary<string, AvBitmap> _thumbs = new Dictionary<string, AvBitmap>();
        private readonly Dictionary<string, string> _thumbPrints = new Dictionary<string, string>();

        private void UsePicturesOf(int pack)
        {
            if (_held != null && _picturesFor == pack) return;
            _held = new PackPictures(MapPack(pack));
            _picturesFor = pack;
            _thumbs.Clear();
            _flips.Clear();
            _thumbPrints.Clear();
        }

        // A new ROM or a changed pack can keep its number, so the number alone can't tell.
        private void ForgetPictures() { _held = null; _layerThumbs.Clear(); }

        // The shown pack's pictures, read again after a pack change or a new ROM.
        private PackPictures Pictures { get { UsePicturesOf(_mapTilesetIndex); return _held; } }

        private bool _terrainMode;
        public string TourKey => _terrainMode ? "MapTerrain" : null;

        public bool TerrainMode
        {
            get => _terrainMode;
            set
            {
                if (!Set(ref _terrainMode, value)) return;
                OnPropertyChanged(nameof(TourKey));
                RebuildOverlay();
                if (value)
                {
                    SideTabIndex = TerrainTab;
                    WatchTileset();
                    if (Tileset.Tileset != null) AimTileset();
                    Run(FillTerrainAsync, "Reading the terrain list failed.");
                    ReadLibraryAhead();
                }
                AnimateThumbs(value);
                RefreshLayers();
                if (!value)
                {
                    PaintWalls = false;
                    PaintMode = false;
                    if (SideTabIndex == TerrainTab) SideTabIndex = 0;
                }
                OnPropertyChanged(nameof(ShowGroundNote));
                OnPropertyChanged(nameof(PaintPermissions));
            }
        }

        // Permissions paints permissions only; Terrain paints in paint mode too.
        public bool PaintPermissions
        {
            get => _terrainMode ? _paintWalls : PaintMode;
            set
            {
                if (_terrainMode) PaintWalls = value;
                else PaintMode = value;
            }
        }

        private int _sideTabIndex;
        public int SideTabIndex { get => _sideTabIndex; set => Set(ref _sideTabIndex, value); }

        private async System.Threading.Tasks.Task FillTerrainAsync()
        {
            await LoadKitsAsync();
            await FillTerrainCoveredAsync();
            ChooseTerrain(_terrainPick is (TerrainPart part, string key) ? Rows(part).FirstOrDefault(r => r.Key == key) : TerrainGround.FirstOrDefault());
        }

        private ObservableCollection<TerrainRow> Rows(TerrainPart part)
            => part == TerrainPart.Ground ? TerrainGround : part == TerrainPart.Kind ? TerrainKinds : TerrainTrees;

        private IEnumerable<MapFile> PaletteMaps() => IsHeaderView ? _headerCells.Select(c => c.Map) : new[] { _map };

        // A new map or header: the brush stays, and stays picked if the palette still has its look.
        private void RefillTerrain()
        {
            if (!_terrainMode) return;
            if (Tileset.Tileset != null) AimTileset();
            RefreshLibrary();
            if (IsHeaderView) Run(async () => { await FillTerrainCoveredAsync(); KeepTerrainPick(); }, "Reading the maps' tiles failed.");
            else { FillTerrain(); KeepTerrainPick(); }
        }

        private void KeepTerrainPick()
        {
            if (_terrainPick is (TerrainPart part, string key) && Rows(part).All(r => r.Key != key)) _terrainPick = null;
            if (!_groundMode && !_treeMode && !_kitMode && _stamp == null && _smart == null) ChooseTerrain(TerrainGround.FirstOrDefault());
        }

        private System.Threading.Tasks.Task FillTerrainCoveredAsync()
            => BusyOverlay.RunAsync("Reading the maps' tiles…", null, () => { }, FillTerrain, _owner as global::Avalonia.Controls.Window);

        private void FillTerrain()
        {
            MeasureTextures();
            CountMap();
            UsePicturesOf(_mapTilesetIndex);
            Dictionary<string, (MapPaint.Brush brush, byte collision, byte type, int seen)> ground = new Dictionary<string, (MapPaint.Brush, byte, byte, int)>();
            Dictionary<string, (MapPaint.Brush brush, byte collision, byte type, int seen)> trees = new Dictionary<string, (MapPaint.Brush, byte, byte, int)>();
            void Count(Dictionary<string, (MapPaint.Brush brush, byte collision, byte type, int seen)> into, MapPaint.Brush brush, byte collision, byte type, int seen, bool angled)
            {
                string key = KeyOf(brush, angled);
                into[key] = into.TryGetValue(key, out (MapPaint.Brush brush, byte collision, byte type, int seen) had) ? (had.brush, had.collision, had.type, had.seen + seen) : (brush, collision, type, seen);
            }
            foreach (MapFile map in PaletteMaps())
            {
                if (PainterFor(map) is not MapPaint paint) continue;
                foreach ((int x, int z, int seen) in paint.GroundLooks(GroundLooks)) Count(ground, paint.Take(x, z), map.Collisions[z, x], map.Types[z, x], seen, false);
                foreach ((int x, int z, int seen) in paint.TreeLooks(TreeLooks)) Count(trees, paint.TakeTree(x, z), map.Collisions[z, x], map.Types[z, x], seen, true);
            }
            TerrainGround.Clear();
            Dictionary<string, int> drawn = new Dictionary<string, int>();
            foreach ((MapPaint.Brush brush, byte collision, byte type, int seen) in ground.Values.OrderByDescending(g => g.seen))
            {
                TerrainRow row = Row(TerrainPart.Ground, TerrainGround.Count, "", brush, false, collision, type);
                // Pieces that differ only in ways a picture can't show are one look.
                string print = $"{_thumbPrints.GetValueOrDefault(row.Key)}|{collision}|{type}";
                if (drawn.ContainsKey(print)) { drawn[print + "#"] = drawn.GetValueOrDefault(print + "#") + seen; continue; }
                if (TerrainGround.Count == GroundLooks) continue;
                drawn[print] = TerrainGround.Count;
                drawn[print + "#"] = seen;
                TerrainGround.Add(row);
            }
            foreach (KeyValuePair<string, int> look in drawn.Where(d => !d.Key.EndsWith('#')))
            {
                int tiles = drawn[look.Key + "#"];
                TerrainGround[look.Value] = TerrainGround[look.Value].With(tip: Plural.Of(tiles, "tile"));
            }
            TerrainTrees.Clear();
            foreach ((MapPaint.Brush brush, byte collision, byte type, int seen) in trees.Values.OrderByDescending(g => g.seen).Take(TreeLooks))
                TerrainTrees.Add(Row(TerrainPart.Tree, TerrainTrees.Count, Plural.Of(seen, "tree"), brush, true, collision, type, seen: seen));
            OnPropertyChanged(nameof(CanMixTrees));
            FillKinds();
        }

        private void FillKinds()
        {
            TerrainKinds.Clear();
            for (int i = 0; _kits != null && i < _kits.Count; i++)
            {
                EdgeKit kit = _kits[i];
                bool walls = kit.Raises > 0 && !kit.Walkable;
                MapPaint.Brush look = (walls ? null : kit.Middle) ?? kit.Patterns.OrderByDescending(p => p.Value.seen)
                    .Select(p => kit.For(p.Key)).FirstOrDefault(b => b != null && b.Pieces.Count > 0);
                TerrainRow row = Row(TerrainPart.Kind, i, kit.Name, look, kit.Raises > 0 || kit.Middle == null, 0, 0, kit.Name, kit.Lowers ? 215f : 35f);
                TerrainKinds.Add(kit.Raises > 0 || kit.Middle == null ? row : row.With(picture: PatchOf(kit)));
            }
        }

        // A 3 x 3 patch with its bank around it, so the edge pieces show.
        private AvBitmap PatchOf(EdgeKit kit)
        {
            List<TileBrush.Square> squares = new List<TileBrush.Square>();
            static bool Kind(int x, int z) => Math.Abs(x) <= 1 && Math.Abs(z) <= 1;
            for (int z = -2; z <= 2; z++)
                for (int x = -2; x <= 2; x++)
                {
                    int cx = x, cz = z, mask = EdgeKit.Mask((dx, dz) => Kind(cx + dx, cz + dz));
                    if ((Kind(x, z) ? kit.For(mask) : kit.RingFor(mask)) is MapPaint.Brush b)
                        squares.Add(new TileBrush.Square { Dx = x + 2, Dz = z + 2, Brush = b });
                }
            return squares.Count == 0 ? null : FromAbove(new TileBrush.Stamp { Squares = squares });
        }

        private static string KeyOf(MapPaint.Brush brush, bool angled) => brush == null ? ""
            : $"{angled}|" + string.Join(";", brush.Pieces.Select(q => q.Picture + string.Concat(q.Corners.Select(c => $",{c.x:0.###},{c.y:0.###},{c.z:0.###}"))));

        private TerrainRow Row(TerrainPart part, int index, string tip, MapPaint.Brush brush, bool angled, byte collision, byte type, string name = null, float yaw = 35f,
                               int seen = 0)
        {
            string key = KeyOf(brush, angled) + $"|{yaw}";
            if (!_thumbs.TryGetValue(key, out AvBitmap picture) && brush != null)
            {
                MapTileset.Tile tile = brush.ToTile();
                byte[] rgba;
                int wide, tall;
                if (angled) { rgba = TileThumbnail.Draw(tile, Thumb, Pictures.Get, yaw); wide = tall = Thumb; }
                else (rgba, wide, tall) = TileThumbnail.DrawFromAbove(tile, 0, Thumb / Math.Max(tile.Wide, tile.Deep), Pictures.Get);
                picture = wide > 0 && tall > 0 ? ImageConverter.FromRgba(rgba, wide, tall) : null;
                _thumbs[key] = picture;
                _thumbPrints[key] = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(rgba));
            }
            string rowKey = part == TerrainPart.Kind ? name : key;
            bool chosen = _terrainPick is (TerrainPart p, string k) && p == part && k == rowKey;
            return new TerrainRow
            {
                Name = name, Tip = tip, Picture = picture, Part = part, Index = index, Key = rowKey, Flip = FlipOf(key, brush, angled, yaw),
                Brush = brush, Collision = collision, Type = type, Chosen = chosen, Choose = ChooseTerrain, Seen = seen,
            };
        }

        private void Unpick()
        {
            _terrainPick = null;
            foreach (ObservableCollection<TerrainRow> rows in new[] { TerrainGround, TerrainKinds, TerrainTrees })
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Chosen) rows[i] = rows[i].With(chosen: false);
        }

        private void ChooseTerrain(TerrainRow row)
        {
            if (row == null) return;
            DropStamp();
            DropSmart();
            DrawAfterPick();
            _terrainPick = (row.Part, row.Key);
            CardForRow(row);
            switch (row.Part)
            {
                case TerrainPart.Ground:
                    _brush = row.Brush;
                    _brushCollision = row.Collision;
                    _brushType = row.Type;
                    GroundMode = true;
                    GroundNote = "Drag to paint, or right-click the map to take a tile.";
                    break;
                case TerrainPart.Tree:
                    _tree = row.Brush;
                    _treeCollision = row.Collision;
                    _treeType = row.Type;
                    TreeMode = true;
                    GroundNote = "Click to plant this tree.";
                    break;
                case TerrainPart.Kind:
                    KitMode = true;
                    KitIndex = row.Index;
                    GroundNote = "Drag to paint.";
                    break;
            }
            foreach (ObservableCollection<TerrainRow> rows in new[] { TerrainGround, TerrainKinds, TerrainTrees })
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].Chosen != (rows[i].Part == row.Part && rows[i].Key == row.Key))
                        rows[i] = rows[i].With(chosen: !rows[i].Chosen);
        }
    }
}
