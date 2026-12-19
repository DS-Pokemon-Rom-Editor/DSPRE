using System.Collections.ObjectModel;
using global::Avalonia.Media;
using DSPRE.Avalonia.Gl;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    /// <summary>A painter choice with how many tiles of the shown map use it.</summary>
    public sealed class PermissionLegendRow
    {
        public int Value { get; init; }
        public string Name { get; init; }
        public int Count { get; init; }
        public IBrush Swatch { get; init; }
        public System.Action<PermissionLegendRow> Choose { get; init; }

        public bool Chosen { get; init; }
        public bool Picked { get => Chosen; set { if (value && !Chosen) Choose?.Invoke(this); } }
    }

    // The layer shown is the layer painted: walking, footsteps (HGSS) or type.
    public partial class MapEditorViewModel
    {
        public enum PermissionLayer { Walking, Footsteps, Type }

        private PermissionLayer _permissionLayer;
        public PermissionLayer ShownLayer
        {
            get => _permissionLayer;
            set
            {
                if (value == PermissionLayer.Footsteps && !HasFootsteps) value = PermissionLayer.Walking;
                if (!Set(ref _permissionLayer, value)) return;
                if (_paintWalls || PaintPermissions) OverlayModeIndex = OverlayOf(value);
                OnPropertyChanged(nameof(PermissionShowsWalking));
                OnPropertyChanged(nameof(PermissionShowsFootsteps));
                OnPropertyChanged(nameof(PermissionShowsType));
                OnPropertyChanged(nameof(PermissionKey));
                RefreshPermissionLegend();
            }
        }

        // Radio buttons: unchecking one does nothing, checking another moves the layer.
        public bool PermissionShowsWalking { get => _permissionLayer == PermissionLayer.Walking; set { if (value) ShownLayer = PermissionLayer.Walking; } }
        public bool PermissionShowsFootsteps { get => _permissionLayer == PermissionLayer.Footsteps; set { if (value) ShownLayer = PermissionLayer.Footsteps; } }
        public bool PermissionShowsType { get => _permissionLayer == PermissionLayer.Type; set { if (value) ShownLayer = PermissionLayer.Type; } }

        public bool HasFootsteps => TilePermissions.HasFootsteps(GameFamily);

        // The single map, or the header map picked above.
        private MapFile PermissionMap =>
            IsHeaderView ? (_selectedHeaderMap >= 0 && _selectedHeaderMap < _headerCells.Count && Paintable(_headerCells[_selectedHeaderMap])
                ? _headerCells[_selectedHeaderMap].Map : null)
            : IsSingleMap ? _map : null;

        public byte[,] Collisions => PermissionMap?.Collisions;
        public byte[,] Types => PermissionMap?.Types;
        public bool HasPermissionGrid => PermissionMap != null;
        public bool NeedsPermissionMapPick => IsHeaderView && PermissionMap == null;
        public string PermissionPickNote => _selectedHeaderMap >= 0 && _selectedHeaderMap < _headerCells.Count
            ? "This map is view only." : "Pick a map above.";

        public string PermissionKey => (_permissionLayer switch
        {
            PermissionLayer.Footsteps => "Number: the footstep sound. Dark: blocked. Crossed out: grass or water, which plays its own sound.",
            PermissionLayer.Type => "Number: the tile's type.",
            _ => HasFootsteps ? "Green: walkable (00). Red: blocked (80). Footstep sounds stay as they are." : "Green: walkable (00). Red: blocked (80).",
        }) + "\nLeft-click paints, middle-click fills, right-click picks.";

        private bool _paintBlocked = true;
        public bool PaintBlocked
        {
            get => _paintBlocked;
            set { if (Set(ref _paintBlocked, value)) { OnPropertyChanged(nameof(PaintWalkable)); RefreshPermissionLegend(); } }
        }
        public bool PaintWalkable { get => !_paintBlocked; set => PaintBlocked = !value; }

        public ObservableCollection<string> FootstepChoices { get; } = BuildFootstepChoices();

        private static ObservableCollection<string> BuildFootstepChoices()
        {
            ObservableCollection<string> choices = new ObservableCollection<string>();
            for (int sound = 0; sound < TilePermissions.FootstepCount; sound++)
                choices.Add($"[{sound:X2}] {TilePermissions.FootstepName(sound)}");
            return choices;
        }

        private int _footstepSound;
        public int FootstepSound
        {
            get => _footstepSound;
            set { if (value >= 0 && Set(ref _footstepSound, value)) RefreshPermissionLegend(); }
        }

        public bool CanPlayFootstep => HasFootsteps && FootstepSounds.IsAvailable;
        public string PlayFootstepTip => CanPlayFootstep ? "Play this sound" : "This ROM's footstep sounds weren't found";

        public void PlayFootstep()
        {
            if (FootstepSounds.Play(_footstepSound) is string why) StatusText = why;
        }

        /// <summary>A collision after painting the walking or footsteps layer over it.</summary>
        public byte PaintCollisionOver(byte old) => _permissionLayer == PermissionLayer.Footsteps
            ? TilePermissions.WithCollision(old, null, _footstepSound)
            : TilePermissions.WithCollision(old, _paintBlocked, -1);

        public void PickPermission(byte value)
        {
            if (_permissionLayer == PermissionLayer.Type) { TypeValue = value; return; }
            PaintBlocked = TilePermissions.IsBlocked(value);
            if (HasFootsteps && TilePermissions.SoundOf(value) < TilePermissions.FootstepCount) FootstepSound = TilePermissions.SoundOf(value);
        }

        public ObservableCollection<PermissionLegendRow> PermissionLegend { get; } = new ObservableCollection<PermissionLegendRow>();

        public void RefreshPermissionLegend()
        {
            PermissionLegend.Clear();
            if (_permissionLayer == PermissionLayer.Type) { RefreshTypeLegend(); return; }
            byte[,] collisions = Collisions;
            if (collisions == null) return;
            bool footsteps = _permissionLayer == PermissionLayer.Footsteps;
            int[] counts = new int[footsteps ? TilePermissions.FootstepCount : 2];
            foreach (byte v in collisions)
            {
                int key = footsteps ? TilePermissions.SoundOf(v) : TilePermissions.IsBlocked(v) ? 1 : 0;
                if (key < counts.Length) counts[key]++;
            }
            for (int key = 0; key < counts.Length; key++)
            {
                if (footsteps && counts[key] == 0) continue;
                PermissionLegend.Add(new PermissionLegendRow
                {
                    Value = key,
                    Name = footsteps ? TilePermissions.FootstepName(key) : key == 1 ? "Blocked" : "Walkable",
                    Count = counts[key],
                    Swatch = footsteps ? PermissionColors.Brush((byte)key, true, footsteps: true) : PermissionColors.Brush(key == 1 ? TilePermissions.BlockedBit : (byte)0, true),
                    Chosen = footsteps ? key == _footstepSound : (key == 1) == _paintBlocked,
                    Choose = PaintWith,
                });
            }
        }

        private void RefreshTypeLegend()
        {
            byte[,] types = Types;
            if (types == null) return;
            int[] counts = new int[256];
            foreach (byte v in types) counts[v]++;
            for (int v = 0; v < counts.Length; v++)
            {
                if (counts[v] == 0) continue;
                PermissionLegend.Add(new PermissionLegendRow
                {
                    Value = v,
                    Name = TilePermissions.BehaviourLabel((byte)v, GameFamily),
                    Count = counts[v],
                    Swatch = PermissionColors.Brush((byte)v, false),
                    Chosen = v == TypePaintValue,
                    Choose = PaintWith,
                });
            }
        }

        public void PaintWith(PermissionLegendRow row)
        {
            if (row == null) return;
            if (_permissionLayer == PermissionLayer.Footsteps) FootstepSound = row.Value;
            else if (_permissionLayer == PermissionLayer.Type) TypeValue = row.Value;
            else PaintBlocked = row.Value == 1;
        }

        public bool MayEditPermissions()
        {
            _declinedMap = -1;
            return !HoldForSharing(IsHeaderView ? _selectedHeaderMap : -1);
        }

        public void MarkPermissionsEdited()
        {
            if (IsHeaderView && _selectedHeaderMap >= 0 && _selectedHeaderMap < _headerCells.Count) _headerCells[_selectedHeaderMap].Dirty = true;
            MarkDirty();
            RebuildOverlay();
            RefreshPermissionLegend();
        }

        private string _permissionHover = "";
        public string PermissionHover { get => _permissionHover; private set => Set(ref _permissionHover, value); }

        public void HoverPermission((int col, int row)? at)
        {
            MapFile map = PermissionMap;
            if (map == null || at is not (int col, int row)) { PermissionHover = ""; return; }
            PermissionHover = $"{col}, {row}  ·  {TilePermissions.CollisionLabel(map.Collisions[row, col], GameFamily)}"
                            + $"  ·  {TilePermissions.BehaviourLabel(map.Types[row, col], GameFamily)}"
                            + (TilePermissions.PlaysOwnStep(map.Types[row, col], GameFamily) ? "  ·  plays its own sound, not a footstep" : "");
        }

        private const int FootstepOverlay = 3;

        private void ResetPermissionsForGame()
        {
            bool heights = Gating.Gates.Shows("Beta.MapPainting");
            if (OverlayModes.Contains("Footsteps") != HasFootsteps || OverlayModes.Contains("Ground height") != heights)
            {
                OverlayModeIndex = 0;
                while (OverlayModes.Count > FootstepOverlay) OverlayModes.RemoveAt(FootstepOverlay);
                if (HasFootsteps) OverlayModes.Add("Footsteps");
                if (heights) OverlayModes.Add("Ground height");
            }
            if (!HasFootsteps && _permissionLayer == PermissionLayer.Footsteps) ShownLayer = PermissionLayer.Walking;
            OnPropertyChanged(nameof(HasFootsteps));
            OnPropertyChanged(nameof(CanPlayFootstep));
            OnPropertyChanged(nameof(PlayFootstepTip));
            OnPropertyChanged(nameof(PermissionKey));
        }

        public void RefreshPermissionMap()
        {
            OnPropertyChanged(nameof(HasPermissionGrid));
            OnPropertyChanged(nameof(NeedsPermissionMapPick));
            OnPropertyChanged(nameof(PermissionPickNote));
            PermissionMapChanged?.Invoke(this, System.EventArgs.Empty);
            RefreshPermissionLegend();
        }

        /// <summary>The grid's map changed: another map, header map or view.</summary>
        public event System.EventHandler PermissionMapChanged;
    }
}
