using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using DSPRE.Avalonia;
namespace DSPRE.Avalonia.ViewModels.Shell
{
    public class SettingsWindowViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        private bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(name);
            return true;
        }

        // ----------------------------------------------------------------
        // Snapshot of paths at load time (for dirty/close detection)
        // ----------------------------------------------------------------

        private string _oldExportPath;
        private string _oldMapImportPath;
        private string _oldOpenDefaultPath;

        // ----------------------------------------------------------------
        // Bound properties
        // ----------------------------------------------------------------

        private string _exportPath = string.Empty;
        public string ExportPath
        {
            get => _exportPath;
            set => Set(ref _exportPath, value);
        }

        private string _mapImportPath = string.Empty;
        public string MapImportPath
        {
            get => _mapImportPath;
            set => Set(ref _mapImportPath, value);
        }

        private string _openDefaultRom = string.Empty;
        public string OpenDefaultRom
        {
            get => _openDefaultRom;
            set => Set(ref _openDefaultRom, value);
        }

        private bool _neverAskForOpening;
        public bool NeverAskForOpening
        {
            get => _neverAskForOpening;
            set => Set(ref _neverAskForOpening, value);
        }

        private bool _autoCheckUpdates;
        public bool AutoCheckUpdates
        {
            get => _autoCheckUpdates;
            set => Set(ref _autoCheckUpdates, value);
        }

        private bool _showWelcomeOnStartup = true;
        public bool ShowWelcomeOnStartup
        {
            get => _showWelcomeOnStartup;
            set => Set(ref _showWelcomeOnStartup, value);
        }

        private bool _askBeforeSwitchingProject = true;
        public bool AskBeforeSwitchingProject
        {
            get => _askBeforeSwitchingProject;
            set => Set(ref _askBeforeSwitchingProject, value);
        }

        // Inverse of DspreSettings.guidedTourShown: checked = tour runs after the next ROM load.
        private bool _showGuidedTourNextLoad;
        public bool ShowGuidedTourNextLoad
        {
            get => _showGuidedTourNextLoad;
            set => Set(ref _showGuidedTourNextLoad, value);
        }

        private bool _showEditorTours;
        public bool ShowEditorTours
        {
            get => _showEditorTours;
            set => Set(ref _showEditorTours, value);
        }

        private bool _autoUpdateDBs;
        public bool AutoUpdateDBs
        {
            get => _autoUpdateDBs;
            set => Set(ref _autoUpdateDBs, value);
        }

        private decimal _uiScale;
        public decimal UiScale
        {
            get => _uiScale;
            set => Set(ref _uiScale, value);
        }

        public string[] LinkedFileIdPlaces { get; } = ["In a list", "On the tabs"];

        private int _linkedFileIdPlace;
        public int LinkedFileIdPlace
        {
            get => _linkedFileIdPlace;
            set => Set(ref _linkedFileIdPlace, value);
        }

        public string[] ThemeNames { get; } = { "Dark", "Light" };

        // ── Who stands beside notices and dialogs, saved with the project ──
        private string _noticeProject;

        /// <summary>Whether the follower rows show: HGSS projects whose followers can be read.</summary>
        public bool ShowNoticeFollower { get; private set; }

        /// <summary>Whether the player row shows: any other project.</summary>
        public bool ShowNoticePlayer { get; private set; }

        public string[] NoticeFollowerChoices { get; } = { "Shuckle", "Specific Pokémon", "Random" };
        public string[] NoticePlayerChoices { get; } = { "Boy", "Girl" };

        private int _noticeFollowerIndex;
        public int NoticeFollowerIndex
        {
            get => _noticeFollowerIndex;
            set { if (Set(ref _noticeFollowerIndex, value)) OnPropertyChanged(nameof(NoticeSpeciesEnabled)); }
        }

        public bool NoticeSpeciesEnabled => NoticeFollowerIndex == (int)Data.NoticeFollowerKind.Specific;

        private int _noticeFollowerSpecies = Data.NoticeArt.DefaultSpecies;
        public int NoticeFollowerSpecies
        {
            get => _noticeFollowerSpecies;
            set => Set(ref _noticeFollowerSpecies, value);
        }

        public int MaxNoticeSpecies => DSPRE.ROMFiles.HgssFollowers.SpeciesCount;

        /// <summary>Read once. Empty with no project open, so the picker shows numbers.</summary>
        public string[] NoticeSpeciesNames => _speciesNames ??= HasProject ? RomInfo.GetPokemonNamesOrEmpty() : Array.Empty<string>();

        private string[] _speciesNames;

        public string[] NoticeFrameChoices => WindowFrames.Names;

        private int _noticeFrameIndex;
        public int NoticeFrameIndex
        {
            get => _noticeFrameIndex;
            set => Set(ref _noticeFrameIndex, value);
        }

        /// <summary>Whether the frame row shows: any open project.</summary>
        public bool ShowNoticeFrame { get; private set; }

        private int _noticePlayerIndex;
        public int NoticePlayerIndex
        {
            get => _noticePlayerIndex;
            set => Set(ref _noticePlayerIndex, value);
        }

        private bool _showParameterNames;
        public bool ShowParameterNames { get => _showParameterNames; set => Set(ref _showParameterNames, value); }

        // Names, kinds and cached exports follow the setting, so reload like a database import.
        private static void ReloadScriptDatabase()
        {
            string database = System.IO.Path.Combine(DSPRE.ROMFiles.ScriptFile.CurrentRomDatabaseFolder(), "scrcmd_database.json");
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try { DSPRE.ROMFiles.ScriptFile.ReloadDatabaseAndReparseAll(database); }
                catch (Exception ex) when (AppLogger.Noted("SettingsWindowViewModel.ReloadScriptDatabase", ex)) { }
            });
        }

        // Order matches SettingsManager.Settings.TextEditorTyping.
        public string[] TextTypingChoices { get; } = { "Replaces the line", "Adds to the end", "Does nothing" };

        private int _textTypingIndex;
        public int TextTypingIndex
        {
            get => _textTypingIndex;
            set { if (value >= 0) Set(ref _textTypingIndex, value); }
        }

        // ── Emulator for Build and Run: index 0 asks each time, the rest follow Emulators.All ──
        public string[] EmulatorChoices { get; } = new[] { "Ask each time" }.Concat(Emulators.All.Select(Emulators.DisplayName)).ToArray();

        private readonly System.Collections.Generic.Dictionary<string, string> _emulatorPaths = new();

        private int _emulatorIndex;
        public int EmulatorIndex
        {
            get => _emulatorIndex;
            set { if (value >= 0 && Set(ref _emulatorIndex, value)) RaiseEmulator(); }
        }

        private EmulatorKind? SelectedEmulator => _emulatorIndex > 0 ? Emulators.All[_emulatorIndex - 1] : null;
        public bool HasSelectedEmulator => SelectedEmulator != null;
        public string EmulatorPath => SelectedEmulator is EmulatorKind k && _emulatorPaths.TryGetValue(k.ToString(), out string p) ? p : "";

        private void RaiseEmulator()
        {
            OnPropertyChanged(nameof(HasSelectedEmulator));
            OnPropertyChanged(nameof(EmulatorPath));
        }

        public async Task ChangeEmulatorPathCommandAsync(Window owner)
        {
            List<FilePickerFileType> filters = OperatingSystem.IsWindows()
                ? new System.Collections.Generic.List<global::Avalonia.Platform.Storage.FilePickerFileType> { new("Programs") { Patterns = new[] { "*.exe" } } }
                : null;
            string path = await DialogHelper.OpenFileAsync(owner, "Choose the emulator", filters);
            if (path == null) return;
            EmulatorKind kind = SelectedEmulator ?? Emulators.Guess(path) ?? EmulatorKind.BizHawk;
            _emulatorPaths[kind.ToString()] = path;
            _emulatorIndex = Array.IndexOf(Emulators.All, kind) + 1;
            OnPropertyChanged(nameof(EmulatorIndex));
            RaiseEmulator();
        }

        public void ClearEmulatorPath()
        {
            if (SelectedEmulator is EmulatorKind k) _emulatorPaths.Remove(k.ToString());
            RaiseEmulator();
        }

        // ── Track changes: git and gh, empty to use the ones on PATH ──
        private string _gitPath = "", _ghPath = "";
        public string GitPath { get => _gitPath; set => Set(ref _gitPath, value ?? ""); }
        public string GitHubCliPath { get => _ghPath; set => Set(ref _ghPath, value ?? ""); }

        public async Task ChooseToolPathAsync(Window owner, string name, Action<string> set)
        {
            List<FilePickerFileType> filters = OperatingSystem.IsWindows()
                ? new List<FilePickerFileType> { new(name) { Patterns = new[] { name + ".exe" } } }
                : null;
            string path = await DialogHelper.OpenFileAsync(owner, "Where is " + name + "?", filters);
            if (path != null) set(path);
        }

        // ── The save Build and Run offers to start the open project from ──
        public bool HasProject => AvaloniaEditorLauncher.IsRomLoaded && !string.IsNullOrEmpty(RomInfo.WorkDir);

        private string _testSavePath = "";
        private string _testSaveProject;
        public string TestSavePath { get => _testSavePath; set => Set(ref _testSavePath, value ?? ""); }

        public async Task ChooseTestSaveCommandAsync(Window owner)
        {
            List<FilePickerFileType> filters = new()
            {
                new("Save files") { Patterns = new[] { "*.sav", "*.SaveRAM", "*.dsv", "*.bin" } },
                new("All files") { Patterns = new[] { "*" } },
            };
            string path = await DialogHelper.OpenFileAsync(owner, "Choose a save", filters);
            if (path != null) TestSavePath = path;
        }

        private int _themeIndex;
        public int ThemeIndex
        {
            get => _themeIndex;
            // Applied when picked, not on Save, so the window shows the choice.
            set { if (Set(ref _themeIndex, value) && value >= 0) ThemeManager.SetDark(value == 0); }
        }

        private string _versionLabel = string.Empty;
        public string VersionLabel
        {
            get => _versionLabel;
            private set => Set(ref _versionLabel, value);
        }

        // ── 3D-view camera behaviour (mouse) ──────────────────────────────────────────
        private decimal _camPanSpeed = 1m;
        public decimal CamPanSpeed { get => _camPanSpeed; set => Set(ref _camPanSpeed, value); }

        private decimal _camOrbitSpeed = 1m;
        public decimal CamOrbitSpeed { get => _camOrbitSpeed; set => Set(ref _camOrbitSpeed, value); }

        private decimal _camZoomSpeed = 1m;
        public decimal CamZoomSpeed { get => _camZoomSpeed; set => Set(ref _camZoomSpeed, value); }

        private bool _camInvertPanX;   public bool CamInvertPanX   { get => _camInvertPanX;   set => Set(ref _camInvertPanX, value); }
        private bool _camInvertPanY;   public bool CamInvertPanY   { get => _camInvertPanY;   set => Set(ref _camInvertPanY, value); }
        private bool _camInvertOrbitX; public bool CamInvertOrbitX { get => _camInvertOrbitX; set => Set(ref _camInvertOrbitX, value); }
        private bool _camInvertOrbitY; public bool CamInvertOrbitY { get => _camInvertOrbitY; set => Set(ref _camInvertOrbitY, value); }
        private bool _camInvertZoom;   public bool CamInvertZoom   { get => _camInvertZoom;   set => Set(ref _camInvertZoom, value); }

        private bool _keepDoorTiles;     public bool KeepDoorTiles     { get => _keepDoorTiles;     set => Set(ref _keepDoorTiles, value); }
        private bool _keepBuildingWalls; public bool KeepBuildingWalls { get => _keepBuildingWalls; set => Set(ref _keepBuildingWalls, value); }
        private bool _keepWarpTiles;     public bool KeepWarpTiles     { get => _keepWarpTiles;     set => Set(ref _keepWarpTiles, value); }
        private bool _keepWarpEvents;    public bool KeepWarpEvents    { get => _keepWarpEvents;    set => Set(ref _keepWarpEvents, value); }
        private bool _keepFloorChanges;  public bool KeepFloorChanges  { get => _keepFloorChanges;  set => Set(ref _keepFloorChanges, value); }
        private bool _showNeighbours;    public bool ShowNeighbourHeaders  { get => _showNeighbours;  set { if (Set(ref _showNeighbours, value)) OnPropertyChanged(nameof(PaintNeighbourTip)); } }
        public string PaintNeighbourTip => _showNeighbours ? "Strokes carry on past the border" : "Needs Show neighbouring headers";
        private bool _paintNeighbours;   public bool PaintNeighbourHeaders { get => _paintNeighbours; set => Set(ref _paintNeighbours, value); }

        public string[] SharedMapChoices { get; } = { "Ask", "Change it everywhere", "Make a copy for this header" };
        public string[] CopyTexturesChoices { get; } = { "Ask", "Copy them", "Leave them grey" };
        public string[] OwnPackTexturesChoices { get; } = { "Ask", "Add them", "Leave them grey" };
        public string[] OwnPackPlaceChoices { get; } = { "Ask", "Into the area's map textures", "Into new map textures" };
        public string[] KeptPlatesChoices { get; } = { "Ask", "Replace them", "Keep them" };
        public string[] PdsmsBuildingsChoices { get; } = { "Ask", "Use the PDSMS map's", "Keep this map's" };
        private int _sharedMapChoice;      public int SharedMapChoice      { get => _sharedMapChoice;      set => Set(ref _sharedMapChoice, value); }
        private int _sharedPackTextures;   public int SharedPackTexturesChoice { get => _sharedPackTextures; set => Set(ref _sharedPackTextures, value); }
        private int _ownPackTextures;      public int OwnPackTexturesChoice    { get => _ownPackTextures;    set => Set(ref _ownPackTextures, value); }
        private int _tilesetTextures;      public int TilesetTexturesChoice    { get => _tilesetTextures;    set => Set(ref _tilesetTextures, value); }
        private int _ownPackPlace;         public int OwnPackPlaceChoice       { get => _ownPackPlace;       set => Set(ref _ownPackPlace, value); }
        private int _keptPlatesChoice;     public int KeptPlatesChoice     { get => _keptPlatesChoice;     set => Set(ref _keptPlatesChoice, value); }
        private int _pdsmsBuildingsChoice; public int PdsmsBuildingsChoice { get => _pdsmsBuildingsChoice; set => Set(ref _pdsmsBuildingsChoice, value); }

        // ----------------------------------------------------------------
        // Constructor
        // ----------------------------------------------------------------

        public SettingsWindowViewModel()
        {
            if (Design.IsDesignMode)
            {
                VersionLabel = "DSPRE version 1.0.0 (Preview)";
                ExportPath = @"C:\Export";
                MapImportPath = @"C:\Maps";
                OpenDefaultRom = @"C:\game.nds";
                AutoCheckUpdates = true;
                AutoUpdateDBs = false;
                NeverAskForOpening = false;
                return;
            }
            VersionLabel = $"DSPRE version {AppInfo.GetDSPREVersion()}";

            ExportPath       = SettingsManager.Settings.ExportPath        ?? string.Empty;
            MapImportPath    = SettingsManager.Settings.MapImportStarterPoint ?? string.Empty;
            OpenDefaultRom   = SettingsManager.Settings.OpenDefaultRom    ?? string.Empty;
            NeverAskForOpening = SettingsManager.Settings.NeverAskForOpening;
            AutoCheckUpdates = SettingsManager.Settings.AutomaticallyCheckForUpdates;
            AutoUpdateDBs    = SettingsManager.Settings.AutomaticallyUpdateDBs;
            ShowWelcomeOnStartup = SettingsManager.Settings.ShowWelcomeOnStartup;
            AskBeforeSwitchingProject = SettingsManager.Settings.AskBeforeSwitchingProject;
            TextTypingIndex = Math.Clamp(SettingsManager.Settings.TextEditorTyping, 0, TextTypingChoices.Length - 1);
            ShowParameterNames = !SettingsManager.Settings.RotomParameterKindsOnly;
            ShowGuidedTourNextLoad = !SettingsManager.Settings.GuidedTourShown;
            ShowEditorTours = SettingsManager.Settings.ShowEditorTours;
            UiScale           = (decimal)SettingsManager.Settings.UiScale;
            LinkedFileIdPlace = SettingsManager.Settings.LinkedFileIdsOnTabs ? 1 : 0;
            // Saved only if the same project is still open, as with the test save.
            _noticeProject = HasProject ? RomInfo.WorkDir : null;
            ShowNoticeFollower = _noticeProject != null && Data.NoticeArt.ShowsFollower;
            ShowNoticePlayer = _noticeProject != null && !ShowNoticeFollower;
            ShowNoticeFrame = _noticeProject != null;
            if (_noticeProject != null)
            {
                NoticeFollowerIndex = (int)Data.NoticeArt.Follower;
                NoticeFollowerSpecies = Math.Clamp(Data.NoticeArt.FollowerSpecies, 1, Math.Max(1, MaxNoticeSpecies));
                NoticePlayerIndex = Data.NoticeArt.PlayerGirl ? 1 : 0;
                NoticeFrameIndex = Data.NoticeArt.FrameIndex;
            }
            _themeIndex       = ThemeManager.IsDark ? 0 : 1;

            CamPanSpeed      = (decimal)SettingsManager.Settings.CamPanSpeed;
            CamOrbitSpeed    = (decimal)SettingsManager.Settings.CamOrbitSpeed;
            CamZoomSpeed     = (decimal)SettingsManager.Settings.CamZoomSpeed;
            CamInvertPanX    = SettingsManager.Settings.CamInvertPanX;
            CamInvertPanY    = SettingsManager.Settings.CamInvertPanY;
            CamInvertOrbitX  = SettingsManager.Settings.CamInvertOrbitX;
            CamInvertOrbitY  = SettingsManager.Settings.CamInvertOrbitY;
            CamInvertZoom    = SettingsManager.Settings.CamInvertZoom;
            KeepDoorTiles     = SettingsManager.Settings.KeepDoorTiles;
            KeepBuildingWalls = SettingsManager.Settings.KeepBuildingWalls;
            KeepWarpTiles     = SettingsManager.Settings.KeepWarpTiles;
            KeepWarpEvents    = SettingsManager.Settings.KeepWarpEvents;
            KeepFloorChanges  = SettingsManager.Settings.KeepFloorChanges;
            ShowNeighbourHeaders  = SettingsManager.Settings.ShowNeighbourHeaders;
            PaintNeighbourHeaders = SettingsManager.Settings.PaintNeighbourHeaders;
            SharedMapChoice      = (int)SettingsManager.Settings.SharedMapChoice;
            SharedPackTexturesChoice = (int)SettingsManager.Settings.SharedPackTexturesChoice;
            OwnPackTexturesChoice = (int)SettingsManager.Settings.OwnPackTexturesChoice;
            TilesetTexturesChoice = (int)SettingsManager.Settings.TilesetTexturesChoice;
            OwnPackPlaceChoice = (int)SettingsManager.Settings.OwnPackPlaceChoice;
            KeptPlatesChoice     = (int)SettingsManager.Settings.KeptPlatesChoice;
            PdsmsBuildingsChoice = (int)SettingsManager.Settings.PdsmsBuildingsChoice;

            _gitPath = SettingsManager.Settings.GitPath ?? "";
            _ghPath = SettingsManager.Settings.GitHubCliPath ?? "";
            foreach (KeyValuePair<string, string> kv in SettingsManager.Settings.EmulatorPaths ?? new System.Collections.Generic.Dictionary<string, string>())
                _emulatorPaths[kv.Key] = kv.Value;
            _emulatorIndex = Enum.TryParse(SettingsManager.Settings.PreferredEmulator, out EmulatorKind preferred)
                ? Array.IndexOf(Emulators.All, preferred) + 1 : 0;
            // The window outlives a project switch, so the test save stays with the project it was read for.
            _testSaveProject = HasProject ? RomInfo.WorkDir : null;
            _testSavePath = _testSaveProject != null ? TestSaves.For(_testSaveProject) ?? "" : "";

            // snapshot for unsaved-changes detection
            _oldExportPath      = ExportPath;
            _oldMapImportPath   = MapImportPath;
            _oldOpenDefaultPath = OpenDefaultRom;
        }

        // ----------------------------------------------------------------
        // Commands (called from code-behind)
        // ----------------------------------------------------------------

        public async Task SaveCommandAsync(Window owner)
        {
            SettingsManager.Settings.ExportPath              = ExportPath;
            SettingsManager.Settings.MapImportStarterPoint  = MapImportPath;
            SettingsManager.Settings.OpenDefaultRom         = OpenDefaultRom;
            SettingsManager.Settings.NeverAskForOpening     = NeverAskForOpening;
            SettingsManager.Settings.AutomaticallyCheckForUpdates = AutoCheckUpdates;
            SettingsManager.Settings.AutomaticallyUpdateDBs = AutoUpdateDBs;
            SettingsManager.Settings.ShowWelcomeOnStartup   = ShowWelcomeOnStartup;
            SettingsManager.Settings.AskBeforeSwitchingProject = AskBeforeSwitchingProject;
            SettingsManager.Settings.TextEditorTyping       = TextTypingIndex;
            bool reloadScripts = SettingsManager.Settings.RotomParameterKindsOnly == ShowParameterNames;
            SettingsManager.Settings.RotomParameterKindsOnly = !ShowParameterNames;
            SettingsManager.Settings.GuidedTourShown        = !ShowGuidedTourNextLoad;
            if (ShowGuidedTourNextLoad) SettingsManager.Settings.EditorToursShown?.Clear();
            SettingsManager.Settings.ShowEditorTours        = ShowEditorTours;
            SettingsManager.Settings.UiScale                = (double)UiScale;
            SettingsManager.Settings.LinkedFileIdsOnTabs    = LinkedFileIdPlace == 1;
            if (_noticeProject != null && _noticeProject == RomInfo.WorkDir)
            {
                if (ShowNoticeFollower)
                {
                    Data.NoticeArt.Follower = (Data.NoticeFollowerKind)NoticeFollowerIndex;
                    Data.NoticeArt.FollowerSpecies = NoticeFollowerSpecies;
                }
                if (ShowNoticePlayer) Data.NoticeArt.PlayerGirl = NoticePlayerIndex == 1;
                if (Data.NoticeArt.FrameIndex != NoticeFrameIndex)
                {
                    Data.NoticeArt.FrameIndex = NoticeFrameIndex;
                    Data.NoticeArt.Reset();
                }
            }

            SettingsManager.Settings.CamPanSpeed     = (float)CamPanSpeed;
            SettingsManager.Settings.CamOrbitSpeed   = (float)CamOrbitSpeed;
            SettingsManager.Settings.CamZoomSpeed    = (float)CamZoomSpeed;
            SettingsManager.Settings.CamInvertPanX   = CamInvertPanX;
            SettingsManager.Settings.CamInvertPanY   = CamInvertPanY;
            SettingsManager.Settings.CamInvertOrbitX = CamInvertOrbitX;
            SettingsManager.Settings.CamInvertOrbitY = CamInvertOrbitY;
            SettingsManager.Settings.CamInvertZoom   = CamInvertZoom;
            SettingsManager.Settings.KeepDoorTiles     = KeepDoorTiles;
            SettingsManager.Settings.KeepBuildingWalls = KeepBuildingWalls;
            SettingsManager.Settings.KeepWarpTiles     = KeepWarpTiles;
            SettingsManager.Settings.KeepWarpEvents    = KeepWarpEvents;
            SettingsManager.Settings.ShowNeighbourHeaders  = ShowNeighbourHeaders;
            SettingsManager.Settings.PaintNeighbourHeaders = PaintNeighbourHeaders;
            SettingsManager.Settings.KeepFloorChanges  = KeepFloorChanges;
            SettingsManager.Settings.SharedMapChoice = (Answer)SharedMapChoice;
            SettingsManager.Settings.SharedPackTexturesChoice = (Answer)SharedPackTexturesChoice;
            SettingsManager.Settings.OwnPackTexturesChoice = (Answer)OwnPackTexturesChoice;
            SettingsManager.Settings.TilesetTexturesChoice = (Answer)TilesetTexturesChoice;
            SettingsManager.Settings.OwnPackPlaceChoice = (Answer)OwnPackPlaceChoice;
            SettingsManager.Settings.KeptPlatesChoice = (Answer)KeptPlatesChoice;
            SettingsManager.Settings.PdsmsBuildingsChoice = (Answer)PdsmsBuildingsChoice;

            SettingsManager.Settings.GitPath = GitPath;
            SettingsManager.Settings.GitHubCliPath = GitHubCliPath;
            SettingsManager.Settings.EmulatorPaths = new System.Collections.Generic.Dictionary<string, string>(_emulatorPaths);
            SettingsManager.Settings.PreferredEmulator = SelectedEmulator?.ToString() ?? "";
            if (_testSaveProject != null) TestSaves.Remember(_testSaveProject, TestSavePath);

            _oldExportPath      = ExportPath;
            _oldMapImportPath   = MapImportPath;
            _oldOpenDefaultPath = OpenDefaultRom;

            SettingsManager.Save();
            if (reloadScripts && RomInfo.HasRotomProject) ReloadScriptDatabase();
            SaveNotice.Saved("settings");
        }

        public async Task ChangeExportPathCommandAsync(Window owner)
        {
            string path = await DialogHelper.OpenFolderAsync(owner, "Select ROM export path");
            if (path != null)
                ExportPath = path;
        }

        public async Task ChangeMapImportPathCommandAsync(Window owner)
        {
            string path = await DialogHelper.OpenFolderAsync(owner, "Select initial map import path");
            if (path != null)
                MapImportPath = path;
        }

        public async Task ChangeOpenDefaultRomCommandAsync(Window owner)
        {
            string path = await DialogHelper.OpenFolderAsync(owner, "Select default ROM folder");
            if (path == null) return;

            if (!path.EndsWith("DSPRE_contents"))
            {
                bool proceed = await DialogHelper.AskYesNoAsync(
                    "Not a DSPRE project folder (..._DSPRE_contents). Use it anyway?",
                    "Warning");
                if (!proceed) return;
            }

            OpenDefaultRom = path;
        }

        public void ClearExportPath()      => ExportPath     = string.Empty;
        public void ClearMapImportPath()   => MapImportPath  = string.Empty;
        public void ClearOpenDefaultRom()  => OpenDefaultRom = string.Empty;

        public void CheckForUpdates()    => ShellIntegration.CheckForUpdates(false);
        public void CheckDBUpdates()     => ScriptDatabaseSetup.CheckForDatabaseUpdates(false);

        /// <summary>Returns false if the window close should be cancelled.</summary>
        public async Task<bool> ConfirmCloseAsync()
        {
            bool dirty = ExportPath    != _oldExportPath
                      || MapImportPath != _oldMapImportPath
                      || OpenDefaultRom != _oldOpenDefaultPath;

            if (!dirty) return true;

            return await DialogHelper.AskYesNoAsync(
                "Unsaved changes. Close without saving?",
                "Exit");
        }
    }
}
