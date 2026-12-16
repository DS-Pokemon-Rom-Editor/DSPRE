using DSPRE.Avalonia.Gl;
using DSPRE.Models;
using DSPRE.ROMFiles;
using DSPRE.Resources;
using LibNDSFormats.NSBTX;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using static DSPRE.RomInfo;
using AvBitmap = global::Avalonia.Media.Imaging.Bitmap;
using LibNDSFormats.NSBMD;
using Avalonia.Platform;
using Avalonia.Media.Imaging;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapTilesViewModel
    {
        private string BuildingPicturesMissing()
        {
            if (_map?.Buildings == null || _map.Buildings.Count == 0) return null;
            try
            {
                AreaData area = new AreaData(_areaId);
                List<MapImportCheck.BuildingTrouble> found = MapImportCheck.Buildings(_map, _areaId, _family);
                if (found.Count == 0) return null;
                SortedDictionary<uint, List<string>> bad = new SortedDictionary<uint, List<string>>(
                    found.ToDictionary(t => t.Model, t => t.NoSuchModel ? new List<string> { "no such model" } : t.Lacking));
                return $"These buildings draw pink because building pack {area.BuildingsTileset} of area {_areaId} lacks their textures: "
                     + string.Join("; ", bad.Take(4).Select(kv => $"{kv.Key} ({string.Join(", ", kv.Value.Take(3))})"))
                     + (bad.Count > 4 ? $" and {bad.Count - 4} more" : "") + ".";
            }
            catch (Exception ex) { AppLogger.Error("MapTiles.BuildingPictures: " + ex.Message); return null; }
        }

        private DirNames? BuildingSet() => Textures.Area(_areaId).BuildingModels;

        public List<(int index, double x0, double z0, double x1, double z1)> BuildingSquares() => BuildingFootprints.Of(_map, _areaId, BuildingsTurn, BuildingSet());

        private int _selectedBuilding = -1;
        public int SelectedBuilding
        {
            get => _selectedBuilding;
            set { if (Set(ref _selectedBuilding, value)) GridChanged?.Invoke(this, EventArgs.Empty); }
        }

        /// <summary>Moves warps, signs and mailboxes by a moved building.</summary>
        public Func<(double x0, double z0, double x1, double z1), int, int, (int warps, int fixtures)> WarpsFollow { get; set; }

        public Func<ISet<(int x, int z)>> WarpTiles { get; set; }

        // Returns an action that puts back the map editor's staged files and event moves.
        public Func<Action> OutsideNow { get; set; }

        private sealed record BuildingPress((byte[] map, Action putBack) Before, (double x0, double z0, double x1, double z1) Was,
                                            List<(Building b, short x, short z)> Moving);
        private BuildingPress _buildingAtPress;

        public void PressBuilding(int index)
        {
            if (_map?.Buildings == null || index < 0 || index >= _map.Buildings.Count) return;
            SelectedBuilding = index;
            Building b = _map.Buildings[index];
            List<(int index, double x0, double z0, double x1, double z1)> all = BuildingSquares();
            (int index, double x0, double z0, double x1, double z1) rect = all.FirstOrDefault(r => r.index == index);
            List<(Building b, short x, short z)> moving = new[] { index }.Concat(BuildingFootprints.AttachedTo(all, index))
                .Select(i => (_map.Buildings[i], _map.Buildings[i].XPosition, _map.Buildings[i].ZPosition)).ToList();
            _buildingAtPress = new BuildingPress(((byte[])_map.ToByteArray().Clone(), OutsideNow?.Invoke()), (rect.x0, rect.z0, rect.x1, rect.z1), moving);
            Note = $"Building {index:D2} · model {b.ModelID} · {b.XPosition},{b.ZPosition}";
        }

        public void DragBuilding(int index, int dx, int dz)
        {
            if (_buildingAtPress == null || index != _selectedBuilding) return;
            foreach ((Building b, short x, short z) in _buildingAtPress.Moving)
            {
                b.XPosition = (short)(x + dx);
                b.ZPosition = (short)(z + dz);
            }
            GridChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ReleaseBuilding(int index, int dx, int dz)
        {
            if (_buildingAtPress is not BuildingPress press || index != _selectedBuilding) return;
            _buildingAtPress = null;
            if (dx == 0 && dz == 0) return;
            DragBuilding(index, dx, dz);
            Remember(press.Before);
            Building b = _map.Buildings[index];
            if (BuildingFootprints.CrossesSeam(press.Was, dx, dz))
            {
                Note = "Blocked tiles and warps don't follow across the map edge.";
                Dirty = true;
                return;
            }
            int moved = BuildingFootprints.MovePermissions(_map, press.Was, dx, dz);
            (int warps, int fixtures) = WarpsFollow?.Invoke(press.Was, dx, dz) ?? (0, 0);
            Note = $"Moved building {index:D2} to {b.XPosition},{b.ZPosition}"
                 + (moved > 0 ? $", its {moved} blocked squares" : "")
                 + (warps > 0 ? $", {warps} warp{(warps > 1 ? "s" : "")}" : "")
                 + (MapEditorViewModel.FixturesText(fixtures) is string carried ? $", {carried}" : "")
                 + (press.Moving.Count > 1 ? $", {Plural.Of(press.Moving.Count - 1, "attached building")}." : ".")
                 + " Save from the Map editor.";
            // Set last: the map editor records its undo step when this turns on.
            Dirty = true;
        }

        public void OverBuilding(int? index)
        {
            if (index is not int i || _map?.Buildings == null || i >= _map.Buildings.Count) return;
            Building b = _map.Buildings[i];
            Under = $"Building {i:D2}  ·  model {b.ModelID}  ·  at {b.XPosition},{b.ZPosition}  ·  drag the outline to move it";
        }
    }
}
