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
    public sealed class PainterOption
    {
        public byte Value { get; }
        public string Name { get; }
        public PainterOption(byte v, string n) { Value = v; Name = n; }
        public override string ToString() => Name;
    }

    /// <summary>One map belonging to the currently viewed header, kept loaded (not discarded after
    /// render) so painting/building edits can target it and it can be saved individually.</summary>
    internal sealed class HeaderMapCell
    {
        public int CellX, CellY, MapIndex;
        public byte AreaId;
        public ushort HeaderId;
        public bool Neighbour;
        public float AltitudeY;
        public MapFile Map;
        public bool Dirty;
    }

    /// <summary>Edits map permissions, buildings and models, one map or a whole header.</summary>
    public partial class MapEditorViewModel : INotifyPropertyChanged, IEditorWithUnsavedChanges, ISupportsUndo, IDetachable, ITourMode
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        private bool Set<T>(ref T f, T v, [CallerMemberName] string n = null)
        { if (EqualityComparer<T>.Default.Equals(f, v)) return false; f = v; OnPropertyChanged(n); return true; }

        private Window _owner;

        private void Run(Func<Task> action, string failed) => _ = DialogHelper.GuardAsync(action, failed, "Map editor", _owner);
        private bool _suppress;
        private MapFile _map;

        public MapModelEditorViewModel MapModel { get; } = new MapModelEditorViewModel();

        private bool _watchingGeometry;

        private void WatchGeometry()
        {
            if (_watchingGeometry) return;
            _watchingGeometry = true;
            MapModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MapModelEditorViewModel.Changed) && MapModel.Changed)
                    MarkDirty();
            };
        }
        private Dictionary<int, byte> _mapToArea;   // map index → areaDataID (for the correct tileset)

        private readonly List<HeaderMapCell> _headerCells = new List<HeaderMapCell>();
        // Flat Buildings-list index → (cell index in _headerCells, building index within that map).
        private readonly List<(int CellIndex, int BuildingIndex)> _headerBuildingIndex = new List<(int, int)>();

        /// <summary>Raised after each preview rebuild, so the view refreshes GL and grids.</summary>
        public event EventHandler MapLoaded;

        public ObservableCollection<string> MapNames { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> Buildings { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> MapTilesets { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> BuildingTilesets { get; } = new ObservableCollection<string>();

        public ObservableCollection<string> ViewModes { get; } = new ObservableCollection<string> { "Single map", "Full matrix", "This header" };
        public ObservableCollection<string> Matrices { get; } = new ObservableCollection<string>();

        private int _viewModeIndex;
        public int ViewModeIndex
        {
            get => _viewModeIndex;
            set
            {
                if (RecordSwitchGuard.IsSnappingBack) return;
                if (value != _viewModeIndex && _dirty && !_suppress)
                {
                    // Every view reloads from disk, so ask first and leave the picker where it was.
                    RecordSwitchGuard.SnapBack(() => _viewModeIndex, v => _viewModeIndex = v, () => OnPropertyChanged(nameof(ViewModeIndex)));
                    if (!_switchPending) _ = SwitchAfterGuardAsync("view", () => ViewModeIndex = value);
                    return;
                }
                if (Set(ref _viewModeIndex, value))
                {
                    RememberPlace();
                    OnPropertyChanged(nameof(IsSingleMap)); OnPropertyChanged(nameof(BuildHereTip)); OnPropertyChanged(nameof(IsMatrixView)); OnPropertyChanged(nameof(NoHeaderNote));
                    OnPropertyChanged(nameof(IsHeaderView)); OnPropertyChanged(nameof(CanEdit));
                    foreach (string tip in new[] { nameof(MoveBuildingsTip), nameof(PermissionsTip), nameof(TerrainTip) }) OnPropertyChanged(tip);
                    if (!CanEdit) PaintMode = false;
                    OnPropertyChanged(nameof(IsStitchedView));
                    OnPropertyChanged(nameof(MeshToggleEnabled));
                    RefreshView();
                    OnPropertyChanged(nameof(CanEditModel));
                    OnPropertyChanged(nameof(EditModelTip));
                    OnPropertyChanged(nameof(FocusedMapIndex));
                }
            }
        }
        private static (string project, int view, int header)? _lastPlace;
        private bool _standalone;

        private void RememberPlace()
        {
            if (_standalone && _viewModeIndex >= 0 && _headerId >= 0) _lastPlace = (WorkDir, _viewModeIndex, _headerId);
        }

        private void ReturnToLastPlace()
        {
            if (RemembersPlace && InitialMapIndex < 0 && _lastPlace is (string project, int view, int header) && project == WorkDir && IsValidHeaderId(header))
            {
                HeaderId = header;
                ViewModeIndex = view;
            }
            _standalone = RemembersPlace;
        }

        public bool IsSingleMap => _viewModeIndex == 0;
        public bool IsMatrixView => _viewModeIndex == 1;
        public bool IsHeaderView => _viewModeIndex == 2;
        public bool CanEdit => IsSingleMap || IsHeaderView;
        public string MoveBuildingsTip => CanEdit ? "Drag handles or arrow keys (Shift+M)" : "Not in the Full matrix view";
        public string PermissionsTip => CanEdit ? "Click or drag to paint (Shift+P)" : "Not in the Full matrix view";
        public string TerrainTip => CanEdit ? "Ground, edges, cliffs and trees (Shift+T)" : "Not in the Full matrix view";
        public bool IsStitchedView => IsMatrixView || IsHeaderView;

        /// <summary>Headers for a standalone window's This header picker, by header ID.</summary>
        public ObservableCollection<string> HeaderNames { get; } = new ObservableCollection<string>();

        // Header that This header shows, from the Maps workspace or its picker.
        private int _headerId = -1;
        private bool _headerNavigationPending;
        public int HeaderId
        {
            get => _headerId;
            set
            {
                if (RecordSwitchGuard.IsSnappingBack || _headerId == value) return;
                if (!IsValidHeaderId(value))
                {
                    OnPropertyChanged(nameof(SelectedHeaderIndex));
                    return;
                }

                if (HasUnsavedChanges)
                {
                    RecordSwitchGuard.SnapBack(() => _headerId, v => _headerId = v, () => OnPropertyChanged(nameof(SelectedHeaderIndex)));
                    if (!_headerNavigationPending)
                    {
                        _ = ConfirmHeaderNavigationAsync(value);
                    }
                    return;
                }

                ApplyHeaderId(value);
            }
        }

        /// <summary>
        /// The camera number this header asks for, so the preview frames the map the way the games do.
        /// </summary>
        public int CameraId
        {
            get
            {
                try { return _headerId < 0 ? 0 : MapHeader.GetMapHeader((ushort)_headerId).CameraAngleID; }
                catch (Exception ex) { AppLogger.WarnOnce("MapEditorViewModel.CameraId", ex); return 0; }
            }
        }

        /// <summary>The two music numbers this header carries, day and night.</summary>
        public int MusicDayId => HeaderMusic(true);
        public int MusicNightId => HeaderMusic(false);

        private int HeaderMusic(bool day)
        {
            try
            {
                if (_headerId < 0) return 0;
                MapHeader h = MapHeader.GetMapHeader((ushort)_headerId);
                return day ? h.MusicDayID : h.MusicNightID;
            }
            catch (Exception ex) { AppLogger.WarnOnce("MapEditorViewModel.HeaderMusic", ex); return 0; }
        }

        /// <summary>Alias for HeaderId, so the standalone picker and the sidebar share one path.</summary>
        public int SelectedHeaderIndex { get => _headerId; set => HeaderId = value; }

        private void ApplyHeaderId(int value)
        {
            _headerId = value;
            RememberPlace();
            OnPropertyChanged(nameof(SelectedHeaderIndex));
            if (IsHeaderView) BuildHeaderPreview();
        }

        private bool IsValidHeaderId(int value)
            => value >= -1 && (HeaderNames.Count == 0 || value < HeaderNames.Count);


        private int _selectedMatrix = -1;
        public int SelectedMatrixIndex { get => _selectedMatrix; set { if (Set(ref _selectedMatrix, value) && !_suppress && value >= 0 && IsMatrixView) BuildMatrixPreview(); } }

        private string _matrixInfo = "";
        public string MatrixInfo { get => _matrixInfo; set => Set(ref _matrixInfo, value); }

        private int _mapTilesetIndex = -1;
        public int MapTilesetIndex { get => _mapTilesetIndex; set { if (Set(ref _mapTilesetIndex, value) && !_suppress && _map != null) { EditArea(a => a.MapTileset = (ushort)value); RebuildPreview(); } } }

        private int _buildingTilesetIndex;
        public int BuildingTilesetIndex { get => _buildingTilesetIndex; set { if (Set(ref _buildingTilesetIndex, value) && !_suppress && _map != null) { EditArea(a => a.BuildingsTileset = (ushort)(value - 1)); RebuildPreview(); } } }

        private bool _dirty;
        public bool HasUnsavedChanges => _dirty || _staged.IsDirty;

        // Maps, packs, areas, matrices and event files wait in _staged until one Save writes them.
        private StagedArchive _archive => new StagedArchive(DirNames.Maps, _staged);
        private readonly HashSet<int> _platesToClear = new();

        private void SyncMapNames()
        {
            int count = _archive.Count;
            while (MapNames.Count > count) MapNames.RemoveAt(MapNames.Count - 1);
            while (MapNames.Count < count) MapNames.Add("Map " + MapNames.Count);
        }

        private void ListMaps()
        {
            int count = _archive.Count;
            MapNames.Clear();
            for (int i = 0; i < count; i++) MapNames.Add("Map " + i);
        }

        private void SaveStaged()
        {
            List<int> areas = _staged.Pending(DirNames.AreaData).Select(p => p.Id).ToList();
            List<int> matrices = _staged.Pending(DirNames.Matrices).Select(p => p.Id).ToList();
            List<int> maps = _staged.Pending(DirNames.Maps).Select(p => p.Id).ToList();
            List<int> events = _staged.Pending(DirNames.EventFiles).Select(p => p.Id).ToList();
            _staged.Save();
            foreach (int area in areas) AppEvents.RaiseAreaDataSaved(this, area);
            foreach (int matrix in matrices) AppEvents.RaiseMatrixSaved(this, matrix);
            foreach (int map in maps) AppEvents.RaiseMapSaved(this, map);
            foreach (int file in events) AppEvents.RaiseEventFileSaved(this, file);
            foreach (int id in _platesToClear) KeptPlatesFile.Save(id, null);
            _platesToClear.Clear();
        }
        public string UnsavedChangesDescription
            => StagedArchive.Join(IsHeaderView ? $"Header {_headerId} maps" : $"Map {_selectedMapIndex}", _dirty,
                string.Join(", ", new[] { _archive.Describe("map", "maps"), StagedArchive.Describe("map textures", "map textures", _staged.Pending(DirNames.MapTextures)) }
                    .Where(s => s.Length > 0)));
        public void SaveChanges() => Save();
        public void DiscardChanges()
        {
            _dirty = false;
            _staged.Discard();
            if (_area != null) { _area = AreaInStore(_areaId); RaiseArea(); }
            ForgetCopiedTextures();
            _copies.Clear();
            _headersToSave.Clear();
            _platesToClear.Clear();
            _suppress = true;
            ListMaps();
            if (_selectedMapIndex >= MapNames.Count) _selectedMapIndex = MapNames.Count - 1;
            _suppress = false;
            OnPropertyChanged(nameof(SelectedMapIndex));
            OnPropertyChanged(nameof(HasUnsavedChanges));
            ClearPendingEvents();

            if (IsHeaderView) BuildHeaderPreview();               // reloads every cell's map fresh from disk
            else if (_selectedMapIndex >= 0) LoadMap(_selectedMapIndex);
            else MapModel.Open(null, 0, GameFamily, null);
        }
        // Kept per map: painting asks every stroke and the scan reads every header and matrix.
        private readonly Dictionary<int, List<(ushort header, int x, int y)>> _headersUsing = new Dictionary<int, List<(ushort header, int x, int y)>>();

        private void ForgetHeadersUsing(object sender, int id) => _headersUsing.Clear();

        private void ForgetHeadersUsing(object sender, DirNames dir)
        {
            if (dir is DirNames.Matrices or DirNames.DynamicHeaders) _headersUsing.Clear();
        }

        private int _headersCounted = -1;

        public List<(ushort header, int x, int y)> HeadersUsingMap(int mapIndex)
        {
            if (mapIndex < 0) return new List<(ushort, int, int)>();
            int headers = GetHeaderCount();
            if (headers != _headersCounted) { _headersUsing.Clear(); _headersCounted = headers; }
            if (!_headersUsing.TryGetValue(mapIndex, out List<(ushort header, int x, int y)> found))
                _headersUsing[mapIndex] = found = ScanHeadersUsingMap(mapIndex);
            return found.ToList();
        }

        private static List<(ushort header, int x, int y)> ScanHeadersUsingMap(int mapIndex)
            => HeaderLinks.MapCells().Where(c => c.Map == mapIndex).Select(c => (c.Header, c.X, c.Y)).ToList();

        public void AfterMapModelEdited()
        {
            _lacks.Clear();
            if (MapModel.Changed)
            {
                if (IsHeaderView && _selectedHeaderMap >= 0 && _selectedHeaderMap < _headerCells.Count) _headerCells[_selectedHeaderMap].Dirty = true;
                MarkDirty();
            }
            RefreshBuildings();
            // The tiles editor numbers buildings within its one map; the header view lists every map's.
            if (MapModel.Tiles.SelectedBuilding is int picked && picked >= 0)
            {
                int shown = IsHeaderView
                    ? _headerBuildingIndex.FindIndex(t => t.CellIndex == _selectedHeaderMap && t.BuildingIndex == picked)
                    : picked;
                if (shown >= 0 && shown < Buildings.Count) SelectedBuildingIndex = shown;
            }

            // Adding textures makes a new pack and points the area at it. Rereading the area would drop
            // area edits still pending here.
            if (IsSingleMap && !_areaDirty) ResolveTilesetForMap(_selectedMapIndex);
            else SyncTilesetsToArea();

            RebuildPreview();
            OnPropertyChanged(nameof(Collisions));
            OnPropertyChanged(nameof(Types));
            OnPropertyChanged(nameof(UnsavedChangesDescription));
            if (MapModel.Changed)
            {
                MapFile edited = IsHeaderView ? MapAt(Math.Max(0, _selectedHeaderMap)).map : _map;
                Run(() => OfferBorrowedPicturesAsync(edited), "Checking the map's textures failed.");
            }
        }

        public void MarkDirty() { RecordUndo(); if (_dirty) return; _dirty = true; OnPropertyChanged(nameof(HasUnsavedChanges)); }

        // Notifies even when only staged members were waiting, so the title mark clears after a save.
        private void SetClean() { _history.MarkSaved(); _dirty = false; OnPropertyChanged(nameof(HasUnsavedChanges)); }

        private async Task ConfirmHeaderNavigationAsync(int newHeaderId)
        {
            _headerNavigationPending = true;
            try
            {
                if (!await global::DSPRE.Avalonia.UnsavedChangesDialog.ShowIfNeededAsync(
                    _owner, this, "Map header"))
                {
                    return;
                }

                if (!IsValidHeaderId(newHeaderId))
                {
                    return;
                }

                ApplyHeaderId(newHeaderId);
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ConfirmHeaderNavigationAsync", ex))
            {
                AppLogger.Error("Map header navigation failed: " + ex);
                await DialogHelper.ShowErrorAsync($"Couldn't switch headers:\n{ex.Message}", "Map editor");
            }
            finally
            {
                _headerNavigationPending = false;
                OnPropertyChanged(nameof(SelectedHeaderIndex));
            }
        }

        public MapEditorViewModel() { if (Design.IsDesignMode) MapNames.Add("Map 0"); }
        public MapEditorViewModel(bool _) { }

        /// <summary>Map a standalone window opens on; -1 opens on the first.</summary>
        public int InitialMapIndex { get; set; } = -1;

        /// <summary>A Map editor window reopens on the last header it showed.</summary>
        public bool RemembersPlace { get; init; }

        // SetupAsync runs on every ROM switch, so subscribe only once.
        private bool _romPatchHandlerSubscribed;

        public async Task SetupAsync(Window owner)
        {
            _owner = owner;
            try
            {
                DSUtils.TryUnpackNarcs(new List<DirNames> {
                    DirNames.Maps, DirNames.ExteriorBuildingModels, DirNames.BuildingTextures, DirNames.MapTextures,
                    DirNames.Matrices, DirNames.AreaData, DirNames.DynamicHeaders, DirNames.SynthOverlay });
                if (GameFamily == GameFamilies.HGSS)
                    DSUtils.TryUnpackNarcs(new List<DirNames> { DirNames.InteriorBuildingModels });
                _mapToArea = BuildMapAreaLookup();
                RefreshBuildingRotationPatchState();
                if (!_romPatchHandlerSubscribed)
                {
                    _romPatchHandlerSubscribed = true;
                    AppEvents.RomPatchStateChanged += OnRomPatchStateChanged;
                    AppEvents.MapSaved += OnMapSavedElsewhere;
                    AppEvents.AreaDataSaved += OnAreaSavedElsewhere;
                    AppEvents.EventFileSaved += OnEventFileSavedElsewhere;
                    AppEvents.HeaderSaved += ForgetHeadersUsing;
                    AppEvents.MatrixSaved += ForgetHeadersUsing;
                    AppEvents.ArchiveMemberSaved += ForgetHeadersUsing;
                }

                // Rebuilt on every ROM load, so cleared first.
                ForgetProjectPainting();
                TypePainters.Clear();
                foreach (TileBehaviour b in TilePermissions.BehavioursFor(GameFamily)) TypePainters.Add(new PainterOption(b.Value, b.Label));
                TypeNames.Clear(); TypeKeys.Clear();
                foreach (PainterOption o in TypePainters) { TypeNames.Add(o.Name); TypeKeys.Add(o.Value); }
                if (TypePainters.Count > 0) TypePainterIndex = 0;
                OnPropertyChanged(nameof(TypeValue));
                ResetPermissionsForGame();

                _suppress = true;
                MapTilesets.Clear();
                BuildingTilesets.Clear();
                int mapTexCount = Filesystem.GetMapTexturesCount();
                for (int i = 0; i < mapTexCount; i++) MapTilesets.Add("Map textures " + i);
                BuildingTilesets.Add("None");
                int bldTexCount = Filesystem.GetBuildingTexturesCount();
                for (int i = 0; i < bldTexCount; i++) BuildingTilesets.Add("Building textures " + i);
                // The first pack until the area data is read, so the map shows textured.
                if (MapTilesets.Count > 0) MapTilesetIndex = 0;
                _suppress = false;

                ListMaps();
                int count = MapNames.Count;

                Matrices.Clear();
                int matrixCount = Filesystem.GetMatrixCount();
                for (int i = 0; i < matrixCount; i++) Matrices.Add("Matrix " + i);
                _suppress = true; if (matrixCount > 0) { _selectedMatrix = 0; OnPropertyChanged(nameof(SelectedMatrixIndex)); } _suppress = false;

                HeaderNames.Clear();
                IReadOnlyList<string> headerNames = HeaderLabels.Friendly();
                if (headerNames != null) foreach (string n in headerNames) HeaderNames.Add(n);
                // A standalone window has no sidebar to set HeaderId, so default to the first.
                if (_headerId < 0 && HeaderNames.Count > 0) HeaderId = 0;

                StatusText = $"{Plural.Of(count, "map")}.";
                if (count > 0) SelectedMapIndex = InitialMapIndex >= 0 && InitialMapIndex < count ? InitialMapIndex : 0;
                ReturnToLastPlace();
                // Learn edges in the background so the tool opens without waiting
                _ = Task.Run(() =>
                {
                    try { _ = MapKits.Learned.Value; }
                    catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.LearnKits", ex)) { }
                });
                // Not in the kits' task: they take the gate themselves, and it can't be taken twice.
                _ = PreviewFileGate.RunAsync(() =>
                {
                    try { return PictureCopy.Holders.Value; }
                    catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.TextureHolders", ex)) { return null; }
                });
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.SetupAsync", ex))
            {
                StatusText = "Error: " + ex.Message;
                await DialogHelper.ShowErrorAsync($"Couldn't set up the Map editor:\n{ex.Message}", "Map editor");
            }
        }
    }
}
