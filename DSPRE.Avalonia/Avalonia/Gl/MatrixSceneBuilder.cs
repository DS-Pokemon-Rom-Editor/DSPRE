using DSPRE.ROMFiles;
using LibNDSFormats.NSBMD;
using LibNDSFormats.NSBTX;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.Gl
{
    /// <summary>
    /// Stitches a matrix's maps, with their textures and buildings, into one model for the Event and Map editors. Each cell's
    /// textures come from its header, or from a given map to area lookup.
    /// </summary>
    public static class MatrixSceneBuilder
    {
        /// <summary>Unpacks every archive a matrix scene reads. A fresh extract has none of them unpacked.</summary>
        public static void EnsureUnpacked()
        {
            List<DirNames> dirs = new List<DirNames> {
                DirNames.Matrices, DirNames.Maps, DirNames.AreaData, DirNames.MapTextures,
                DirNames.ExteriorBuildingModels, DirNames.BuildingTextures, DirNames.DynamicHeaders };
            if (RomInfo.GameFamily == GameFamilies.HGSS) dirs.Add(DirNames.InteriorBuildingModels);
            DSUtils.TryUnpackNarcs(dirs);
        }

        /// <summary>
        /// Builds the stitched matrix scene. <paramref name="areaForMap"/> resolves a map index
        /// to its area-data id (used when the matrix has no per-cell header section); when it is
        /// null or returns no value, <paramref name="fallbackAreaId"/> is used.
        /// <paramref name="includeCells"/>, when supplied, limits the build to those matrix cells
        /// (e.g. only the cells an event file's events occupy) instead of the whole matrix.
        /// <paramref name="extrasForCell"/>, when supplied, adds models standing on a cell's map (cell x, cell y,
        /// the map, its altitude), placed the way buildings are.
        /// </summary>
        public static NsbmdRenderModel Build(GameMatrix matrix, byte fallbackAreaId,
            GameFamilies gameFamily, Func<int, byte?> areaForMap = null,
            ISet<(int x, int y)> includeCells = null,
            Func<int, int, MapFile, float, IEnumerable<PlacedBuilding>> extrasForCell = null, bool polygons = false)
        {
            if (matrix == null) return null;
            List<NsbmdGeometry.MatrixCellGeometry> cells = new List<NsbmdGeometry.MatrixCellGeometry>();
            string mapTexDir = GameDirs[DirNames.MapTextures].unpackedDir;
            string extBldDir = GameDirs[DirNames.ExteriorBuildingModels].unpackedDir;
            string intBldDir = GameDirs.ContainsKey(DirNames.InteriorBuildingModels) ? GameDirs[DirNames.InteriorBuildingModels].unpackedDir : null;
            string bldTexDir = GameDirs[DirNames.BuildingTextures].unpackedDir;
            Dictionary<byte, AreaData> areaCache = new Dictionary<byte, AreaData>();

            for (int y = 0; y < matrix.Height; y++)
                for (int x = 0; x < matrix.Width; x++)
                {
                    if (includeCells != null && !includeCells.Contains((x, y))) continue;
                    int mapIndex = matrix.Maps[y, x];
                    if (mapIndex == GameMatrix.EMPTY) continue;

                    try
                    {
                        byte areaId = ResolveAreaId(matrix, x, y, fallbackAreaId, mapIndex, areaForMap);
                        float altitudeY = matrix.HasHeightsSection ? matrix.Altitudes[y, x] * (NsbmdGeometry.TileSize / 2f) : 0f;
                        MapFile map = new MapFile(mapIndex, gameFamily, discardMoveperms: true);
                        NsbmdGeometry.MatrixCellGeometry geo = BuildCellGeometry(map, areaId, gameFamily, x, y, altitudeY,
                            mapTexDir, extBldDir, intBldDir, bldTexDir, areaCache);
                        if (geo != null && extrasForCell?.Invoke(x, y, map, altitudeY) is IEnumerable<PlacedBuilding> extra)
                        {
                            List<PlacedBuilding> all = new List<PlacedBuilding>(geo.Buildings ?? (IReadOnlyList<PlacedBuilding>)Array.Empty<PlacedBuilding>());
                            all.AddRange(extra);
                            geo.Buildings = all;
                        }
                        if (geo != null) cells.Add(geo);
                    }
                    catch (Exception ex) { AppLogger.Error($"Matrix cell ({x},{y}) map {mapIndex} failed: {ex.Message}"); }
                }

            return cells.Count > 0 ? NsbmdGeometry.BuildMatrixScene(cells, polygons) : null;
        }

        /// <summary>
        /// Like <see cref="Build"/>, but uses maps already in memory, so unsaved edits show.
        /// </summary>
        public static NsbmdRenderModel BuildFromLoaded(
            GameFamilies gameFamily,
            IEnumerable<(int cellX, int cellY, MapFile map, byte areaId, float altitudeY)> loadedCells,
            IEnumerable<(int cellX, int cellY, PlacedBuilding placed)> extras = null,
            Func<byte, AreaData> areaOf = null, Func<int, byte[]> mapPack = null, bool polygons = false)
            => BuildFromPlaced(gameFamily,
                loadedCells.Select(c => (c.cellX, c.cellY, c.map, c.areaId, c.altitudeY, 0f, 0f)), extras, areaOf, mapPack, polygons);

        public static NsbmdRenderModel BuildFromPlaced(
            GameFamilies gameFamily,
            IEnumerable<(int cellX, int cellY, MapFile map, byte areaId, float altitudeY, float shiftX, float shiftZ)> loadedCells,
            IEnumerable<(int cellX, int cellY, PlacedBuilding placed)> extras = null,
            Func<byte, AreaData> areaOf = null, Func<int, byte[]> mapPack = null, bool polygons = false)
        {
            List<NsbmdGeometry.MatrixCellGeometry> cells = new List<NsbmdGeometry.MatrixCellGeometry>();
            string mapTexDir = GameDirs[DirNames.MapTextures].unpackedDir;
            string extBldDir = GameDirs[DirNames.ExteriorBuildingModels].unpackedDir;
            string intBldDir = GameDirs.ContainsKey(DirNames.InteriorBuildingModels) ? GameDirs[DirNames.InteriorBuildingModels].unpackedDir : null;
            string bldTexDir = GameDirs[DirNames.BuildingTextures].unpackedDir;
            Dictionary<byte, AreaData> areaCache = new Dictionary<byte, AreaData>();

            foreach ((int cellX, int cellY, MapFile map, byte areaId, float altitudeY, float shiftX, float shiftZ) in loadedCells)
            {
                try
                {
                    if (areaOf?.Invoke(areaId) is AreaData drafted) areaCache[areaId] = drafted;
                    NsbmdGeometry.MatrixCellGeometry geo = BuildCellGeometry(map, areaId, gameFamily, cellX, cellY, altitudeY,
                        mapTexDir, extBldDir, intBldDir, bldTexDir, areaCache, mapPack);
                    if (geo != null) { geo.ShiftX = shiftX; geo.ShiftZ = shiftZ; cells.Add(geo); }
                }
                catch (Exception ex) { AppLogger.Error($"Loaded cell ({cellX},{cellY}) failed: {ex.Message}"); }
            }

            if (extras != null)
                foreach (NsbmdGeometry.MatrixCellGeometry cell in cells)
                {
                    List<PlacedBuilding> standing = extras.Where(e => e.cellX == cell.CellX && e.cellY == cell.CellY)
                                         .Select(e => e.placed).ToList();
                    if (standing.Count == 0) continue;

                    List<PlacedBuilding> all = new List<PlacedBuilding>(cell.Buildings ?? (IReadOnlyList<PlacedBuilding>)Array.Empty<PlacedBuilding>());
                    all.AddRange(standing);
                    cell.Buildings = all;
                }

            return cells.Count > 0 ? NsbmdGeometry.BuildMatrixScene(cells, polygons) : null;
        }

        /// <summary>Binds one loaded map's textures and buildings in place and packs it as a cell, so a map kept for editing
        /// stays textured.</summary>
        private static NsbmdGeometry.MatrixCellGeometry BuildCellGeometry(MapFile map, byte areaId,
            GameFamilies gameFamily, int cellX, int cellY, float altitudeY,
            string mapTexDir, string extBldDir, string intBldDir, string bldTexDir,
            Dictionary<byte, AreaData> areaCache, Func<int, byte[]> mapPack = null)
        {
            if (!areaCache.TryGetValue(areaId, out AreaData area)) { area = new AreaData(areaId); areaCache[areaId] = area; }

            bool interior = area.BuildingModels == DirNames.InteriorBuildingModels;
            string bldDir = interior && intBldDir != null ? intBldDir : extBldDir;

            BdhcFile.TryParse(map.Bdhc, out BdhcFile bdhc);

            if (map.MapModel?.Models != null && map.MapModel.Models.Length > 0)
                BindNsbtx(map.MapModel, mapPack != null ? mapPack(area.MapTileset) : ArchiveMembers.ReadOrNull(Path.Combine(mapTexDir, area.MapTileset.ToString("D4"))));
            Dictionary<int, (Dictionary<string, NsbmdTextureData> Frames, List<(string Swap, int Frames)> Sequence)> mapAnimations = FieldAnimationFrames(map.MapModel);

            List<PlacedBuilding> buildings = new List<PlacedBuilding>();
            Dictionary<int, Dictionary<string, NsbmdTextureData>> swappable = new Dictionary<int, Dictionary<string, NsbmdTextureData>>();
            string btexPath = Path.Combine(bldTexDir, area.BuildingsTileset.ToString("D4"));
            byte[] bldTex = System.IO.File.Exists(btexPath) ? System.IO.File.ReadAllBytes(btexPath) : null;

            if (map.Buildings != null)
                foreach (Building b in map.Buildings)
                {
                    if (b.NSBMDFile == null)
                    {
                        string mp = Path.Combine(bldDir, b.ModelID.ToString("D4"));
                        if (!System.IO.File.Exists(mp)) continue;
                        using FileStream fs = new FileStream(mp, FileMode.Open, FileAccess.Read);
                        b.NSBMDFile = NSBMDLoader.LoadNSBMD(fs);
                    }
                    if (b.NSBMDFile?.Models == null || b.NSBMDFile.Models.Length == 0) continue;
                    if (bldTex != null)
                    {
                        try
                        {
                            b.NSBMDFile.Materials = NSBTXLoader.LoadNsbtx(new MemoryStream(bldTex), out b.NSBMDFile.Textures, out b.NSBMDFile.Palettes);
                            b.NSBMDFile.MatchTextures();
                        }
                        catch { /* pack mismatch, leave untextured */ }
                    }
                    buildings.Add(new PlacedBuilding
                    {
                        Model = b.NSBMDFile.Models[0],
                        Transform = MapGeometry.BuildingTransform(b),
                        ModelId = (int)b.ModelID,
                        TileX = cellX * MapFile.MapSize + b.XPosition,
                        TileZ = cellY * MapFile.MapSize + b.ZPosition,
                        Source = b,
                    });
                    CollectSwappableTextures(b.NSBMDFile, (int)b.ModelID, interior, swappable);
                }

            return new NsbmdGeometry.MatrixCellGeometry
            {
                Map = map.MapModel?.Models?.Length > 0 ? map.MapModel.Models[0] : null,
                Buildings = buildings,
                SwappableTextures = swappable,
                MapAnimations = mapAnimations,
                GroundScroll = GroundAnimationSet.ForArea(area),
                CellX = cellX,
                CellY = cellY,
                Bdhc = bdhc,
                AltitudeY = altitudeY,
            };
        }

        private static readonly PerLoad<FieldTextureAnimations> Animations = new(FieldTextureAnimations.Load);

        /// <summary>The field animation list, reread on every load.</summary>
        public static FieldTextureAnimations FieldAnimations(bool reload = false)
        {
            if (!FieldTextureAnimations.Available) return null;
            if (reload) Animations.Forget();
            return Animations.Value;
        }

        /// <summary>Decodes every frame of each animated map texture with that texture's own palette, as the game only copies texels.</summary>
        public static Dictionary<int, (Dictionary<string, NsbmdTextureData> Frames, List<(string Swap, int Frames)> Sequence)> FieldAnimationFrames(NSBMD container)
        {
            NSBMDModel model = container?.Models?.Length > 0 ? container.Models[0] : null;
            FieldTextureAnimations list = model == null ? null : FieldAnimations();
            if (list == null || list.Entries.Count == 0) return null;

            Dictionary<int, (Dictionary<string, NsbmdTextureData> Frames, List<(string Swap, int Frames)> Sequence)> found = new Dictionary<int, (Dictionary<string, NsbmdTextureData> Frames, List<(string Swap, int Frames)> Sequence)>();
            Dictionary<string, List<NSBMDTexture>> packs = new Dictionary<string, List<NSBMDTexture>>();
            for (int k = 0; k < model.Materials.Count; k++)
            {
                NSBMDMaterial mat = model.Materials[k];
                FieldTextureAnimations.Entry entry = list.For(mat.Texname);
                if (entry?.FramePack == null || entry.Frames.Count == 0 || mat.Texdata == null) continue;
                try
                {
                    if (!packs.TryGetValue(entry.Name, out List<NSBMDTexture> frames))
                    {
                        NSBTXLoader.LoadNsbtx(new MemoryStream(entry.FramePack), out frames, out _);
                        packs[entry.Name] = frames;
                    }
                    Dictionary<string, NsbmdTextureData> decoded = new Dictionary<string, NsbmdTextureData>();
                    List<(string, int)> sequence = new List<(string, int)>();
                    foreach ((byte frame, byte duration) in entry.Frames)
                    {
                        if (frames == null || frame >= frames.Count) continue;
                        string swap = "anim" + frame;
                        if (!decoded.ContainsKey(swap))
                        {
                            NSBMDMaterial stand_in = mat.Clone();
                            stand_in.Texdata = frames[frame].Texdata;
                            stand_in.Texoffset = frames[frame].Texoffset;
                            stand_in.Texsize = frames[frame].Texsize;
                            stand_in.Spdata = frames[frame].Spdata;
                            NsbmdTextureData data = NsbmdTextureDecoder.Decode(stand_in);
                            if (data == null) continue;
                            decoded[swap] = data;
                        }
                        sequence.Add((swap, Math.Max(1, (int)duration)));
                    }
                    if (sequence.Count > 0) found[k] = (decoded, sequence);
                }
                catch (Exception ex) { AppLogger.Error($"Field animation {entry.Name} failed: {ex.Message}"); }
            }
            return found.Count > 0 ? found : null;
        }

        private static byte ResolveAreaId(GameMatrix matrix, int x, int y, byte fallbackAreaId,
            int mapIndex, Func<int, byte?> areaForMap)
        {
            if (matrix.HasHeadersSection)
            {
                try
                {
                    ushort headerId = matrix.Headers[y, x];
                    if (headerId == MapHeader.Everywhere) headerId = NearestPlace(matrix, x, y) ?? headerId;
                    MapHeader h = MapHeader.GetMapHeader(headerId);
                    if (h != null) return h.AreaDataID;
                }
                catch { /* fall through */ }
            }
            if (areaForMap != null)
            {
                byte? a = areaForMap(mapIndex);
                if (a.HasValue) return a.Value;
            }
            return fallbackAreaId;
        }

        // In game a filler map takes the area of the player's header, so use the nearest header.
        private static ushort? NearestPlace(GameMatrix matrix, int x, int y)
        {
            ushort? best = null;
            int bestDistance = int.MaxValue;
            for (int cy = 0; cy < matrix.Height; cy++)
                for (int cx = 0; cx < matrix.Width; cx++)
                {
                    ushort header = matrix.Headers[cy, cx];
                    if (header == MapHeader.Everywhere || matrix.Maps[cy, cx] == GameMatrix.EMPTY) continue;
                    int distance = (cx - x) * (cx - x) + (cy - y) * (cy - y);
                    if (distance < bestDistance) { bestDistance = distance; best = header; }
                }
            return best;
        }

        private static void BindNsbtx(NSBMD container, byte[] pack)
        {
            try
            {
                if (pack == null) return;
                container.Materials = NSBTXLoader.LoadNsbtx(new MemoryStream(pack), out container.Textures, out container.Palettes);
                container.MatchTextures();
            }
            catch (Exception ex) { AppLogger.Error("Matrix tileset bind failed: " + ex.Message); }
        }
    
        /// <summary>
        /// Decodes every texture a building's swapping animations can put on screen, keyed by model id then
        /// by texture name.
        /// </summary>
        private static void CollectSwappableTextures(NSBMD file, int modelId, bool indoor,
            Dictionary<int, Dictionary<string, NsbmdTextureData>> into)
        {
            if (file?.Models == null || file.Models.Length == 0 || into.ContainsKey(modelId)) return;

            IReadOnlyList<TexturePatternAnimation> patterns = BuildingAnimationSet.PatternsFor(modelId, indoor);
            if (patterns.Count == 0) return;
            Dictionary<string, NsbmdTextureData> decoded = SwapTextures(file, patterns, $"Building {modelId}");
            if (decoded.Count > 0) into[modelId] = decoded;
        }

        public static Dictionary<string, NsbmdTextureData> SwapTextures(NSBMD file, IEnumerable<TexturePatternAnimation> patterns, string label)
        {
            Dictionary<string, NsbmdTextureData> decoded = new Dictionary<string, NsbmdTextureData>();
            if (file?.Models == null || file.Models.Length == 0) return decoded;
            NSBMDModel model = file.Models[0];
            Dictionary<string, string> wanted = new Dictionary<string, string>();       // texture name → palette name
            foreach (TexturePatternAnimation anim in patterns)
                for (int m = 0; m < anim.MaterialNames.Count; m++)
                    foreach (TexturePatternAnimation.Swap swap in anim.AllSwaps(m))
                        if (swap.IsSet) wanted[swap.TextureName] = swap.PaletteName;
            foreach (KeyValuePair<string, string> kv in wanted)
            {
                try
                {
                    NSBMDTexture tex = file.Textures?.FirstOrDefault(t => t.Texname == kv.Key);
                    if (tex == null) continue;
                    NSBMDPalette pal = file.Palettes?.FirstOrDefault(pp => pp.Palname == kv.Value);

                    // Borrow one of the model's materials for its render flags, then point it at this
                    // texture and palette so the normal decoder can do the work.
                    NSBMDMaterial basis = model.Materials.Count > 0 ? model.Materials[0] : null;
                    if (basis == null) continue;
                    NSBMDMaterial stand_in = new NSBMDMaterial
                    {
                        Texdata = tex.Texdata, Spdata = tex.Spdata, Texname = tex.Texname,
                        Texoffset = tex.Texoffset, Texsize = tex.Texsize,
                        Width = tex.Width, Height = tex.Height, Format = tex.Format, Color0 = tex.Color0,
                        RepeatS = basis.RepeatS, RepeatT = basis.RepeatT,
                        FlipS = basis.FlipS, FlipT = basis.FlipT,
                    };
                    if (pal != null)
                    {
                        stand_in.Paldata = pal.Paldata; stand_in.Palname = pal.Palname;
                        stand_in.Paloffset = pal.Paloffset; stand_in.Palsize = pal.Palsize;
                    }
                    NsbmdTextureData data = NsbmdTextureDecoder.Decode(stand_in);
                    if (data != null) decoded[kv.Key] = data;
                }
                catch (Exception ex) { AppLogger.Error($"{label} texture {kv.Key} failed: {ex.Message}"); }
            }
            return decoded;
        }
}
}
