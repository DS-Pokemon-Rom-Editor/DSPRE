using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using global::Avalonia.Controls;
using global::Avalonia.Platform.Storage;
using DSPRE.Avalonia;
using DSPRE.Avalonia.Gl;
using DSPRE.Editors;
using DSPRE.Resources;
using DSPRE.Models;
using DSPRE.ROMFiles;
using LibNDSFormats.NSBMD;
using LibNDSFormats.NSBTX;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        private bool _paintMode;
        public bool PaintMode
        {
            get => _paintMode;
            set
            {
                if (!Set(ref _paintMode, value)) return;
                if (!value) { GroundMode = false; TreeMode = false; KitMode = false; TerrainMode = false; OverlayModeIndex = _overlayBeforePaint; }
                if (value)
                {
                    EditMode3D = false;                      // paint and move-building can't both own the click
                    _overlayBeforePaint = _overlayModeIndex;
                    if (_overlayModeIndex == 0 || _overlayModeIndex == HeightOverlay) OverlayModeIndex = OverlayOf(_permissionLayer);
                }
                PaintModeChanged?.Invoke(this, EventArgs.Empty);
                OnPropertyChanged(nameof(PaintPermissions));
                BuildMarks();
            }
        }
        /// <summary>Raised when paint mode toggles, so the view can lock the camera to Top.</summary>
        public event EventHandler PaintModeChanged;
        /// <summary>Raised after a tile is painted, so the 2D permission grids refresh.</summary>
        public event EventHandler PaintedTile;

        // Header 0's filler maps are reused all over the world: editing one changes every copy.
        private static bool Paintable(HeaderMapCell cell)
            => !cell.Neighbour || SettingsManager.Settings.PaintNeighbourHeaders && cell.HeaderId != MapHeader.Everywhere;

        // Cell (0,0) for a single map, every map of the header in This header view.
        private IEnumerable<(int cellIndex, int cellX, int cellY)> PaintableCells() => ShownCells(all: false);

        private IEnumerable<(int cellIndex, int cellX, int cellY)> ShownCells(bool all)
        {
            if (IsHeaderView)
            {
                for (int i = 0; i < _headerCells.Count; i++)
                    if (all || Paintable(_headerCells[i])) yield return (i, _headerCells[i].CellX, _headerCells[i].CellY);
            }
            else if (_map != null) yield return (0, 0, 0);
        }

        // project maps a normalized point to (ok, screenX, screenY).
        public bool TryTileAtScreen(float px, float py, Func<float, float, float, (bool ok, float sx, float sy)> project,
            out int cellIndex, out int col, out int row)
        {
            cellIndex = -1; col = row = -1;
            if (Model3D == null) return false;
            const int n = 32;
            float best = float.MaxValue;
            foreach ((int ci, int cx, int cy) in ShownCells(all: true))
            {
                if (!Model3D.TryCellPlacement(cx, cy, out NsbmdRenderModel.CellPlacement cp)) continue;
                float tsx = cp.Width / n, tsz = cp.Height / n;
                for (int r = 0; r < n; r++)
                    for (int c = 0; c < n; c++)
                    {
                        float rx = cp.OriginX + (c + 0.5f) * tsx, rz = cp.OriginZ + (r + 0.5f) * tsz;
                        (float nx, float ny, float nz) = Model3D.ToNormalized(rx, Model3D.SurfaceY(rx, rz), rz);
                        (bool ok, float sx, float sy) = project(nx, ny, nz);
                        if (!ok) continue;
                        float d = (sx - px) * (sx - px) + (sy - py) * (sy - py);
                        if (d < best) { best = d; cellIndex = ci; col = c; row = r; }
                    }
            }
            return col >= 0 && (!IsHeaderView || Paintable(_headerCells[cellIndex]));
        }

        public void PaintTile(int cellIndex, int col, int row)
        {
            bool selecting = _terrainMode && CurrentTool is TerrainTool.Select or TerrainTool.Lasso or TerrainTool.Wand or TerrainTool.Pick;
            if (Model3D != null && !selecting && HoldForSharing(cellIndex)) return;
            if (Model3D != null && UseTool(cellIndex, col, row)) return;
            if (Model3D != null && _paintWalls) { PaintWallTiles(cellIndex, Footprint(col, row)); return; }
            if (Model3D != null && (_groundMode || _treeMode || _kitMode)) { PaintGround(cellIndex, col, row); return; }
            PaintWallTiles(cellIndex, new[] { (col, row) });
        }

        private int _overlayBeforePaint, _overlayBeforeWalls;

        private int OverlayOf(PermissionLayer layer) => layer == PermissionLayer.Type ? 2 : layer == PermissionLayer.Footsteps ? FootstepOverlay : 1;

        private bool _paintWalls;
        // Terrain's tools paint walking and type while this is on.
        public bool PaintWalls
        {
            get => _paintWalls;
            set
            {
                if (value && !_terrainMode || !Set(ref _paintWalls, value)) return;
                if (value)
                {
                    _overlayBeforeWalls = _overlayModeIndex;
                    OverlayModeIndex = OverlayOf(_permissionLayer);
                    SideTabIndex = 0;
                    GroundNote = "Painting walking and type, P to stop";
                }
                else
                {
                    OverlayModeIndex = _overlayBeforeWalls;
                    if (SideTabIndex == 0 && _terrainMode) SideTabIndex = TerrainTab;
                    GroundNote = "";
                }
                OnPropertyChanged(nameof(PaintPermissions));
                BuildMarks();
            }
        }

        private bool WallsShown => _overlayModeIndex > 0 && _overlayModeIndex != HeightOverlay;
        private bool CollisionShown => _overlayModeIndex == 1 || _overlayModeIndex == FootstepOverlay;

        private void PaintWallTiles(int cellIndex, IEnumerable<(int x, int z)> tiles, Func<int, int, byte, byte> valueAt = null)
        {
            if (Model3D == null || !WallsShown) return;
            HeaderMapCell cell = IsHeaderView && cellIndex >= 0 && cellIndex < _headerCells.Count ? _headerCells[cellIndex] : null;
            MapFile map = IsHeaderView ? cell?.Map : _map;
            if (map == null) return;
            bool collision = CollisionShown;
            byte[,] grid = collision ? map.Collisions : map.Types;
            valueAt ??= (_, _, old) => !collision ? TypePaintValue : _overlayModeIndex == FootstepOverlay
                ? TilePermissions.WithCollision(old, null, _footstepSound) : TilePermissions.WithCollision(old, _paintBlocked, -1);
            bool changed = false;
            foreach ((int col, int row) in tiles.Where(t => MapFile.OnMap(t.x, t.z)))
            {
                byte value = valueAt(col, row, grid[row, col]);
                changed |= grid[row, col] != value;
                grid[row, col] = value;
            }
            if (cell != null) SelectedHeaderMapIndex = cellIndex;
            if (!changed) return;
            if (cell != null) cell.Dirty = true;
            MarkDirty();
            RebuildOverlay();
            PaintedTile?.Invoke(this, EventArgs.Empty);
        }

        // Erase restores the walls as opened.
        private bool WallTool(int cellIndex, int col, int row)
        {
            MapFile map = MapAt(cellIndex).map;
            if (map == null || !WallsShown) return true;
            byte[,] grid = CollisionShown ? map.Collisions : map.Types;
            switch (CurrentTool)
            {
                case TerrainTool.Pick:
                    PickPermission(grid[row, col]);
                    return true;
                case TerrainTool.Fill:
                    if (_shapeFrom != null) return true;
                    _shapeFrom = (cellIndex, col, row);
                    PaintWallTiles(cellIndex, SameWall(grid, col, row));
                    return true;
                case TerrainTool.Erase:
                    RestoreWalls(cellIndex, Footprint(col, row));
                    return true;
                default:
                    return false;
            }
        }

        private void RestoreWalls(int cellIndex, IEnumerable<(int x, int z)> tiles)
        {
            if (MapAt(cellIndex).map is MapFile map && _originalWalls.TryGetValue(map, out (byte[,] collisions, byte[,] types) was))
                PaintWallTiles(cellIndex, tiles, (x, z, _) => (CollisionShown ? was.collisions : was.types)[z, x]);
        }

        private static HashSet<(int x, int z)> SameWall(byte[,] grid, int col, int row)
        {
            HashSet<(int x, int z)> found = new HashSet<(int x, int z)>();
            Queue<(int x, int z)> todo = new Queue<(int x, int z)>();
            todo.Enqueue((col, row));
            while (todo.Count > 0)
            {
                (int x, int z) = todo.Dequeue();
                if (!MapFile.OnMap(x, z) || grid[z, x] != grid[row, col] || !found.Add((x, z))) continue;
                todo.Enqueue((x + 1, z)); todo.Enqueue((x - 1, z)); todo.Enqueue((x, z + 1)); todo.Enqueue((x, z - 1));
            }
            return found;
        }

        public int BuildingCount => IsHeaderView ? _headerBuildingIndex.Count : (_map?.Buildings?.Count ?? 0);
    }
}
