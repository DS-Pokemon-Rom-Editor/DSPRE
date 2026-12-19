using System.Linq;
﻿using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using DSPRE.Avalonia.Gl;
using DSPRE.ROMFiles;
using DSPRE.Avalonia.ViewModels;
using System.Collections.Generic;

namespace DSPRE.Avalonia.Views.World
{
    public partial class MapEditorView : UserControl
    {
        private MapEditorViewModel VM => DataContext as MapEditorViewModel;
        private bool _setupDone;
        private Gl3DPointerNavigation _nav;

        public MapEditorView()
        {
            InitializeComponent();
            DSPRE.Avalonia.Controls.SidePanelWidth.Remember(SplitGrid, () => SettingsManager.Settings.MapEditorSidePanelWidth,
                w => SettingsManager.Settings.MapEditorSidePanelWidth = w);
            CollisionThumb.IsCollision = true;
            TypeThumb.IsCollision = false;
            FootstepThumb.ShowsFootsteps = true;
            PermGrid.Changed += (_, _) =>
            {
                VM?.MarkPermissionsEdited();
                CollisionThumb.InvalidateVisual(); TypeThumb.InvalidateVisual(); FootstepThumb.InvalidateVisual();
            };
            PermGrid.MayPaint = () => VM?.MayEditPermissions() != false;
            PermGrid.Hovered += (_, at) => VM?.HoverPermission(at);
            PermGrid.Picked += (_, value) => VM?.PickPermission(value);
            DataContextChanged += (_, _) =>
            {
                if (VM is MapEditorViewModel vm)
                    vm.ReviewTextures = plan => TopLevel.GetTopLevel(this) is Window owner
                        ? new AddTexturesDialogView(plan).ShowDialog<bool>(owner) : System.Threading.Tasks.Task.FromResult(false);
            };

            // Left-drag pans, right-drag orbits, wheel zooms. In 3D edit mode a left-press grabs a
            // gizmo axis (to drag the building) or picks a building. See Gl3DPointerNavigation.
            _nav = new Gl3DPointerNavigation(GlHost, GlView)
            {
                IsPaintModeActive = () => VM?.PaintMode == true,
                PaintAt = PaintAt,
                PickAt = PickAt,
                HoverAt = HoverAt,
                PaintEnded = () => VM?.EndGroundStroke(),
                StrokeStarting = (shift, middle, right) => VM?.BeginStroke(shift, middle, right, _nav?.CtrlHeld == true),
                RightDragPaints = () => VM?.RightDragPaints == true,
                IsEditModeActive = () => VM?.EditMode3D == true,
                Pick = pos => { int b = PickBuilding(pos); if (b >= 0 && VM != null) VM.SelectedBuildingIndex = b; },
                Click = pos =>
                {
                    if (VM == null) return;
                    int b = GlView.ScreenToRay((float)pos.X, (float)pos.Y, out float ox, out float oy, out float oz, out float dx, out float dy, out float dz)
                        ? VM.BuildingAlong(ox, oy, oz, dx, dy, dz) : -1;
                    if (b < 0) b = PickBuilding(pos);
                    if (b >= 0) VM.SelectedBuildingIndex = b;
                },
                NudgeAxis = (axis, normDelta) =>
                {
                    if (VM == null) return;
                    float scale = VM.ModelScale; if (scale <= 0) scale = 1f;
                    VM.NudgeSelectedBuildingRaw(axis, normDelta / scale);
                },
            };

            // Arrow keys act only while the 3D view has focus, so side-panel inputs keep their own.
            GlHost.KeyDown += OnKeyDown;
            // Tool keys work wherever focus is in the editor, except while typing.
            AddHandler(KeyDownEvent, (_, e) =>
            {
                if (VM is not MapEditorViewModel vm || e.Source is TextBox || e.Key is Key.Space or Key.Escape or Key.Delete) return;
                if (vm.PressMapKey(e.Key.ToString(), (e.KeyModifiers & KeyModifiers.Control) != 0, (e.KeyModifiers & KeyModifiers.Shift) != 0) || CameraKey(e)) e.Handled = true;
            }, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
            GlHost.KeyUp += (_, e) => { if (e.Key == Key.O) EndPeek(); };
            GlView.UserMoved += (_, _) => LeaveGameView();
            GlHost.LostFocus += (_, _) => EndPeek();
            GlHost.SizeChanged += (_, _) => FitGameScreen();

            Loaded += OnLoadedSetup;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (VM != null && VM.PressMapKey(e.Key.ToString(), (e.KeyModifiers & KeyModifiers.Control) != 0, (e.KeyModifiers & KeyModifiers.Shift) != 0)) { e.Handled = true; return; }
            if (VM != null && e.Key == Key.O && e.KeyModifiers == KeyModifiers.Shift && !VM.ShowOriginal && Gating.Gates.Shows("Beta.MapPainting"))
            {
                _peeking = true;
                VM.ShowOriginal = true;
                e.Handled = true;
                return;
            }
            // In edit mode with a building selected, arrow keys nudge the building one tile along world
            // X/Z (intuitive in the top-down view). Otherwise they pan the camera.
            if (VM != null && VM.EditMode3D && VM.HasBuildingSelected)
            {
                (int x, int z)? nudge = e.Key switch
                {
                    Key.Left => GlView.GroundStep(-1, 0), Key.Right => GlView.GroundStep(1, 0),
                    Key.Up => GlView.GroundStep(0, -1), Key.Down => GlView.GroundStep(0, 1), _ => null,
                };
                if (nudge is (int x, int z)) { VM.NudgeSelectedBuildingTiles(x, z); e.Handled = true; return; }
            }
            const float step = 24f;
            switch (e.Key)
            {
                case Key.Left:  GlView.PanByScreen(step, 0); e.Handled = true; break;
                case Key.Right: GlView.PanByScreen(-step, 0); e.Handled = true; break;
                case Key.Up:    GlView.PanByScreen(0, step); e.Handled = true; break;
                case Key.Down:  GlView.PanByScreen(0, -step); e.Handled = true; break;
            }
        }

        /// <summary>2D locks the camera flat and drops perspective; 3D restores a normal orbit camera.</summary>
        private void ApplyViewMode()
        {
            if (VM == null) return;
            if (VM.Flat2D) LeaveGameView();
            GlView.Orthographic = VM.Flat2D;
            if (VM.Flat2D) GlView.SetOrientation(0f, 90f);
        }

        private float _gameFov;
        private bool _peeking;
        private (float yaw, float pitch)? _beforePainting;

        private void FollowPaintMode()
        {
            if (VM.PaintMode)
            {
                _beforePainting ??= (GlView.Yaw, GlView.Pitch);
                LeaveGameView();
                GlView.SetOrientation(0f, 89f);
            }
            else if (_beforePainting is (float yaw, float pitch))
            {
                _beforePainting = null;
                if (!VM.Flat2D) GlView.SetOrientation(yaw, pitch);
            }
        }

        private void CamGame_Click(object sender, RoutedEventArgs e)
        {
            if (VM?.Model3D == null) return;
            VM.Flat2D = false;
            FieldCameraEntry cam = FieldCamera.Entry(VM.CameraId, RomInfo.GameFamily);
            FieldCameraFraming.Apply(GlView, VM.Model3D, cam, VM.GameFocus, null);
            _gameFov = cam.Orthographic ? GlView.VerticalFieldOfViewDegrees : cam.FieldOfViewDegrees;
            VM.GameView = true;
            FitGameScreen();
        }

        private void FitGameScreen()
        {
            double w = GlView.Bounds.Width, h = GlView.Bounds.Height;
            if (VM?.GameView != true || w <= 0 || h <= 0) return;
            (double boxWidth, double boxHeight, float fov) = FieldCameraFraming.Fit(w, h, _gameFov);
            (GameScreenBox.Width, GameScreenBox.Height) = (boxWidth, boxHeight);
            if (fov > 0) GlView.VerticalFieldOfViewDegrees = fov;
            CountInView();
        }

        private void CountInView()
        {
            if (VM?.GameView == true) VM.ShowInView(GlView.PolygonsInView(4f / 3f, _gameFov));
        }

        private void EndPeek()
        {
            if (!_peeking || VM == null) return;
            _peeking = false;
            VM.ShowOriginal = false;
        }

        private void LeaveGameView()
        {
            if (VM == null || !VM.GameView) return;
            VM.GameView = false;
            GlView.Orthographic = VM.Flat2D;
            GlView.VerticalFieldOfViewDegrees = NsbmdGlControl.DefaultFovDegrees;
            GlView.Roll = 0f;
            GlView.SetFog(null, 0, 0, 0);
        }

        private void CamTop_Click(object sender, RoutedEventArgs e) { LeaveGameView(); GlView.SetOrientation(0f, 89f); }
        private void CamIso_Click(object sender, RoutedEventArgs e) { LeaveGameView(); GlView.SetOrientation(30f, 30f); }
        private void CamFront_Click(object sender, RoutedEventArgs e) { LeaveGameView(); GlView.SetOrientation(0f, 8f); }
        private void CamSide_Click(object sender, RoutedEventArgs e) { LeaveGameView(); GlView.SetOrientation(90f, 8f); }
        private void CamReset_Click(object sender, RoutedEventArgs e) { LeaveGameView(); GlView.ResetCamera(); }

        private bool CameraKey(KeyEventArgs e)
        {
            if (e.KeyModifiers != KeyModifiers.Shift || VM == null) return false;
            Action<object, RoutedEventArgs> press = e.Key switch
            {
                Key.D1 => CamGame_Click, Key.D2 => CamTop_Click, Key.D3 => CamIso_Click, Key.D4 => CamFront_Click, Key.D5 => CamSide_Click, _ => null,
            };
            if (press == null || (e.Key != Key.D1 && VM.Flat2D)) return false;
            press(this, new RoutedEventArgs());
            return true;
        }

        public MapEditorView(MapEditorViewModel vm) : this()
        {
            DataContext = vm;
        }

        private async void OnLoadedSetup(object sender, RoutedEventArgs e)
        {
            if (!_setupDone) await EnsureSetupAsync();
        }

        /// <summary>Sets up the view model once a ROM is loaded; <see cref="MapsWorkspaceView"/> calls it after
        /// every load. Events are wired once.</summary>
        /// <param name="ownerOverride">The owning window, for a tab not attached yet, which has no TopLevel.</param>
        public async Task EnsureSetupAsync(Window ownerOverride = null)
        {
            if (Design.IsDesignMode) return;
            MapEditorViewModel vm = VM;
            if (vm == null || !AvaloniaEditorLauncher.IsRomLoaded) return;
            Window owner = ownerOverride ?? TopLevel.GetTopLevel(this) as Window;
            if (owner == null) return;

            if (!_setupDone)
            {
                _setupDone = true;
                vm.MapLoaded += OnMapLoaded;
                vm.LayerViewChanged += (_, _) => GlView.SetLayerFades(VM.LayerFades);
                vm.TraceChanged += (_, _) => GlView.SetSprites(VM?.TraceSprites());
                vm.OverlayChanged += (_, _) =>
                {
                    GlView.SetOverlay(VM.OverlayMesh, VM.OverlayVertexCount);
                    GlView.OverlayAlpha = VM.TintStrength;
                    GlView.SetTileTint(VM.TintOn, VM.TintStrength, VM.TintOx, VM.TintOz, VM.TintSx, VM.TintSz, VM.TintRgba);
                };
                vm.PaintModeChanged += (_, _) => FollowPaintMode();
                vm.CursorChanged += (_, _) => GlView.SetCursor(VM.CursorMesh, VM.CursorVertexCount);
                vm.ViewModeChanged += (_, _) => ApplyViewMode();
                vm.PaintedTile += (_, _) => ShowPermissions();
                vm.PermissionMapChanged += (_, _) => ShowPermissions();
                vm.PropertyChanged += OnVmPropertyChanged;
                GlView.ShowTextures = vm.ShowTextures;
                GlView.ShowTileGrid = vm.ShowTileGrid;
                vm.EditModeChanged += (_, _) => RefreshGizmo();
                vm.GizmoTargetChanged += (_, _) => RefreshGizmo();
                vm.ResetCameraAsked += (_, _) => { LeaveGameView(); GlView.ResetCamera(); };
            }
            await vm.SetupAsync(owner);
            ApplyViewMode();
        }

        private void ShowPermissions()
        {
            if (VM == null) return;
            bool type = VM.PermissionShowsType;
            CollisionThumb.SetData(VM.Collisions);
            TypeThumb.SetData(VM.Types);
            FootstepThumb.Behaviours = VM.Types;
            FootstepThumb.SetData(VM.Collisions);
            PermGrid.IsCollision = !type;
            PermGrid.ShowsFootsteps = VM.PermissionShowsFootsteps;
            PermGrid.Behaviours = VM.Types;
            PermGrid.Painter = type ? null : VM.PaintCollisionOver;
            PermGrid.SetData(type ? VM.Types : VM.Collisions);
            PermGrid.PaintValue = VM.TypePaintValue;
            VM.RefreshPermissionLegend();
        }

        private void OnMapLoaded(object sender, EventArgs e)
        {
            VM.RefreshPermissionMap();
            if (!VM.SameScene) LeaveGameView();
            GlView.SetModel(VM.Model3D, keepView: VM.SameScene);
            GlView.BuildingAnimator = BuildingAnimatorFor(VM.Model3D);
            GlView.SetSprites(VM.TraceSprites());
            VM.RefreshLayers();
            CountInView();
            RefreshGizmo();
            VM.BuildMarks();
        }

        // Every edit rebuilds the scene and lands here, so the animator always matches the geometry shown.
        private SceneBuildingAnimator BuildingAnimatorFor(NsbmdRenderModel scene)
        {
            if (scene == null) return null;
            bool indoor = RomInfo.GameFamily == RomInfo.GameFamilies.HGSS && VM.AreaIndoor;
            try { return new SceneBuildingAnimator(scene, indoor, FieldTimeOfDay.Now); }
            catch (Exception ex)
            {
                AppLogger.Warn("Building animations for the map view: " + ex.Message);
                return null;
            }
        }

        /// <summary>Syncs the GL control's translate gizmo with the VM's edit mode + selected building.</summary>
        private void RefreshGizmo()
        {
            if (VM == null) return;
            GlView.EditMode = VM.EditMode3D;
            if (VM.EditMode3D && VM.TrySelectedBuildingAnchorNorm(out float nx, out float ny, out float nz))
                GlView.SetGizmoTarget(nx, ny, nz);
            else
                GlView.ClearGizmoTarget();
            // Without the move handle, the selected building is tinted and boxed instead.
            IReadOnlyList<NsbmdGlControl.HighlightBatch> highlight = VM.EditMode3D ? null : VM.SelectedBuildingHighlight();
            GlView.SetHighlight(highlight);
            GlView.SetOutline(MapEditorViewModel.OutlineOf(highlight));
        }

        private async void ChooseModel_Click(object sender, RoutedEventArgs e)
        {
            if (VM?.BuildingModelSource() is not (string dir, string texture)) return;
            BuildingModelPickerViewModel picker = new BuildingModelPickerViewModel(dir, texture, (int)VM.BModelId);
            if (TopLevel.GetTopLevel(this) is not Window owner) return;
            if (await new BuildingModelPickerView(picker).ShowDialog<int?>(owner) is int chosen) VM.BModelId = chosen;
        }

        /// <summary>Finds the building whose anchor is nearest the screen point (within a pixel radius), or -1.</summary>
        private int PickBuilding(Point p)
        {
            if (VM == null) return -1;
            int best = -1; float bestD = 16f;
            for (int i = 0; i < VM.BuildingCount; i++)
            {
                if (!VM.TryBuildingAnchorNorm(i, out float nx, out float ny, out float nz)) continue;
                if (!GlView.WorldToScreen(nx, ny, nz, out float sx, out float sy)) continue;
                float d = (float)Math.Sqrt((p.X - sx) * (p.X - sx) + (p.Y - sy) * (p.Y - sy));
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        // Paints the tile under the cursor with the current collision/type value (3D paint mode).
        private void PaintAt(Point pos)
        {
            if (VM == null) return;
            if (VM.TryTileAtScreen((float)pos.X, (float)pos.Y,
                    GlView.Projector(),
                    out int cellIndex, out int col, out int row))
                VM.PaintTile(cellIndex, col, row);
        }

        private void HoverAt(Point? pos)
        {
            if (VM == null) return;
            if (pos is Point p && VM.ShowsBrushCursor && VM.TryTileAtScreen((float)p.X, (float)p.Y,
                    GlView.Projector(),
                    out int cellIndex, out int col, out int row))
                VM.HoverTile(cellIndex, col, row);
            else VM.HoverTile(-1, -1, -1);
        }

        private void PickAt(Point pos)
        {
            if (VM == null) return;
            if (!VM.TryTileAtScreen((float)pos.X, (float)pos.Y,
                    GlView.Projector(),
                    out int cellIndex, out int col, out int row)) return;
            if (VM.TerrainMode && VM.InSelection(cellIndex, col, row)) { SelectionMenu().Open(GlHost); return; }
            if (VM.TerrainMode && VM.PaintMode && !(VM.GroundMode || VM.TreeMode)) VM.GroundMode = true;
            if (VM.GroundMode || VM.TreeMode) VM.PickGround(cellIndex, col, row, _nav.CtrlHeld);
        }

        private ContextMenu SelectionMenu()
        {
            object Item(MapEditorViewModel.MenuAction action)
            {
                if (action == null) return new Separator();
                MenuItem item = new MenuItem { Header = action.Header, InputGesture = action.Keys == null ? null : KeyGesture.Parse(action.Keys) };
                item.Click += (_, _) => action.Run();
                return item;
            }
            return new ContextMenu { ItemsSource = VM.SelectionActions.Select(Item).ToList() };
        }

        private void PlayFootstep_Click(object sender, RoutedEventArgs e) => VM?.PlayFootstep();

        private void OnVmPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(MapEditorViewModel.TypePaintValue) or nameof(MapEditorViewModel.ShownLayer)) ShowPermissions();
            else if (e.PropertyName == nameof(MapEditorViewModel.ShowTextures)) GlView.ShowTextures = VM.ShowTextures;
            else if (e.PropertyName == nameof(MapEditorViewModel.TilePiecesTitle)) global::Avalonia.Threading.Dispatcher.UIThread.Post(() => PiecesPanel.BringIntoView());
            else if (e.PropertyName == nameof(MapEditorViewModel.ShowTileGrid)) GlView.ShowTileGrid = VM.ShowTileGrid;
            else if (e.PropertyName == nameof(MapEditorViewModel.TerrainMode) && VM.TerrainMode)
                global::Avalonia.Threading.Dispatcher.UIThread.Post(FrameOwnMaps, global::Avalonia.Threading.DispatcherPriority.Background);
            else if (e.PropertyName == nameof(MapEditorViewModel.TourKey) && VM.TourKey is string tour)
                EditorTours.OfferOnce(this, tour);
        }

        // Fit the header's own maps after layout gives the side panels their width.
        private void FrameOwnMaps()
        {
            if (VM?.OwnMapsArea() is not (float x, float y, float z, float wide, float deep) || GlView.Bounds.Height <= 0) return;
            float slope = MathF.Tan(GlView.VerticalFieldOfViewDegrees * MathF.PI / 360f);
            float aspect = (float)(GlView.Bounds.Width / GlView.Bounds.Height);
            GlView.LookAt(x, y, z);
            GlView.Distance = 1.05f * Math.Max(deep / 2f / slope, wide / 2f / (slope * aspect));
        }

        private void Gizmos_Toggled(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox cb) GlView.ShowGizmos = cb.IsChecked == true;
        }

        private async void AnimatedPreview_Click(object sender, RoutedEventArgs e)
        {
            if (VM?.Model3D == null)
            {
                await DialogHelper.ShowErrorAsync("Load a map first, so there is something to animate.", "Animated preview");
                return;
            }
            AnimatedPreviewWindow win = new AnimatedPreviewWindow();
            win.ShowFor(TopLevel.GetTopLevel(this) as Window, VM.Model3D, VM.Area, null, null, VM.Collision,
                        cameraId: VM.CameraId, musicDayId: VM.MusicDayId, musicNightId: VM.MusicNightId);
        }

        private async void EditModel_Click(object sender, RoutedEventArgs e)
        {
            MapEditorViewModel vm = DataContext as MapEditorViewModel;
            if (vm == null) return;

            if (TopLevel.GetTopLevel(this) is not Window owner || !await vm.MayChangeShownMapAsync() || !vm.PrepareModelEdit()) return;

            try
            {
                vm.MapModel.Tiles.ImportedSinceOpen = false;
                (byte[,] collisions, byte[,] types) permissionsBefore = vm.PermissionsNow();
                MapModelEditorView window = new MapModelEditorView(vm.MapModel);
                await window.ShowDialog(owner);
                vm.AfterMapModelEdited();
                if (vm.MapModel.Tiles.ImportedSinceOpen && vm.ReviewImport(permissionsBefore, fromModelWindow: true) is MapImportReviewViewModel review)
                    await new MapImportReviewView(review).ShowDialog(owner);
            }
            finally { vm.EndModelEdit(); }
        }

        private async void Discard_Click(object sender, RoutedEventArgs e)
        {
            if (await DialogHelper.ConfirmDiscardAsync(this)) (DataContext as DSPRE.Editors.IEditorWithUnsavedChanges)?.DiscardChanges();
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
            => await DialogHelper.GuardAsync(() => { VM?.Save(); return System.Threading.Tasks.Task.CompletedTask; }, "The map wasn't saved.", ErrorTitle);
        private async void Import_Click(object sender, RoutedEventArgs e)
        {
            MapEditorViewModel vm = VM;
            if (vm == null) return;
            if (!await vm.MayChangeShownMapAsync()) return;
            (byte[,] collisions, byte[,] types) permissionsBefore = vm.PermissionsNow();
            bool imported;
            try { imported = await vm.ImportAsync(); }
            catch (Exception ex) { AppLogger.Error("Map import: " + ex.Message); return; }
            if (!imported || TopLevel.GetTopLevel(this) is not Window owner) return;
            if (vm.ReviewImport(permissionsBefore) is MapImportReviewViewModel review)
                await new MapImportReviewView(review).ShowDialog(owner);
        }
        private async void Export_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ExportAsync() ?? Task.CompletedTask, "The map wasn't exported.", ErrorTitle);
        private async void AddMap_Click(object sender, RoutedEventArgs e)
        {
            MapEditorViewModel vm = VM;
            if (vm == null || TopLevel.GetTopLevel(this) is not Window owner) return;
            if (await vm.StartNewMapAsync() is not GroundPickerViewModel picker) return;
            if (await new GroundPickerView(picker).ShowDialog<GroundPickerViewModel.Ground>(owner) is GroundPickerViewModel.Ground ground) vm.AddBlankMap(ground);
        }
        private async void RemMap_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.RemoveLastMapFileAsync() ?? Task.CompletedTask, "The map file wasn't removed.", ErrorTitle);
        private void AddBuilding_Click(object sender, RoutedEventArgs e) => VM?.AddBuilding();
        private void RemoveBuilding_Click(object sender, RoutedEventArgs e) => VM?.RemoveBuilding();
        private void DupBuilding_Click(object sender, RoutedEventArgs e) => VM?.DuplicateBuilding();
        private async void ImportBuildings_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ImportBuildingsAsync() ?? Task.CompletedTask, "The buildings weren't imported.", ErrorTitle);
        private async void ExportBuildings_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ExportBuildingsAsync() ?? Task.CompletedTask, "The buildings weren't exported.", ErrorTitle);

        private async void ExportNsbmd_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ExportNsbmdAsync() ?? Task.CompletedTask, "The map model wasn't exported.", ErrorTitle);
        private async void ExportTexturedNsbmd_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ExportTexturedNsbmdAsync() ?? Task.CompletedTask, "The textured map model wasn't exported.", ErrorTitle);
        private void ShowMapFile_Click(object sender, RoutedEventArgs e) => VM?.ShowMapFile();
        private void ClearLayer_Click(object sender, RoutedEventArgs e)
        {
            if (VM == null) return;
            VM.ClearPermissionLayer();
            ShowPermissions();
            PermGrid.InvalidateVisual(); CollisionThumb.InvalidateVisual(); TypeThumb.InvalidateVisual();
        }
        private async void Screenshot_Click(object sender, RoutedEventArgs e) =>
            await GlScreenshot.SaveAsync(GlView, TopLevel.GetTopLevel(this) as Window, "dspre_map",
                SaveNotice.Exported);
        private void ExportDae_Click(object sender, RoutedEventArgs e) => VM?.ExportDae();
        private async void TraceImage_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.LoadTraceImageAsync() ?? Task.CompletedTask, "The image wasn't loaded.", ErrorTitle);
        private void ClearTrace_Click(object sender, RoutedEventArgs e) => VM?.ClearTraceImage();
        private void ExportGlb_Click(object sender, RoutedEventArgs e) => VM?.ExportGlb();
        // A reloaded list drops its selection; the binding keeps the old value, so it is put back here.
        private void SmartList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is not ListBox list || list.SelectedIndex >= 0 || VM is not MapEditorViewModel vm || vm.SmartPick < 0) return;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (list.SelectedIndex < 0 && vm.SmartPick >= 0 && vm.SmartPick < list.ItemCount) list.SelectedIndex = vm.SmartPick;
            });
        }

        private void RemovePiece_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Control { DataContext: TilePieceRow row }) VM?.RemovePiece(row);
        }

        private void TurnStamp_Click(object sender, RoutedEventArgs e)
        {
            if (VM?.Tileset != null) VM.Tileset.Turn++;
        }

        private void TilesetFromMap_Click(object sender, RoutedEventArgs e) => VM?.TilesetFromMap();

        private void AddMapTiles_Click(object sender, RoutedEventArgs e)
        {
            VM?.AppendMapTiles(LibraryMap.SelectedIndex);
            MapLibraryButton.Flyout?.Hide();
        }

        private static readonly global::Avalonia.Platform.Storage.FilePickerFileType TilesetFiles = new("Tileset") { Patterns = new[] { "*.pdsts", "*.obj" } };

        private async void AppendTiles_Click(object sender, RoutedEventArgs e)
        {
            MapEditorViewModel vm = VM;
            if (vm == null || !vm.HasTileset || TopLevel.GetTopLevel(this) is not Window owner) return;
            await DialogHelper.GuardAsync(async () =>
            {
                if (await DialogHelper.OpenFileAsync(owner, "Append tiles", new[] { TilesetFiles }) is string path) vm.AppendTiles(path);
            }, "The tiles weren't added.", ErrorTitle);
        }

        private async void ExportTileset_Click(object sender, RoutedEventArgs e)
        {
            MapEditorViewModel vm = VM;
            if (vm == null || !vm.HasTileset || TopLevel.GetTopLevel(this) is not Window owner) return;
            await DialogHelper.GuardAsync(async () =>
            {
                global::Avalonia.Platform.Storage.FilePickerFileType model = new("Model") { Patterns = new[] { "*.obj" } };
                if (await DialogHelper.SaveFileAsync(owner, "Export tileset", new[] { model }, "tileset.obj") is string path) vm.Tileset.SaveTo(path);
            }, "The tileset wasn't exported.", ErrorTitle);
        }

        private async void ImportTileset_Click(object sender, RoutedEventArgs e)
        {
            MapEditorViewModel vm = VM;
            if (vm == null || TopLevel.GetTopLevel(this) is not Window owner) return;
            await DialogHelper.GuardAsync(async () =>
            {
                global::Avalonia.Platform.Storage.FilePickerFileType both = new("Tileset or PDSMS map") { Patterns = new[] { "*.pdsts", "*.pdsmap", "*.obj" } };
                if (await DialogHelper.OpenFileAsync(owner, "Import tileset", new[] { both, DialogHelper.AllFilter }) is string path) vm.ImportTileset(path);
            }, "The tileset wasn't imported.", ErrorTitle);
        }

        private async void BuildPdsmsMap_Click(object sender, RoutedEventArgs e)
        {
            MapEditorViewModel vm = VM;
            if (vm == null || TopLevel.GetTopLevel(this) is not Window owner) return;
            if (await vm.BuildPdsmsMapAsync(() => VM == vm) is MapImportReviewViewModel review)
                await new MapImportReviewView(review).ShowDialog(owner);
        }

        private async void ImportTerrain_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ImportTerrainAsync() ?? Task.CompletedTask, "The walking heights weren't imported.", ErrorTitle);
        private async void ExportTerrain_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ExportTerrainAsync() ?? Task.CompletedTask, "The walking heights weren't exported.", ErrorTitle);
        private async void ImportSound_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ImportSoundAsync() ?? Task.CompletedTask, "The sound data wasn't imported.", ErrorTitle);
        private async void ExportSound_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ExportSoundAsync() ?? Task.CompletedTask, "The sound data wasn't exported.", ErrorTitle);
        private void BlankSound_Click(object sender, RoutedEventArgs e) => VM?.BlankSound();
        private async void ImportPerms_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ImportPermissionsAsync() ?? Task.CompletedTask, "The permissions weren't imported.", ErrorTitle);
        private async void ExportPerms_Click(object sender, RoutedEventArgs e) => await DialogHelper.GuardAsync(() => VM?.ExportPermissionsAsync() ?? Task.CompletedTask, "The permissions weren't exported.", ErrorTitle);

        private const string ErrorTitle = "Map editor";
    }
}
