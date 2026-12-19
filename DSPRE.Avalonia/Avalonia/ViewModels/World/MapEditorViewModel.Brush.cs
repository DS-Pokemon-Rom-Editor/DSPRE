using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.Avalonia.Gl;
using DSPRE.Models;
using DSPRE.ROMFiles;
using AvBitmap = global::Avalonia.Media.Imaging.Bitmap;

namespace DSPRE.Avalonia.ViewModels.World
{
    public sealed class BrushCard : System.ComponentModel.INotifyPropertyChanged
    {
        private AvBitmap _picture;
        public AvBitmap Picture { get => _picture; init => _picture = value; }
        internal IReadOnlyList<(AvBitmap Picture, int Frames)> Flip { get; init; }
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        internal void ShowStep(long step)
        {
            if (Flipbook.At(Flip, step) is not AvBitmap at || at == _picture) return;
            _picture = at;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Picture)));
        }

        public string Title { get; init; }
        public string Detail { get; init; }
        public string Walk { get; init; }
        public string Type { get; init; }
        public bool Animated { get; init; }
        public bool HasWalk => Walk != null;
        public bool HasType => Type != null;
    }

    public partial class MapEditorViewModel
    {
        private BrushCard _card = new BrushCard { Title = "Nothing picked", Detail = "Pick a tile, or right-click one on the map." };
        public BrushCard Card { get => _card; private set => Set(ref _card, value); }

        private int _paletteTab = 1;
        public int PaletteTab
        {
            get => _paletteTab;
            set
            {
                if (!Set(ref _paletteTab, Math.Clamp(value, 0, 4))) return;
                OnPropertyChanged(nameof(ShowThumbSize));
                if (_paletteTab == 4 && !HasLibrary) ReadLibraryAhead(retry: true);
            }
        }

        private static string WalkName(byte collision) => TilePermissions.IsBlocked(collision) ? "Blocked" : "Walkable";

        private string TypeName(byte type) => TypePainters.FirstOrDefault(p => p.Value == type)?.Name ?? $"Type {type:X2}";

        private void ShowCard(AvBitmap picture, string title, string detail, byte? collision, byte? type, IEnumerable<string> pictures,
                              IReadOnlyList<(AvBitmap Picture, int Frames)> flip = null)
        {
            FieldTextureAnimations anims = MatrixSceneBuilder.FieldAnimations();
            Card = new BrushCard
            {
                Picture = picture, Title = title, Detail = detail, Flip = flip,
                Walk = collision is byte c ? WalkName(c) : null,
                Type = type is byte t ? TypeName(t) : null,
                Animated = anims != null && (pictures ?? Enumerable.Empty<string>()).Any(p => anims.For(p) != null),
            };
        }

        private static IEnumerable<string> PicturesOf(MapPaint.Brush brush) => brush?.Pieces.Select(p => p.Picture).Where(p => p != null).Distinct() ?? Enumerable.Empty<string>();

        private static IEnumerable<string> PicturesOf(TileBrush.Stamp stamp) => stamp?.Squares.SelectMany(q => PicturesOf(q.Brush)).Distinct() ?? Enumerable.Empty<string>();

        private void CardForRow(TerrainRow row)
        {
            string detail = row.Part switch
            {
                TerrainPart.Ground => "This header's maps · 1 tile",
                TerrainPart.Tree => "Tree · stands on a 2 × 2 block",
                _ => "Edges join automatically",
            };
            string title = row.Name ?? string.Join(" + ", PicturesOf(row.Brush).Take(3));
            bool kind = row.Part == TerrainPart.Kind;
            ShowCard(row.Picture, title, detail, kind ? null : row.Collision, kind ? null : row.Type, PicturesOf(row.Brush), row.Flip);
        }

        private void CardForTaken(MapPaint.Brush brush, byte collision, byte type, int col, int row)
        {
            TerrainRow shown = Row(TerrainPart.Ground, -1, "", brush, false, collision, type);
            ShowCard(shown.Picture, string.Join(" + ", PicturesOf(brush).Take(3)), $"Picked from tile {col}, {row}", collision, type, PicturesOf(brush), shown.Flip);
        }

        private void CardForStamp(MapTileset set, int tile, TileBrush.Stamp stamp)
        {
            MapTilesViewModel.TileRow shown = Tileset.ShownTiles.FirstOrDefault(r => r.Index == tile);
            TileBrush.Square first = stamp.Squares.FirstOrDefault();
            ShowCard(shown?.Big ?? shown?.Picture, set.Tiles[tile].Name, $"Tileset · {stamp.Across} × {stamp.Down}" + (OnTop ? " · on top" : ""),
                     first?.Collision, first?.Type, PicturesOf(stamp));
        }

        private void CardForSmart(int index)
        {
            MapTilesViewModel.SmartRow row = index >= 0 && index < Tileset.SmartDrawings.Count ? Tileset.SmartDrawings[index] : null;
            ShowCard(row?.Picture, $"Smart drawing {index + 1}", "Edges join while painting · right-drag paints inverted", null, null,
                     _smartTiles.Values.SelectMany(PicturesOf));
        }

        private void CardForClipboard(TileBrush.Stamp stamp)
            => ShowCard(FromAbove(stamp), "Clipboard", $"{Plural.Of(stamp.Squares.Count, "tile")}, {Plural.Of(stamp.Trees.Count, "tree")} · click to paste, Esc stops",
                        null, null, PicturesOf(stamp));

        // Pieces that reach into the next square (pond rims) are drawn there too, as Put lays them.
        private AvBitmap FromAbove(TileBrush.Stamp stamp)
        {
            if (Pictures == null || stamp.Squares.Count == 0) return null;
            int span = Math.Max(stamp.Squares.Max(q => q.Dx) - stamp.Squares.Min(q => q.Dx), stamp.Squares.Max(q => q.Dz) - stamp.Squares.Min(q => q.Dz)) + 1;
            int cell = Math.Max(2, 128 / span);
            Dictionary<MapPaint.Brush, (byte[] rgba, int w, int h, int fromX, int fromZ)> drawn = new Dictionary<MapPaint.Brush, (byte[] rgba, int w, int h, int fromX, int fromZ)>();
            List<(int x, int z, (byte[] rgba, int w, int h, int fromX, int fromZ) d)> laid = new List<(int x, int z, (byte[] rgba, int w, int h, int fromX, int fromZ) d)>();
            foreach ((int dx, int dz, MapPaint.Brush brush) in stamp.Squares.Select(q => (q.Dx, q.Dz, q.Brush)).Concat(stamp.Trees))
            {
                if (!drawn.TryGetValue(brush, out (byte[] rgba, int w, int h, int fromX, int fromZ) d))
                {
                    (byte[] rgba, int w, int h, int fromX, int fromZ, int across, int down) whole = TileThumbnail.DrawWholeFromAbove(brush.ToTile(), 0, cell, Pictures.Get);
                    drawn[brush] = d = (whole.rgba, whole.w, whole.h, whole.fromX, whole.fromZ);
                }
                if (d.w > 0) laid.Add(((dx + d.fromX) * cell, (dz + d.fromZ) * cell, d));
            }
            if (laid.Count == 0) return null;
            int left = laid.Min(l => l.x), top = laid.Min(l => l.z);
            int wide = laid.Max(l => l.x + l.d.w) - left, tall = laid.Max(l => l.z + l.d.h) - top;
            byte[] canvas = new byte[wide * tall * 4];
            foreach ((int lx, int lz, (byte[] rgba, int w, int h, int fromX, int fromZ) d) in laid)
                for (int y = 0; y < d.h; y++)
                    for (int x = 0; x < d.w; x++)
                        if (d.rgba[(y * d.w + x) * 4 + 3] > 0)
                            Array.Copy(d.rgba, (y * d.w + x) * 4, canvas, ((lz - top + y) * wide + lx - left + x) * 4, 4);
            return ImageConverter.FromRgba(canvas, wide, tall);
        }

        private string _hoverWhere = "", _hoverWhat = "", _mapCounts = "";
        public string HoverWhere { get => _hoverWhere; private set => Set(ref _hoverWhere, value); }
        public string HoverWhat { get => _hoverWhat; private set => Set(ref _hoverWhat, value); }
        public string MapCounts { get => _mapCounts; private set => Set(ref _mapCounts, value); }

        private void DescribeHover()
        {
            (int cellIndex, int col, int row) = _hover;
            if (!MapFile.OnMap(col, row)) { HoverWhere = ""; HoverWhat = ""; return; }
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            if (map == null) return;
            HoverWhere = cell == null ? $"Tile {col}, {row}" : $"Tile {col}, {row} · world {cell.CellX * MapFile.MapSize + col}, {cell.CellY * MapFile.MapSize + row}";
            MapPaint paint = PainterFor(map);
            string pictures = paint == null ? "" : string.Join(" + ", paint.Take(col, row).Pieces.Select(p => p.Picture).Where(p => p != null).Distinct().Take(4));
            HoverWhat = $"{(pictures.Length > 0 ? pictures + " · " : "")}{WalkName(map.Collisions[row, col])} · {TypeName(map.Types[row, col])}";
        }

        private void CountMap()
        {
            MapFile shown = MapAt(IsHeaderView ? Math.Max(0, SelectedHeaderMapIndex) : 0).map;
            MapPaint paint = shown == null ? null : PainterFor(shown);
            MapCounts = paint == null ? "" : $"{Plural.Of(paint.Mesh.Faces.Count, "face")} · {Plural.Of(paint.Mesh.MaterialCount, "material")}";
            OnPropertyChanged(nameof(ModelFull));
            OnPropertyChanged(nameof(ModelBar));
        }

        public double ModelFull
        {
            get
            {
                IEnumerable<MapFile> shown = IsHeaderView ? PaintableCells().Select(c => _headerCells[c.cellIndex].Map) : new[] { _map };
                int most = shown.Where(m => m?.MapModelData != null).Select(m => m.MapModelData.Length).DefaultIfEmpty(0).Max();
                return Math.Min(1.0, most / (double)MapFile.ModelRoom);
            }
        }
        public double TexturesFull { get; private set; }

        private double _thumbSize = 44;
        public double ThumbSize
        {
            get => _thumbSize;
            set { if (Set(ref _thumbSize, Math.Round(value))) OnPropertyChanged(nameof(ThumbInner)); }
        }
        public double ThumbInner => _thumbSize - 2;
        public bool ShowThumbSize => _paletteTab > 0;
        public double ModelBar => 64 * ModelFull;
        public double TexturesBar => 64 * TexturesFull;
        public double PalettesBar => 64 * PalettesFull;
        public double PalettesFull { get; private set; }
        public string TexturesText { get; private set; } = "";
        public string PalettesText { get; private set; } = "";
    }
}
