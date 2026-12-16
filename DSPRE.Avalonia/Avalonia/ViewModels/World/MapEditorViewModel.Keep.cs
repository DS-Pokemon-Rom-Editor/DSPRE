using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.Models;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        private readonly Dictionary<(int cell, int x, int z), (byte collision, byte type)> _wallsBefore = new Dictionary<(int cell, int x, int z), (byte collision, byte type)>();
        private readonly Dictionary<(int cell, MapFile map), Func<int, int, bool>> _kept = new Dictionary<(int cell, MapFile map), Func<int, int, bool>>();

        // Painting sets permissions only through here, so the Keep settings apply
        private void SetWalls(int cellIndex, MapFile map, int x, int z, byte? collision, byte? type)
        {
            if (!_kept.TryGetValue((cellIndex, map), out Func<int, int, bool> kept))
                _kept[(cellIndex, map)] = kept = BuildingFootprints.KeptPermissions(map, AreaOfCell(cellIndex), WarpTilesOf(MapIndexOfCell(cellIndex)),
                    models: BuildingSet(AreaOfCell(cellIndex)), turned: BuildingRotationEnabled,
                    modelBefore: _strokeStart?.Maps.FirstOrDefault(p => ReferenceEquals(p.Map, map))?.Model);
            if (kept(x, z)) return;
            _wallsBefore.TryAdd((cellIndex, x, z), (map.Collisions[z, x], map.Types[z, x]));
            if (collision is byte c) map.Collisions[z, x] = c;
            if (type is byte t) map.Types[z, x] = t;
        }

        private int MapIndexOfCell(int cellIndex)
            => IsHeaderView && cellIndex >= 0 && cellIndex < _headerCells.Count ? _headerCells[cellIndex].MapIndex : _selectedMapIndex;

        private int AreaOfCell(int cellIndex)
            => IsHeaderView && cellIndex >= 0 && cellIndex < _headerCells.Count ? _headerCells[cellIndex].AreaId : _areaId;
    }
}
