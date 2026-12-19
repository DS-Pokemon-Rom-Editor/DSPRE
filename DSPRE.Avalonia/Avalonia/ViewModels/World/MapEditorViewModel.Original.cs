using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSPRE.Avalonia.Gl;
using DSPRE.Models;
using DSPRE.ROMFiles;
using LibNDSFormats.NSBMD;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        private readonly Dictionary<MapFile, byte[]> _originalModels = new Dictionary<MapFile, byte[]>();
        private readonly Dictionary<int, HashSet<(int x, int z)>> _changedTiles = new Dictionary<int, HashSet<(int x, int z)>>();
        private readonly Dictionary<MapFile, (byte[,] collisions, byte[,] types)> _originalWalls = new Dictionary<MapFile, (byte[,] collisions, byte[,] types)>();
        private readonly Dictionary<MapFile, List<BdhcBuild.Piece>> _originalPlates = new Dictionary<MapFile, List<BdhcBuild.Piece>>();
        private readonly Dictionary<MapFile, (MapPaint paint, HashSet<MapMesh.Face> objects)> _originalPaints = new Dictionary<MapFile, (MapPaint paint, HashSet<MapMesh.Face> objects)>();

        private bool _showOriginal, _drawingOriginal;
        /// <summary>Draws the maps as opened, outlining the tiles changed since.</summary>
        public bool ShowOriginal
        {
            get => _showOriginal;
            set
            {
                if (!Set(ref _showOriginal, value)) return;
                _changedTiles.Clear();
                if (value) ShowOriginalModels();
                else RebuildPreview();
                BuildMarks();
            }
        }

        private void ForgetShownMaps()
        {
            GroundNote = "";
            _painters.Clear();
            _layersOf.Clear();
            _detailTile = null;
            DetailVersions.Clear();
            (_selection, _preview) = (null, null);
            OnPropertyChanged(nameof(HasSelection));
            ClearPieces();
            ForgetOriginals();
        }

        private void ForgetOriginals()
        {
            _originalModels.Clear();
            _originalPaints.Clear();
            _placed.Clear();
            StopShowingOriginal();
        }

        // Any other redraw shows the edited maps, so the toggle goes off with it.
        private void StopShowingOriginal()
        {
            _changedTiles.Clear();
            if (_showOriginal) { _showOriginal = false; OnPropertyChanged(nameof(ShowOriginal)); }
        }

        private void RememberOriginal(MapFile map)
        {
            if (map?.MapModelData != null) _originalModels.TryAdd(map, map.MapModelData);
        }

        // Call as each map is read, before any tool paints walls or plates.
        private void RememberWalls(MapFile map)
        {
            if (map?.Collisions != null && map.Types != null) _originalWalls[map] = ((byte[,])map.Collisions.Clone(), (byte[,])map.Types.Clone());
            if (map?.KeptPlates != null) _originalPlates[map] = map.KeptPlates.Select(p => p.Copy()).ToList();
        }

        private void RestorePlates(MapFile map, List<(int x, int z)> restored)
        {
            if (map.KeptPlates == null || !_originalPlates.TryGetValue(map, out List<BdhcBuild.Piece> opened)) return;
            HashSet<(int c, int r)> tiles = new HashSet<(int c, int r)>(restored);
            List<BdhcBuild.Piece> now = map.KeptPlates.SelectMany(p => BdhcBuild.Clip(p, (c, r) => !tiles.Contains((c, r)))).ToList();
            now.AddRange(opened.SelectMany(p => BdhcBuild.Clip(p.Copy(), (c, r) => tiles.Contains((c, r)))));
            map.KeptPlates.Clear();
            map.KeptPlates.AddRange(now);
        }

        private void CarryOriginals(MapFile from, MapFile to)
        {
            if (_originalModels.TryGetValue(from, out byte[] model)) _originalModels[to] = model;
            if (_originalWalls.TryGetValue(from, out (byte[,] collisions, byte[,] types) walls))
                _originalWalls[to] = ((byte[,])walls.collisions.Clone(), (byte[,])walls.types.Clone());
            if (_originalPlates.TryGetValue(from, out List<BdhcBuild.Piece> plates)) _originalPlates[to] = plates.Select(p => p.Copy()).ToList();
        }

        private MapPaint OriginalPaint(MapFile map, out HashSet<MapMesh.Face> objects)
        {
            objects = null;
            if (map == null || !_originalModels.TryGetValue(map, out byte[] was)) return null;
            if (!_originalPaints.TryGetValue(map, out (MapPaint paint, HashSet<MapMesh.Face> objects) had))
            {
                MapPaint read = MapPaint.Read(was, out _);
                _originalPaints[map] = had = (read, read?.ObjectFaces());
            }
            objects = had.objects;
            return had.paint;
        }

        // The maps keep their edited models; only the drawn scene is built from the originals.
        private void ShowOriginalModels()
        {
            List<(MapFile map, byte[] data, NSBMD model)> swapped = new List<(MapFile map, byte[] data, NSBMD model)>();
            foreach ((int cellIndex, int _, int _) in PaintableCells())
            {
                MapFile map = MapAt(cellIndex).map;
                if (map == null || !_originalModels.TryGetValue(map, out byte[] was) || ReferenceEquals(was, map.MapModelData)) continue;
                _changedTiles[cellIndex] = MapPaint.ChangedTiles(was, map.MapModelData);
                swapped.Add((map, map.MapModelData, map.MapModel));
                (map.MapModelData, map.MapModel) = (was, NSBMDLoader.LoadNSBMD(new MemoryStream(was)));
            }
            _drawingOriginal = true;
            try { RebuildPreview(); }
            finally
            {
                _drawingOriginal = false;
                foreach ((MapFile map, byte[] data, NSBMD model) in swapped) (map.MapModelData, map.MapModel) = (data, model);
            }
        }

        private void AddOriginalMarks(List<float> v)
        {
            if (!_showOriginal || Model3D == null) return;
            foreach ((int cellIndex, int _, int _) in PaintableCells())
                if (_changedTiles.TryGetValue(cellIndex, out HashSet<(int x, int z)> tiles)) Outline(v, cellIndex, tiles, 1f, 0.85f, 0.2f, lift: 0.06f);
        }
    }
}
