using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using DSPRE.Models;
using DSPRE.ROMFiles;
using AvBitmap = Avalonia.Media.Imaging.Bitmap;

namespace DSPRE.Avalonia.ViewModels.World
{
    public sealed class VersionRow
    {
        public AvBitmap Picture { get; init; }
        public string Tip { get; init; }
        public override string ToString() => Tip;
    }

    public partial class MapEditorViewModel
    {
        public ObservableCollection<string> DetailKinds { get; } = new ObservableCollection<string>();
        public ObservableCollection<VersionRow> DetailVersions { get; } = new ObservableCollection<VersionRow>();

        private int _detailKind;
        public int DetailKind { get => _detailKind; set { if (value >= 0) Set(ref _detailKind, value); } }

        private string _detailNote = "Point at an edge tile to see its versions.";
        public string DetailNote { get => _detailNote; set => Set(ref _detailNote, value); }

        public bool DetailsTool => _terrainMode && CurrentTool == TerrainTool.Details;

        private bool _showingVersions;
        private int _detailVersion = -1;
        public int DetailVersion
        {
            get => _detailVersion;
            set { if (Set(ref _detailVersion, value) && value >= 0 && !_showingVersions) ChooseVersion(value); }
        }

        private (int cell, int x, int z)? _detailTile;
        // 1 next, -1 previous, 0 default; a drag repeats it
        private int _detailStep = 1, _detailRank = -1;

        private IEnumerable<EdgeKit> DetailKits => (_kits ?? new List<EdgeKit>()).Where(k => k.Core.Count > 0 || k.Raises > 0 && !k.Lowers)
            .Where((k, i) => _detailKind == 0 || i == _detailKind - 1);

        private void FillDetailKinds()
        {
            // A refilled list drops the box's pick and the binding won't send the same number again.
            List<string> names = new List<string> { "Any edge" };
            names.AddRange((_kits ?? new List<EdgeKit>()).Where(k => k.Core.Count > 0 || k.Raises > 0 && !k.Lowers).Select(k => k.Name));
            if (names.SequenceEqual(DetailKinds)) return;
            DetailKinds.Clear();
            foreach (string name in names) DetailKinds.Add(name);
            _detailKind = -1;
            OnPropertyChanged(nameof(DetailKind));
            _detailKind = 0;
            OnPropertyChanged(nameof(DetailKind));
        }

        private void ShapeDetail(int cellIndex, int col, int row)
        {
            if (!_strokeTiles.Add((cellIndex, col, row))) return;
            (MapFile map, HeaderMapCell cell) = MapAt(cellIndex);
            MapPaint paint = PainterFor(map);
            if (paint == null || _kits == null) return;
            byte TypeAt(int x, int z) => map.Types[z, x];
            bool first = _detailRank < 0;
            if (paint.EdgeAt(DetailKits, col, row, TypeAt) is not (EdgeKit kit, int mask))
            {
                if (first) DetailNote = $"Tile {col}, {row} has no edge to shape.";
                return;
            }
            List<(MapPaint.Brush brush, int seen)> versions = kit.VariantsFor(mask).ToList();
            if (versions.Count == 0)
            {
                if (first) DetailNote = $"Tile {col}, {row} has no edge to shape.";
                return;
            }
            string now = EdgeKit.Look(paint.Take(col, row));
            int current = Math.Max(0, versions.FindIndex(v => EdgeKit.Look(v.brush) == now));
            int rank = !first ? Math.Min(_detailRank, versions.Count - 1)
                : _detailStep == 0 ? 0 : (current + _detailStep + versions.Count) % versions.Count;
            if (first) _detailRank = rank;
            _detailTile = (cellIndex, col, row);
            ShowVersions(kit, versions, rank, col, row);
            if (versions.Count < 2 || rank == current && _detailStep != 0) return;
            MapPaint.Brush version = versions[rank].brush;
            if (paint.LayEdge(kit, version, col, row, TypeAt) is string refused) { _painters.Remove(map); DetailNote = refused; return; }
            if (!KeepPainted(map, paint)) return;
            SetWalls(cellIndex, map, col, row, version.Collision, version.Type);
            _strokePainted.Add((cellIndex, col, row));
            Painted(cellIndex, cell, map);
        }

        private void ShowVersions(EdgeKit kit, List<(MapPaint.Brush brush, int seen)> versions, int rank, int col, int row)
        {
            _showingVersions = true;
            DetailVersions.Clear();
            for (int i = 0; i < versions.Count; i++)
            {
                (MapPaint.Brush brush, int seen) = versions[i];
                string uses = "used on " + Plural.Of(seen, "tile");
                TerrainRow thumb = Row(TerrainPart.Ground, i, "", brush, false, brush.Collision, brush.Type);
                DetailVersions.Add(new VersionRow { Picture = thumb.Picture, Tip = i == 0 ? $"Default · {uses}" : Plural.Capital(uses) });
            }
            DetailVersion = rank;
            _showingVersions = false;
            DetailNote = $"{kit.Name} at {col}, {row}: {Plural.Of(versions.Count, "version")}";
        }

        private void ChooseVersion(int rank) => Run(() => ChooseVersionAsync(rank), "Picking the version failed.");

        private async Task ChooseVersionAsync(int rank)
        {
            if (_detailTile is not (int cell, int x, int z) || !await MayChangeAsync(cell)) return;
            _strokeTiles.Clear();
            _inStroke = true;
            _strokeCaptured = false;
            (_detailRank, _detailStep) = (rank, 1);
            ShapeDetail(cell, x, z);
            _detailRank = -1;
            EndGroundStroke();
        }
    }
}
