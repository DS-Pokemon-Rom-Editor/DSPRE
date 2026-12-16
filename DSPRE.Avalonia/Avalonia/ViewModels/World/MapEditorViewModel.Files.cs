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
        public void Save()
        {
            List<(int index, MapFile map)> maps = IsHeaderView
                ? _headerCells.Where(c => c.Dirty).Select(c => (c.MapIndex, c.Map)).ToList()
                : _map == null || _selectedMapIndex < 0 ? new List<(int index, MapFile map)>() : new List<(int index, MapFile map)> { (_selectedMapIndex, _map) };
            if (!IsHeaderView && maps.Count == 0) return;
            // A map over the size limits blacks out the maps around it, so nothing is written.
            foreach ((int index, MapFile map) in maps)
                if (MapFile.TooBigForTheGame(map.MapModelData?.Length ?? 0, map.Bdhc?.Length ?? 0) is string tooBig)
                {
                    StatusText = $"Map {index} is too big, so nothing was saved.";
                    _ = DialogHelper.ShowErrorAsync($"Map {index}: {tooBig}\n\nNothing was saved.", "Map too big");
                    return;
                }
            foreach ((int index, MapFile map) in maps) _archive.Put(index, map.ToByteArray());
            bool copied = _copies.Count > 0;
            StageCopies();
            StagePendingEvents();
            bool areaSaved = _areaDirty;
            SaveStaged();
            SaveHeaders();
            foreach ((int index, MapFile map) in maps) KeptPlatesFile.Save(index, map.KeptPlates);
            foreach (HeaderMapCell cell in _headerCells) cell.Dirty = false;
            SetClean();
            if (copied) ResetUndo();
            SaveNotice.Saved(UnsavedChangesDescription);
            StatusText = !IsHeaderView ? $"Saved map {_selectedMapIndex}."
                : maps.Count > 0 || areaSaved ? $"Saved {Plural.Of(maps.Count, "map")}{(areaSaved ? " and the area" : "")} for header {_headerId}." : "Nothing to save.";
            if (copied) StatusText = $"Saved header {_headerId}'s map copies and cleared undo.";
            if (TexturesTooBig) StatusText = "Saved, but the textures are more than the field holds.";
        }

        /// <summary>Brings in a map file or a model file. True when something came in.</summary>
        public async Task<bool> ImportAsync()
        {
            if (_selectedMapIndex < 0 || _map == null) return false;
            FilePickerFileType bothFiles = new FilePickerFileType("Map or model") { Patterns = new[] { "*.bin", "*.nsbmd" } };
            FilePickerFileType mapFiles = new FilePickerFileType("Map file") { Patterns = new[] { "*.bin" } };
            FilePickerFileType modelFiles = new FilePickerFileType("Map model") { Patterns = new[] { "*.nsbmd" } };
            FilePickerFileType allFiles = new FilePickerFileType("All files") { Patterns = new[] { "*" } };
            string path = await DialogHelper.OpenFileAsync(_owner, "Import map or model", new[] { bothFiles, mapFiles, modelFiles, allFiles });
            if (path == null) return false;
            byte[] data;
            try { data = DSUtils.ReadFromFile(path); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                await DialogHelper.ShowErrorAsync($"Couldn't import:\n{ex.Message}", "Map editor");
                return false;
            }

            // The file's contents decide, so a renamed file or one with no extension still comes in.
            if (MapFile.ReadImport(data, GameFamily, out MapFile read, out byte[] model, out bool converted) is string whynot)
            {
                await DialogHelper.ShowErrorAsync(whynot, "Map editor");
                return false;
            }
            bool wholeMap = read != null;
            string done = null;
            // Filling the loaded map, not swapping it for a new one, keeps the import on the undo history.
            if (wholeMap)
            {
                _map.TakeContentsOf(read, GameFamily);
                SaveNotice.Imported($"map {_selectedMapIndex}", path);
                if (converted) done = "Converted from the other game's layout.";
            }
            else
            {
                _map.LoadMapModel(model, showMessages: false);
                SaveNotice.Imported($"the model of map {_selectedMapIndex}", path);
            }
            BuildPreview();
            RefreshBuildings();
            MarkDirty();
            OnPropertyChanged(nameof(Collisions));
            OnPropertyChanged(nameof(Types));
            MapLoaded?.Invoke(this, EventArgs.Empty);
            string missing = MapImportCheck.Note(_map, MapTilesetIndex, MapPack(MapTilesetIndex));
            StatusText = string.Join(" ", new[] { done, missing }.Where(t => t != null));
            return true;
        }

        public async Task ExportAsync()
        {
            if (_map == null) return;
            FilePickerFileType filter = new FilePickerFileType("Map file") { Patterns = new[] { "*.bin" } };
            string path = await DialogHelper.SaveFileAsync(_owner, "Export map .bin", new[] { filter }, $"map_{_selectedMapIndex:D4}.bin");
            if (path == null) return;
            try
            {
                PlainFiles.WriteBytes(path, _map.ToByteArray());
                SaveNotice.Exported(path);
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ExportAsync", ex))
            {
                await DialogHelper.ShowErrorAsync($"Couldn't export:\n{ex.Message}", "Map editor");
            }
        }

        // Settled before adding: a Discard afterwards would drop the new file with the edits.
        public async Task<GroundPickerViewModel> StartNewMapAsync()
        {
            if (!await MayAddMapAsync()) return null;
            if (!Gating.Gates.Shows("Beta.MapPainting")) { AddMapFile(); return null; }
            DialogHelper.MsgResult start = await DialogHelper.AskThreeWayAsync("Start the new map blank, or as a copy of map 0?", "Add map",
                                                                                "Blank map…", "Copy of map 0", owner: _owner as global::Avalonia.Controls.Window);
            if (start == DialogHelper.MsgResult.No) AddMapFile();
            if (start != DialogHelper.MsgResult.Yes) return null;
            GroundPickerViewModel picker = await GroundChoicesAsync();
            if (picker == null) StatusText = $"Map textures {_mapTilesetIndex} can't be read.";
            return picker;
        }

        private async Task<bool> MayAddMapAsync()
        {
            if (!_dirty) return true;
            if (!await RecordSwitchGuard.ConfirmLeaveAsync(this, _owner, "map")) return false;
            SetClean();
            return true;
        }

        public void AddMapFile()
        {
            try
            {
                int newId = _archive.Add(new MapFile(new MemoryStream(_archive.Read(0)), GameFamily, discardMoveperms: true).ToByteArray());
                _platesToClear.Add(newId);   // a removed map's plates must not land on the new one
                MapNames.Add("Map " + newId);
                SelectedMapIndex = newId;
                OnPropertyChanged(nameof(HasUnsavedChanges));
                StatusText = $"Added map file {newId}.";
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.AddMapFile", ex)) { _ = DialogHelper.ShowErrorAsync($"Couldn't add map file:\n{ex.Message}", "Map editor"); }
        }

        public async Task<GroundPickerViewModel> GroundChoicesAsync()
        {
            byte[] pack = MapPack(_mapTilesetIndex);
            Tex0Block block = pack == null ? null : Tex0Block.ReadBtx0(pack, out _);
            if (block == null) return null;
            NsbmdFile shown = _map?.MapModelData == null ? null : NsbmdFile.Read(_map.MapModelData, out _);
            MapPaint paint = _map == null ? null : PainterFor(_map);
            string usual = paint == null ? null : paint.PicturesByTile().Cast<HashSet<string>>().SelectMany(p => p)
                .Where(p => !MapPaint.IsTreePicture(p) && !MapPaint.IsTreeFloor(p)).GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            // Its own copy: the shared one fills caches on the UI thread while this decodes in the background.
            PackPictures pictures = new PackPictures(pack);
            List<string> palettes = block.Palettes.Select(p => p.Name).ToList();
            List<(GroundPickerViewModel.Ground ground, byte[] rgba, int w, int h)> found = new List<(GroundPickerViewModel.Ground ground, byte[] rgba, int w, int h)>();
            await BusyOverlay.RunAsync("Reading the map textures…", null, () => found = GroundsIn(block, shown, palettes, pictures),
                                       _owner as global::Avalonia.Controls.Window);
            foreach ((GroundPickerViewModel.Ground ground, byte[] rgba, int w, int h) in found)
                ground.Picture = rgba == null ? null : ImageConverter.FromRgba(rgba, w, h);
            return new GroundPickerViewModel($"Ground for a blank map · map textures {_mapTilesetIndex}", found.Select(f => f.ground), usual);
        }

        private static List<(GroundPickerViewModel.Ground ground, byte[] rgba, int w, int h)> GroundsIn(Tex0Block block, NsbmdFile shown,
            List<string> palettes, PackPictures pictures)
        {
            List<(GroundPickerViewModel.Ground ground, byte[] rgba, int w, int h)> grounds = new List<(GroundPickerViewModel.Ground ground, byte[] rgba, int w, int h)>();
            foreach (Tex0Block.Texture t in block.Textures.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                int material = shown == null ? -1 : Enumerable.Range(0, shown.MaterialCount).FirstOrDefault(m => shown.Pictures.Any(n => n.Name == t.Name && n.Materials.Contains(m)), -1);
                string palette = t.Format == (int)DsTexture.Kind.StraightColour ? null
                    : material >= 0 && shown.Colours.FirstOrDefault(c => c.Materials.Contains(material)) is NsbmdFile.Named drawn ? drawn.Name
                    : MapPictureNames.PaletteGuesses(t.Name, GameFamily).FirstOrDefault(palettes.Contains) ?? palettes.FirstOrDefault();
                pictures.Get(t.Name, palette ?? "", out byte[] rgba, out int w, out int h);
                grounds.Add((new GroundPickerViewModel.Ground
                {
                    Name = t.Name, Palette = palette, Size = $"{t.Name}  ·  {t.Width} × {t.Height}",
                    Look = material >= 0 ? MaterialLook.FromRecord(shown.MaterialRecord(material)) : null,
                }, rgba, w, h));
            }
            return grounds;
        }

        // Built on map 0 so the file layout matches the game family.
        public void AddBlankMap(GroundPickerViewModel.Ground ground)
        {
            if (ground == null) return;
            try
            {
                MapFile map = new MapFile(new MemoryStream(_archive.Read(0)), GameFamily, discardMoveperms: true);
                if (BlankMap.Lay(map, ground.Name, ground.Palette, ground.Look) is string whynot) { StatusText = "Couldn't add a blank map: " + whynot; return; }
                int area = _area != null ? _areaId : (int)_previewArea;
                int newId = _archive.Add(map.ToByteArray());
                _platesToClear.Add(newId);
                _previewAreas[newId] = area;
                MapNames.Add("Map " + newId);
                SelectedMapIndex = newId;
                OnPropertyChanged(nameof(HasUnsavedChanges));
                StatusText = $"Added blank map {newId} with {ground.Name} ground.";
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.AddBlankMap", ex)) { _ = DialogHelper.ShowErrorAsync($"Couldn't add a blank map:\n{ex.Message}", "Map editor"); }
        }

        public async Task RemoveLastMapFileAsync()
        {
            if (MapNames.Count == 0) return;
            int last = MapNames.Count - 1;
            if (!await DialogHelper.AskYesNoAsync($"Delete the last map file ({last})?", "Delete map file?")) return;
            try
            {
                // The edits belong to the file being deleted.
                if (_selectedMapIndex == last) { SetClean(); SelectedMapIndex = last - 1; }
                _archive.RemoveLast();
                _platesToClear.Add(last);
                MapNames.RemoveAt(last);
                DropUndoPast();
                OnPropertyChanged(nameof(HasUnsavedChanges));
                StatusText = $"Removed map file {last}.";
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.RemoveLastMapFileAsync", ex)) { _ = DialogHelper.ShowErrorAsync($"Couldn't remove map file:\n{ex.Message}", "Map editor"); }
        }

        private byte[] MapTextureData()
        {
            if (_mapTilesetIndex < 0) return null;
            return MapPack(_mapTilesetIndex);
        }
        private string ModelName() => $"map_{_selectedMapIndex:D4}";

        public async Task ExportNsbmdAsync()
        {
            if (_map == null) return;
            FilePickerFileType filter = new FilePickerFileType("Model (.nsbmd)") { Patterns = new[] { "*.nsbmd" } };
            string path = await DialogHelper.SaveFileAsync(_owner, "Export map model", new[] { filter }, ModelName() + ".nsbmd");
            if (path == null) return;
            try { PlainFiles.WriteBytes(path, _map.MapModelData); SaveNotice.Exported(path); }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ExportNsbmdAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't export:\n{ex.Message}", "Map editor"); }
        }
        /// <summary>Exports the model with the map texture pack built in.</summary>
        public async Task ExportTexturedNsbmdAsync()
        {
            if (_map?.MapModelData == null) return;
            byte[] pack = MapPack(MapTilesetIndex);
            if (pack == null) { await DialogHelper.ShowErrorAsync($"Map textures {MapTilesetIndex} couldn't be found.", "Map editor"); return; }
            FilePickerFileType filter = new FilePickerFileType("Model (.nsbmd)") { Patterns = new[] { "*.nsbmd" } };
            string path = await DialogHelper.SaveFileAsync(_owner, "Export textured map model", new[] { filter }, ModelName() + "_textured.nsbmd");
            if (path == null) return;
            try
            {
                PlainFiles.WriteBytes(path, NSBUtils.BuildNSBMDwithTextures(_map.MapModelData, pack));
                SaveNotice.Exported(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                await DialogHelper.ShowErrorAsync($"Couldn't export:\n{ex.Message}", "Map editor");
            }
        }

        /// <summary>Shows the saved map file in the file manager; unsaved changes aren't in it.</summary>
        public void ShowMapFile()
        {
            if (_selectedMapIndex < 0) return;
            SystemShell.RevealInFileManager(ArchiveMembers.PathOf(DirNames.Maps, _selectedMapIndex));
            if (HasUnsavedChanges) StatusText = "The file holds the map as last saved.";
        }

        /// <summary>Clears the layer shown. HGSS walking and footsteps clear only their part.</summary>
        public void ClearPermissionLayer()
        {
            if (!MayEditPermissions()) return;
            byte[,] layer = PermissionShowsType ? Types : Collisions;
            if (layer == null) return;
            if (!PermissionShowsType && HasFootsteps)
                for (int r = 0; r < layer.GetLength(0); r++)
                    for (int c = 0; c < layer.GetLength(1); c++)
                        layer[r, c] = PermissionShowsFootsteps ? TilePermissions.WithCollision(layer[r, c], null, 0) : TilePermissions.WithCollision(layer[r, c], false, -1);
            else Array.Clear(layer, 0, layer.Length);
            MarkPermissionsEdited();
            StatusText = PermissionShowsType ? "Cleared the type layer." : PermissionShowsFootsteps ? "Cleared the footstep sounds." : "Cleared the walking layer.";
        }

        public void ExportDae() => ExportModel(glb: false);
        public void ExportGlb() => ExportModel(glb: true);

        private void ExportModel(bool glb)
        {
            if (_map == null) return;
            try
            {
                string folder = ModelUtils.ExportModel(ModelName(), _map.MapModelData, MapTextureData(), glb);
                if (folder != null) SaveNotice.Exported(folder);
            }
            catch (Exception ex) { AppLogger.Error((glb ? "GLB" : "DAE") + " export: " + ex.Message); }
        }

        public async Task ImportTerrainAsync()
        {
            if (_map == null) return;
            string path = await DialogHelper.OpenFileAsync(_owner, "Import walking heights", new[] { new FilePickerFileType("Walking heights (.bdhc)") { Patterns = new[] { "*.bdhc", "*.bin", "*.*" } } });
            if (path == null) return;
            // Kept plates belong to the terrain being replaced.
            try { _map.ImportTerrain(DSUtils.ReadFromFile(path)); _map.KeptPlates.Clear(); MarkDirty(); SaveNotice.Imported($"the walking heights of map {_selectedMapIndex}", path); }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ImportTerrainAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't import:\n{ex.Message}", "Map editor"); }
        }
        public async Task ExportTerrainAsync()
        {
            if (_map == null) return;
            string path = await DialogHelper.SaveFileAsync(_owner, "Export walking heights", new[] { new FilePickerFileType("Walking heights (.bdhc)") { Patterns = new[] { "*.bdhc" } } }, ModelName() + ".bdhc");
            if (path == null) return;
            try { PlainFiles.WriteBytes(path, _map.Bdhc); SaveNotice.Exported(path); }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ExportTerrainAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't export:\n{ex.Message}", "Map editor"); }
        }

        public async Task ImportSoundAsync()
        {
            if (_map == null) return;
            string path = await DialogHelper.OpenFileAsync(_owner, "Import sound plates", new[] { new FilePickerFileType("Sound plates (.bgs)") { Patterns = new[] { "*.bgs", "*.bin", "*.*" } } });
            if (path == null) return;
            try { _map.ImportSoundPlates(DSUtils.ReadFromFile(path)); MarkDirty(); SaveNotice.Imported($"the sound plates of map {_selectedMapIndex}", path); }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ImportSoundAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't import:\n{ex.Message}", "Map editor"); }
        }
        public async Task ExportSoundAsync()
        {
            if (_map == null) return;
            string path = await DialogHelper.SaveFileAsync(_owner, "Export sound plates", new[] { new FilePickerFileType("Sound plates (.bgs)") { Patterns = new[] { "*.bgs" } } }, ModelName() + ".bgs");
            if (path == null) return;
            try { PlainFiles.WriteBytes(path, _map.Bgs); SaveNotice.Exported(path); }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ExportSoundAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't export:\n{ex.Message}", "Map editor"); }
        }
        public void BlankSound() { if (_map != null) { _map.Bgs = MapFile.BlankBGS; MarkDirty(); StatusText = "Blanked the sound plates."; } }

        public async Task ImportPermissionsAsync()
        {
            if (_map == null) return;
            string path = await DialogHelper.OpenFileAsync(_owner, "Import permissions", new[] { new FilePickerFileType("Permissions") { Patterns = new[] { "*.mp", "*.bin", "*.*" } } });
            if (path == null) return;
            try
            {
                _map.ImportPermissions(DSUtils.ReadFromFile(path));
                MarkDirty();
                OnPropertyChanged(nameof(Collisions)); OnPropertyChanged(nameof(Types));
                RebuildOverlay();
                MapLoaded?.Invoke(this, EventArgs.Empty);
                SaveNotice.Imported($"the permissions of map {_selectedMapIndex}", path);
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ImportPermissionsAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't import:\n{ex.Message}", "Map editor"); }
        }
        public async Task ExportPermissionsAsync()
        {
            if (_map == null) return;
            string path = await DialogHelper.SaveFileAsync(_owner, "Export permissions", new[] { new FilePickerFileType("Permissions") { Patterns = new[] { "*.mp" } } }, ModelName() + ".mp");
            if (path == null) return;
            try { PlainFiles.WriteBytes(path, _map.CollisionsToByteArray()); SaveNotice.Exported(path); }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ExportPermissionsAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't export:\n{ex.Message}", "Map editor"); }
        }

        public async Task ImportBuildingsAsync()
        {
            if (_map == null) return;
            string path = await DialogHelper.OpenFileAsync(_owner, "Import buildings", new[] { new FilePickerFileType("Buildings") { Patterns = new[] { "*.bld", "*.bin", "*.*" } } });
            if (path == null) return;
            try
            {
                _map.ImportBuildings(DSUtils.ReadFromFile(path));
                RefreshBuildings(); RebuildPreview(); MarkDirty();
                SaveNotice.Imported($"the buildings of map {_selectedMapIndex}", path);
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ImportBuildingsAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't import:\n{ex.Message}", "Map editor"); }
        }
        public async Task ExportBuildingsAsync()
        {
            if (_map == null) return;
            string path = await DialogHelper.SaveFileAsync(_owner, "Export buildings", new[] { new FilePickerFileType("Buildings") { Patterns = new[] { "*.bld" } } }, ModelName() + ".bld");
            if (path == null) return;
            try { PlainFiles.WriteBytes(path, _map.BuildingsToByteArray()); SaveNotice.Exported(path); }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.ExportBuildingsAsync", ex)) { await DialogHelper.ShowErrorAsync($"Couldn't export:\n{ex.Message}", "Map editor"); }
        }
        public void DuplicateBuilding()
        {
            (MapFile map, int cellX, int cellY, Building building)? resolved = ResolveSelectedBuilding();
            if (resolved == null) return;
            (MapFile map, int _, int _, Building building) = resolved.Value;
            map.Buildings.Add(new Building(building));
            if (IsHeaderView)
            {
                (int ci, int _) = _headerBuildingIndex[_selectedBuildingIndex];
                _headerCells[ci].Dirty = true;
                RefreshBuildings(); MarkDirty();
                SelectedBuildingIndex = _headerBuildingIndex.FindLastIndex(t => t.CellIndex == ci);
                RebuildPreview();
                return;
            }
            RefreshBuildings(); MarkDirty();
            SelectedBuildingIndex = _map.Buildings.Count - 1;
            RebuildPreview();
        }

    }
}
