using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DSPRE.Models;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        public MapTilesViewModel Library { get; } = new MapTilesViewModel { AppendsHere = false, LendsPictures = false };

        public IReadOnlyList<string> LibraryKinds { get; } = new[] { "Outdoors", "Caves", "Indoors" };

        private int _libraryKind;
        public int LibraryKind
        {
            get => _libraryKind;
            set
            {
                if (!Set(ref _libraryKind, value)) return;
                if (_libraryRead.TryGetValue(value, out LibraryRead had)) ShowLibrary(had);
                else { HasLibrary = false; ReadLibraryAhead(retry: true); }
                SortLibrary();
            }
        }

        private sealed record LibraryRead(MapTileset Tiles, Dictionary<string, (byte[] rgba, int w, int h)> Pictures,
                                          Dictionary<string, HashSet<int>> MapsOfLook, Dictionary<MapTileset.Tile, int> Packs, int Maps);
        private readonly Dictionary<int, LibraryRead> _libraryRead = new Dictionary<int, LibraryRead>();

        private string _libraryNote = "";
        public string LibraryNote { get => _libraryNote; set => Set(ref _libraryNote, value); }

        private bool _hasLibrary;
        public bool HasLibrary { get => _hasLibrary; private set => Set(ref _hasLibrary, value); }

        private Dictionary<string, (byte[] rgba, int w, int h)> _libraryPictures = new Dictionary<string, (byte[] rgba, int w, int h)>();

        // Library tiles copy their textures from the pack they were seen in, so they look as listed.
        private Dictionary<MapTileset.Tile, int> _libraryPacks = new Dictionary<MapTileset.Tile, int>();
        private readonly Dictionary<string, int> _lendFrom = new Dictionary<string, int>(StringComparer.Ordinal);

        private MapTilesViewModel.TileRow _libraryPick;
        public MapTilesViewModel.TileRow LibraryPick
        {
            get => _libraryPick;
            set
            {
                if (!Set(ref _libraryPick, value) || value == null || Library.Tileset is not MapTileset set || value.Index >= set.Tiles.Count) return;
                if (!HasTileset) TilesetFromMap();
                // A tile taken before is picked again, not copied twice.
                MapTileset.Tile tile = set.Tiles[value.Index];
                if (_libraryPacks.TryGetValue(tile, out int pack))
                    foreach (MapTileset.Face face in tile.Faces.Where(f => !string.IsNullOrEmpty(f.Picture))) _lendFrom[face.Picture] = pack;
                string look = LookOf(tile).look;
                int had = Tileset.Tileset?.Tiles.FindIndex(t => t.Wide == tile.Wide && t.Deep == tile.Deep && LookOf(t).look == look) ?? -1;
                _pickingFromLibrary = true;
                try
                {
                    if (had < 0) Tileset.TakeTile(tile, _libraryPictures);
                    else if (had != Tileset.Brush) Tileset.Brush = had;
                    else PickTilesetTile();
                }
                finally { _pickingFromLibrary = false; }
            }
        }

        private bool _pickingFromLibrary;

        public ObservableCollection<MapTilesViewModel.TileRow> LibraryInMap { get; } = new ObservableCollection<MapTilesViewModel.TileRow>();
        public ObservableCollection<MapTilesViewModel.TileRow> LibraryWithTextures { get; } = new ObservableCollection<MapTilesViewModel.TileRow>();
        public ObservableCollection<MapTilesViewModel.TileRow> LibraryWithoutTextures { get; } = new ObservableCollection<MapTilesViewModel.TileRow>();
        public string LibraryInMapTitle => $"Tiles in this map · {LibraryInMap.Count}";
        public string LibraryWithTitle => $"Tiles in other maps (textures in this area) · {LibraryWithTextures.Count}";
        public string LibraryWithoutTitle => $"Tiles in other maps (textures not in this area) · {LibraryWithoutTextures.Count}";

        private string _librarySearch = "";
        public string LibrarySearch { get => _librarySearch; set { if (Set(ref _librarySearch, value ?? "")) SortLibrary(); } }

        private bool _showInMap = true, _showWith = true, _showWithout = true, _showWalkable = true, _showBlocked = true, _showGround = true, _showObjects = true;
        public bool ShowInMap { get => _showInMap; set { if (Set(ref _showInMap, value)) SortLibrary(); } }
        public bool ShowWithTextures { get => _showWith; set { if (Set(ref _showWith, value)) SortLibrary(); } }
        public bool ShowWithoutTextures { get => _showWithout; set { if (Set(ref _showWithout, value)) SortLibrary(); } }
        public bool ShowWalkable { get => _showWalkable; set { if (Set(ref _showWalkable, value)) SortLibrary(); } }
        public bool ShowBlocked { get => _showBlocked; set { if (Set(ref _showBlocked, value)) SortLibrary(); } }
        public bool ShowGround { get => _showGround; set { if (Set(ref _showGround, value)) SortLibrary(); } }
        public bool ShowObjects { get => _showObjects; set { if (Set(ref _showObjects, value)) SortLibrary(); } }

        // Each section's list writes its own pick; a pick in one clears the others.
        private int _pickSection = -1;
        public MapTilesViewModel.TileRow PickInMap { get => _pickSection == 0 ? _libraryPick : null; set => PickFromSection(0, value); }
        public MapTilesViewModel.TileRow PickWithTextures { get => _pickSection == 1 ? _libraryPick : null; set => PickFromSection(1, value); }
        public MapTilesViewModel.TileRow PickWithoutTextures { get => _pickSection == 2 ? _libraryPick : null; set => PickFromSection(2, value); }

        private void PickFromSection(int section, MapTilesViewModel.TileRow row)
        {
            if (row == null) return;
            _pickSection = section;
            LibraryPick = row;
            RaiseSectionPicks();
        }

        private void RaiseSectionPicks()
        {
            OnPropertyChanged(nameof(PickInMap));
            OnPropertyChanged(nameof(PickWithTextures));
            OnPropertyChanged(nameof(PickWithoutTextures));
        }

        // Looks of the shown map's own tiles, so the library can list them first.
        private HashSet<string> _looksHere = new HashSet<string>();

        // On a new map or area the tiles already read are kept.
        private void RefreshLibrary()
        {
            if (!HasLibrary) return;
            (MapFile map, HeaderMapCell cell) = IsHeaderView ? MapAt(Math.Max(0, SelectedHeaderMapIndex)) : (_map, null);
            if (map == null) return;
            Library.Retarget(map, cell?.AreaId ?? _areaId, GameFamily);
            MapTileset here = CutMap(map);
            _looksHere = here == null ? new HashSet<string>() : here.Tiles.Select(t => LookOf(t).look).ToHashSet();
            SortLibrary();
        }

        private void SortLibrary()
        {
            LibraryInMap.Clear();
            LibraryWithTextures.Clear();
            LibraryWithoutTextures.Clear();
            if (Library.Tileset is MapTileset set)
            {
                string[] words = _librarySearch.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                foreach (MapTilesViewModel.TileRow row in Library.Tiles)
                {
                    if (row.Index >= set.Tiles.Count) continue;
                    MapTileset.Tile tile = set.Tiles[row.Index];
                    row.Places = row.Index < _libraryPlaces.Length ? _libraryPlaces[row.Index] : "";
                    if (!words.All(w => row.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || row.Pictures.Contains(w, StringComparison.OrdinalIgnoreCase)
                                        || row.Places.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
                    bool blocked = tile.CollisionDefaults.TryGetValue(TileCollisions.CollisionLayer, out int[,] cells)
                        && cells.Cast<int>().Any(c => c >= 0 && TilePermissions.IsBlocked((byte)c));
                    if (blocked ? !_showBlocked : !_showWalkable) continue;
                    if (tile.IsGround ? !_showGround : !_showObjects) continue;
                    if (_looksHere.Contains(LookOf(tile).look)) { if (_showInMap) LibraryInMap.Add(row); }
                    else if (!row.Lacks) { if (_showWith) LibraryWithTextures.Add(row); }
                    else if (_showWithout) LibraryWithoutTextures.Add(row);
                }
            }
            OnPropertyChanged(nameof(LibraryInMapTitle));
            OnPropertyChanged(nameof(LibraryWithTitle));
            OnPropertyChanged(nameof(LibraryWithoutTitle));
            RaiseSectionPicks();
        }

        private string[] _libraryPlaces = Array.Empty<string>();

        // "In New Bark Town, Route 29": the headers showing the maps each tile was found on.
        private string[] PlacesOf(MapTileset set, Dictionary<string, HashSet<int>> mapsOfLook)
        {
            Dictionary<int, SortedSet<ushort>> headersOf = HeadersOfMaps();
            IReadOnlyList<string> names = HeaderLabels.Friendly();
            string Name(ushort h) => h < names.Count ? names[h] : $"Header {h}";
            return set.Tiles.Select(t =>
            {
                if (!mapsOfLook.TryGetValue(LookOf(t).look, out HashSet<int> maps)) return "";
                List<string> at = maps.Where(headersOf.ContainsKey).SelectMany(m => headersOf[m]).Distinct().Select(Name).ToList();
                return at.Count == 0 ? "" : "In " + string.Join(", ", at.Take(6)) + (at.Count > 6 ? $" and {at.Count - 6} more" : "");
            }).ToArray();
        }

        private static Dictionary<int, SortedSet<ushort>> HeadersOfMaps()
            => HeaderLinks.MapCells().GroupBy(c => c.Map).ToDictionary(g => g.Key, g => new SortedSet<ushort>(g.Select(c => c.Header)));

        private static MapTileset CutMap(MapFile map)
        {
            MapMesh mesh = map?.MapModelData == null ? null : MapMesh.Read(map.MapModelData, out _);
            if (mesh == null) return null;
            mesh.ScaleTo(64f);
            MapTileset set = MapTileset.FromMap(mesh, mesh.PictureName, "this map", mesh.ColoursName);
            TileGrid grid = TileGrid.Of(mesh, set, mesh.PictureName, out _, mesh.ColoursName, new List<MapMesh.Face>());
            TileCollisions.Learn(grid, set, map.Types, map.Collisions);
            return set;
        }

        private void LetGoOfLibraryPick()
        {
            if (_pickingFromLibrary || _libraryPick == null) return;
            _libraryPick = null;
            _pickSection = -1;
            OnPropertyChanged(nameof(LibraryPick));
            RaiseSectionPicks();
        }

        private readonly HashSet<int> _libraryReading = new HashSet<int>(), _libraryFailed = new HashSet<int>();
        private int _libraryGeneration;

        private void ReadLibraryAhead(bool retry = false)
        {
            int kind = _libraryKind, generation = _libraryGeneration;
            if (retry) _libraryFailed.Remove(kind);
            if ((_map == null && !IsHeaderView) || _libraryRead.ContainsKey(kind) || _libraryFailed.Contains(kind) || !_libraryReading.Add(kind)) return;
            LibraryNote = "Reading these maps' tiles…";
            Dictionary<int, byte> areas = _mapToArea ?? new Dictionary<int, byte>();
            _ = Task.Run(() =>
            {
                List<int> maps = MapKinds().Where(kv => kv.Value == kind).Select(kv => kv.Key).OrderBy(m => m).ToList();
                LibraryRead made = new LibraryRead(new MapTileset(), new Dictionary<string, (byte[] rgba, int w, int h)>(),
                    new Dictionary<string, HashSet<int>>(), new Dictionary<MapTileset.Tile, int>(), 0);
                return made with { Maps = GatherLibrary(maps, areas, made.Tiles, made.Pictures, made.MapsOfLook, made.Packs) };
            }).ContinueWith(done => global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (generation != _libraryGeneration) return;
                _libraryReading.Remove(kind);
                if (done.IsFaulted)
                {
                    _libraryFailed.Add(kind);
                    AppLogger.Noted("MapEditorViewModel.ReadLibraryAhead", done.Exception?.InnerException);
                    if (_libraryKind == kind) LibraryNote = "These maps' tiles couldn't be read.";
                    return;
                }
                _libraryRead[kind] = done.Result;
                if (_libraryKind == kind) ShowLibrary(done.Result);
            }));
        }

        private void ShowLibrary(LibraryRead read)
        {
            (MapFile map, HeaderMapCell cell) = IsHeaderView ? MapAt(Math.Max(0, SelectedHeaderMapIndex)) : (_map, null);
            Library.Textures = Textures;
            Library.Open(map, cell?.AreaId ?? _areaId, GameFamily);
            Library.ShowLibrary(read.Tiles);
            _libraryPictures = read.Pictures;
            _libraryPacks = read.Packs;
            HasLibrary = read.Tiles.Tiles.Count > 0;
            LibraryNote = $"{Plural.Of(read.Tiles.Tiles.Count, "tile")} from {Plural.Of(read.Maps, "map")}.";
            _libraryPlaces = PlacesOf(read.Tiles, read.MapsOfLook);
            RefreshLibrary();
        }

        private static int GatherLibrary(List<int> maps, Dictionary<int, byte> areas, MapTileset combined, Dictionary<string, (byte[] rgba, int w, int h)> pictures,
                                         Dictionary<string, HashSet<int>> mapsOfLook, Dictionary<MapTileset.Tile, int> packsOf)
        {
            HashSet<string> seen = new HashSet<string>();
            Dictionary<int, PackPictures> packs = new Dictionary<int, PackPictures>();
            // A block of one repeated square is listed only if the square never turns up alone.
            List<(MapTileset.Tile tile, string look, PackPictures drawn)> folded = new List<(MapTileset.Tile tile, string look, PackPictures drawn)>();
            Dictionary<string, List<Dictionary<int, int[,]>>> votes = new Dictionary<string, List<Dictionary<int, int[,]>>>();
            Dictionary<MapTileset.Tile, string> lookOfKept = new Dictionary<MapTileset.Tile, string>();
            int read = 0;
            foreach (int index in maps)
            {
                try
                {
                    using IDisposable gate = PreviewFileGate.Reading();
                    byte[] bytes = ArchiveMembers.ReadOrNull(DirNames.Maps, index);
                    if (bytes == null) continue;
                    MapTileset set = CutMap(new MapFile(new MemoryStream(bytes), GameFamily, false, false));
                    if (set == null) continue;
                    PackPictures drawn = PackFor(index, areas, packs, out int packIndex);
                    MapTileset fresh = new MapTileset();
                    HashSet<string> looks = new HashSet<string>(), voted = new HashSet<string>();
                    List<string> kept = new List<string>();
                    foreach (MapTileset.Tile tile in set.Tiles)
                    {
                        (string look, bool holes) = LookOf(tile);
                        if (!IsWholeTile(tile, holes)) continue;
                        if (!mapsOfLook.TryGetValue(look, out HashSet<int> found)) mapsOfLook[look] = found = new HashSet<int>();
                        found.Add(index);
                        if (voted.Add(look))
                        {
                            if (!votes.TryGetValue(look, out List<Dictionary<int, int[,]>> ballots)) votes[look] = ballots = new List<Dictionary<int, int[,]>>();
                            ballots.Add(tile.CollisionDefaults);
                        }
                        if (seen.Contains(look) || !looks.Add(look)) continue;
                        lookOfKept[tile] = look;
                        packsOf[tile] = packIndex;
                        if ((tile.Wide > 1 || tile.Deep > 1) && look.StartsWith("1x1|", StringComparison.Ordinal)) folded.Add((tile, look, drawn));
                        else { fresh.Tiles.Add(tile); kept.Add(look); }
                    }
                    foreach (MapTileset.Tile tile in fresh.Tiles) KeepPictures(tile, drawn, pictures);
                    combined.Append(fresh);
                    seen.UnionWith(kept);
                    read++;
                }
                catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.GatherLibrary", ex)) { }
            }
            MapTileset blocks = new MapTileset();
            foreach ((MapTileset.Tile tile, string look, PackPictures drawn) in folded)
            {
                if (!seen.Add(look)) continue;
                blocks.Tiles.Add(tile);
                KeepPictures(tile, drawn, pictures);
            }
            combined.Append(blocks);
            foreach ((MapTileset.Tile tile, string look) in lookOfKept) tile.CollisionDefaults = Majority(votes[look], tile);
            return read;
        }

        // One vote per map and look, so one map's odd square can't decide the tile.
        private static Dictionary<int, int[,]> Majority(List<Dictionary<int, int[,]>> ballots, MapTileset.Tile tile)
        {
            Dictionary<int, int[,]> result = new Dictionary<int, int[,]>();
            foreach (int layer in new[] { TileCollisions.TypeLayer, TileCollisions.CollisionLayer })
            {
                int[,] cells = new int[tile.FootprintWide, tile.FootprintDeep];
                bool any = false;
                for (int x = 0; x < cells.GetLength(0); x++)
                    for (int y = 0; y < cells.GetLength(1); y++)
                    {
                        List<int> said = ballots.Select(b => b.TryGetValue(layer, out int[,] g) && x < g.GetLength(0) && y < g.GetLength(1) ? g[x, y] : -1)
                            .Where(v => v >= 0).ToList();
                        IGrouping<int, int> most = said.GroupBy(v => v).OrderByDescending(g => g.Count()).FirstOrDefault();
                        cells[x, y] = most != null && most.Count() * 3 >= said.Count * 2 ? most.Key : -1;
                        any |= cells[x, y] >= 0;
                    }
                if (any) result[layer] = cells;
            }
            return result;
        }

        private static void KeepPictures(MapTileset.Tile tile, PackPictures drawn, Dictionary<string, (byte[] rgba, int w, int h)> pictures)
        {
            if (drawn == null) return;
            foreach (MapTileset.Face face in tile.Faces)
                if (!string.IsNullOrEmpty(face.Picture) && !pictures.ContainsKey(face.Picture)
                    && drawn.Get(face.Picture, face.Palette ?? "", out byte[] rgba, out int w, out int h) && rgba != null)
                    pictures[face.Picture] = (rgba, w, h);
        }

        private static PackPictures PackFor(int map, Dictionary<int, byte> areas, Dictionary<int, PackPictures> packs, out int pack)
        {
            pack = -1;
            if (!areas.TryGetValue(map, out byte area)) return null;
            byte[] areaBytes = ArchiveMembers.ReadOrNull(DirNames.AreaData, area);
            if (areaBytes == null) return null;
            pack = new AreaData(new MemoryStream(areaBytes)).MapTileset;
            if (!packs.TryGetValue(pack, out PackPictures found))
                packs[pack] = found = new PackPictures(ArchiveMembers.ReadOrNull(DirNames.MapTextures, pack), lendable: false);
            return found;
        }

        // One tile per look from above: top picture per sixteenth, height in quarter tiles, walls.
        private static (string look, bool holes) LookOf(MapTileset.Tile tile)
        {
            int across = tile.Wide * 4, down = tile.Deep * 4;
            (string picture, float y)[] tops = new (string picture, float y)[across * down];
            for (int iz = 0; iz < down; iz++)
                for (int ix = 0; ix < across; ix++)
                {
                    float px = (ix + 0.5f) * MapTileset.TileWidth / 4, pz = (iz + 0.5f) * MapTileset.TileWidth / 4;
                    (string picture, float y) top = (null, float.MinValue);
                    foreach (MapTileset.Face face in tile.Faces)
                        if (HeightOver(tile, face, px, pz) is float y && y > top.y) top = (face.Picture, y);
                    tops[iz * across + ix] = top;
                }
            float low = tops.Where(t => t.picture != null).Select(t => t.y).DefaultIfEmpty(0f).Min();
            string[] cells = tops.Select(t => t.picture == null ? "-" : t.picture + "@" + MathF.Round((t.y - low) * 16)).ToArray();
            bool holes = cells.Contains("-");
            // Under something raised, the floor is whatever that map had there.
            if (cells.Any(c => c != "-" && !c.EndsWith("@0", StringComparison.Ordinal)))
                cells = cells.Select(c => c == "-" || c.EndsWith("@0", StringComparison.Ordinal) ? "_" : c).ToArray();
            List<string> upright = UprightPictures(tile).ToList();
            if (upright.Count == 0 && (tile.Wide > 1 || tile.Deep > 1))
            {
                List<string> squares = new List<string>();
                for (int sz = 0; sz < tile.Deep; sz++)
                    for (int sx = 0; sx < tile.Wide; sx++)
                        squares.Add(string.Join(",", Enumerable.Range(0, 16).Select(i => cells[(sz * 4 + i / 4) * across + sx * 4 + i % 4])));
                if (squares.Distinct().Count() == 1) return ("1x1|" + squares[0] + "|", holes);
            }
            return ($"{tile.Wide}x{tile.Deep}|{string.Join(",", cells)}|{string.Join(",", upright)}", holes);
        }

        private static IEnumerable<string> UprightPictures(MapTileset.Tile tile)
            => tile.Faces.Where(f => f.Corners.Max(i => tile.Corners[i].Y) - f.Corners.Min(i => tile.Corners[i].Y) > MapTileset.TileWidth / 5)
                .Select(f => f.Picture).Distinct().OrderBy(p => p, StringComparer.Ordinal);

        private static float? HeightOver(MapTileset.Tile tile, MapTileset.Face face, float px, float pz)
        {
            for (int k = 1; k + 1 < face.Corners.Length; k++)
            {
                MapTileset.Corner a = tile.Corners[face.Corners[0]], b = tile.Corners[face.Corners[k]], c = tile.Corners[face.Corners[k + 1]];
                float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
                if (MathF.Abs(d) < 1e-7f) continue;
                float w1 = ((b.Z - c.Z) * (px - c.X) + (c.X - b.X) * (pz - c.Z)) / d, w2 = ((c.Z - a.Z) * (px - c.X) + (a.X - c.X) * (pz - c.Z)) / d;
                if (w1 >= -1e-4f && w2 >= -1e-4f && 1 - w1 - w2 >= -1e-4f) return w1 * a.Y + w2 * b.Y + (1 - w1 - w2) * c.Y;
            }
            return null;
        }

        // Cut pieces reach past their square or leave holes with no full-width wall.
        private static bool IsWholeTile(MapTileset.Tile tile, bool holes)
        {
            float w = tile.Wide * MapTileset.TileWidth, d = tile.Deep * MapTileset.TileWidth, e = 0.01f;
            if (tile.Corners.Any(c => c.X < -e || c.X > w + e || c.Z < -e || c.Z > d + e)) return false;
            if (!holes) return true;
            return tile.Faces.Any(f => Span(f, c => c.Y) > MapTileset.TileWidth / 5 && (Span(f, c => c.X) >= w - e || Span(f, c => c.Z) >= d - e));
            float Span(MapTileset.Face f, Func<MapTileset.Corner, float> axis)
                => f.Corners.Max(i => axis(tile.Corners[i])) - f.Corners.Min(i => axis(tile.Corners[i]));
        }

        // 0 outdoors (the world matrix), 1 caves (headers of the cave type), 2 everything else.
        private static Dictionary<int, int> MapKinds()
        {
            Dictionary<int, int> kinds = new Dictionary<int, int>();
            Dictionary<int, List<byte>> typesByMatrix = new Dictionary<int, List<byte>>();
            for (ushort h = 0; h < GetHeaderCount(); h++)
            {
                try
                {
                    if (MapHeader.GetMapHeader(h) is not MapHeader header) continue;
                    if (!typesByMatrix.TryGetValue(header.MatrixID, out List<byte> list)) typesByMatrix[header.MatrixID] = list = new List<byte>();
                    list.Add(PlaceType(header));
                }
                catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.MapKinds", ex)) { }
            }
            for (int mid = 0; mid < Filesystem.GetMatrixCount(); mid++)
            {
                GameMatrix matrix;
                try { matrix = new GameMatrix(mid); } catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.MapKinds.Matrix", ex)) { continue; }
                for (int y = 0; y < matrix.Height; y++)
                    for (int x = 0; x < matrix.Width; x++)
                    {
                        int map = matrix.Maps[y, x];
                        if (map == GameMatrix.EMPTY) continue;
                        byte type = matrix.HasHeadersSection && MapHeader.GetMapHeader(matrix.Headers[y, x]) is MapHeader own ? PlaceType(own)
                            : typesByMatrix.TryGetValue(mid, out List<byte> types) && types.Count > 0 ? types[0] : (byte)0;
                        int kind = mid == 0 ? 0 : type == CaveType ? 1 : 2;
                        if (mid == 0 || !kinds.ContainsKey(map)) kinds[map] = kind;
                    }
            }
            return kinds;
        }

        // Both families number the cave type 3: DPPt in the location byte, HGSS in its own field.
        private const byte CaveType = 3;

        private static byte PlaceType(MapHeader header) => header is HeaderHGSS hg ? hg.LocationType : header.LocationSpecifier;
    }
}
