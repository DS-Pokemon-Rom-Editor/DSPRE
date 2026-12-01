using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Screens
{
    /// <summary>Fits a picture to one title piece.</summary>
    public sealed class TitleScreenFit
    {
        public enum Piece { Background, Logo, Copyright }

        private const int CopyrightRow = 7, Cols = 32, LogoRows = 32, ShownRows = 24;

        public sealed class Plan
        {
            public bool Fits;
            public string Why;
            public int Need, Room, Merged, NewColours, Colours, Glowing;
            public List<(ushort Colour, ushort Shown, int Pixels)> Swaps = new();
            public bool CanKeep;
            public List<(ushort Colour, ushort Shown, int Pixels)> Lost = new();
            public Dictionary<int, byte[]> Files = new();
            public List<int> NewSquares = new(), ChangedSquares = new();
        }

        /// <summary>A piece as RGBA, 256 by 192, clear pixels transparent.</summary>
        public byte[] Picture(Piece piece, IReadOnlyDictionary<int, byte[]> files = null)
        {
            byte[] Read(int id) => files != null && files.TryGetValue(id, out byte[] f) ? f : _member(id);
            Layout l = LayoutOf(piece, _version);
            byte[] pal = TitleScreenGraphics.RowsIn(Read(l.Palette), l.MapRow - l.FileRow);
            byte[] drawn = NitroBgCodec.Composite(Read(l.Tiles), pal, Read(l.Map), l.ClearZero).Rgba;
            byte[] rgba = new byte[256 * 192 * 4];
            Array.Copy(drawn, rgba, Math.Min(drawn.Length, rgba.Length));
            return rgba;
        }

        private readonly Func<int, byte[]> _member;
        private readonly GameVersions _version;
        private readonly TitleGlow _glow;

        /// <param name="member">Reads an archive member, decompressed, with unsaved edits applied.</param>
        public TitleScreenFit(Func<int, byte[]> member, GameVersions version, TitleGlow glow)
        {
            (_member, _version, _glow) = (member, version, glow);
        }

        private static GameVersions Twin(GameVersions v) => v switch
        {
            GameVersions.HeartGold => GameVersions.SoulSilver,
            GameVersions.Diamond => GameVersions.Pearl,
            GameVersions.Pearl => GameVersions.Diamond,
            _ => GameVersions.HeartGold,
        };

        private bool Hgss => _version is GameVersions.HeartGold or GameVersions.SoulSilver;

        // Diamond, Pearl and Platinum load copyright colours a row in, so map and file rows differ.
        private sealed record Layout(int Tiles, int Map, int Palette, int Size, int FileRow, int MapRow, bool ClearZero, bool Twin, int Room = 0);

        private static Layout LayoutOf(Piece piece, GameVersions v)
        {
            if (v is GameVersions.Diamond or GameVersions.Pearl)
            {
                ((int Ncgr, int Nclr, int Nscr) logo, (int Ncgr, int Nclr, int Nscr) top, _, (int Ncgr, int Nclr, int Nscr) copy) = DiamondPearlTitleMembers(v);
                return piece switch
                {
                    Piece.Logo => new Layout(logo.Ncgr, logo.Nscr, logo.Nclr, 256, 0, 0, true, true),
                    Piece.Background => new Layout(top.Ncgr, top.Nscr, top.Nclr, 16, 0, 0, false, false, DiamondPearlTitleBackgroundRoom),
                    _ => new Layout(copy.Ncgr, copy.Nscr, copy.Nclr, 16, 0, 1, true, false),
                };
            }
            if (v == GameVersions.Platinum)
            {
                (int ncgr, int nclr, int nscr) p = piece switch
                {
                    Piece.Logo => PlatinumTitleMembers.Logo,
                    Piece.Background => PlatinumTitleMembers.TopBorder,
                    _ => PlatinumTitleMembers.Copyright,
                };
                return new Layout(p.ncgr, p.nscr, p.nclr, piece == Piece.Logo ? 256 : 16, 0, piece == Piece.Copyright ? 1 : 0,
                                  piece != Piece.Background, false);
            }
            (int logo, int palette, int background, int logoNscr, int backgroundNscr) m = TitleScreenMembersFor(v);
            return piece switch
            {
                Piece.Logo => new Layout(m.logo, m.logoNscr, m.palette, 256, 0, 0, true, true),
                Piece.Background => new Layout(m.background, m.backgroundNscr, m.palette, 256, 0, 0, false, false),
                _ => new Layout(TitleScreenCopyrightMembers.ncgr, TitleScreenCopyrightMembers.nscr, m.palette, 16, CopyrightRow, CopyrightRow, true, false),
            };
        }

        // Platinum draws a second border from the border's tiles and colours.
        private int[] SharedMaps(Piece piece) =>
            piece == Piece.Background && _version == GameVersions.Platinum ? new[] { PlatinumTitleBorderOverlay } : Array.Empty<int>();

        private static HashSet<int> TilesIn(byte[] map)
        {
            (int width, int height, int at) = NitroBgCodec.ReadScreenHeader(map);
            int bytes = NitroBgCodec.EntryBytes(map);
            HashSet<int> tiles = new();
            for (int i = 0; i < width / 8 * (height / 8); i++)
                if (NitroBgCodec.EntryAt(map, at, i, bytes) is int e and >= 0) tiles.Add(e & 0x3FF);
            return tiles;
        }

        private static (int Tiles, int Map) Files(Piece piece, GameVersions v) => (LayoutOf(piece, v).Tiles, LayoutOf(piece, v).Map);

        private static int Palette(Piece piece, GameVersions v) => LayoutOf(piece, v).Palette;

        /// <summary>How many pixels of a piece use each colour.</summary>
        public int[] Uses(Piece piece, GameVersions v, Func<int, byte[]> member = null)
        {
            member ??= _member;
            (int tiles, int map) = Files(piece, v);
            int[] uses = new int[256];
            short[] slots = NitroBgCodec.ColourIndices(member(tiles), member(Palette(piece, v)), member(map), true);
            foreach (short s in slots) if (s > 0) uses[s]++;
            return uses;
        }

        public static bool CanTake(Piece piece, Piece from) =>
            piece != from && (piece != Piece.Copyright || from == Piece.Logo) && (from != Piece.Copyright || piece == Piece.Logo);

        public Plan Make(Piece piece, byte[] rgba, int width, int height, int merge, IReadOnlyCollection<ushort> keep, Piece from, int take)
        {
            Plan plan = new Plan();
            if (width != 256 || height != 192) { plan.Why = $"That picture is {width} by {height}. It needs 256 by 192."; return plan; }
            Layout layout = LayoutOf(piece, _version);
            bool copyright = piece == Piece.Copyright;
            GameVersions[] palettes = copyright && Hgss ? new[] { _version, Twin(_version) } : new[] { _version };
            Dictionary<int, byte[]> files = new();
            byte[] Read(int id) => files.TryGetValue(id, out byte[] f) ? f : _member(id);

            // A piece giving up colours loses its least used and shows the nearest colour left.
            bool[] freed = new bool[256];
            if (take > 0 && CanTake(piece, from) && Hgss) Release(from, take, copyright, freed, files, plan);

            int size = layout.Size, row = layout.FileRow;
            bool[] locked = new bool[size];
            locked[0] = layout.ClearZero || Hgss;
            foreach (GameVersions v in palettes)
                foreach (Piece other in Enum.GetValues<Piece>().Where(p => p != piece && Palette(p, v) == Palette(piece, v)))
                {
                    int[] uses = Uses(other, v, Read);
                    for (int s = 1; s < 256; s++)
                        if (uses[s] > 0 && !(freed[s] && v == _version) && s / size == row) locked[s % size] = true;
                }
            foreach (int shared in SharedMaps(piece))
                foreach (short s in NitroBgCodec.ColourIndices(Read(layout.Tiles), Read(layout.Palette), Read(shared), true))
                    if (s > 0 && s / size == row) locked[s % size] = true;

            ushort[] colours = NitroBgCodec.ReadColours(Read(layout.Palette));
            int[][] pixels = Squares(rgba, piece);
            bool Prefers(int n) => _glow == null || _glow.Glows(row * size + n) == (piece == Piece.Background);
            TileFit.RowColours set = Settle(colours, row, locked.Select((l, n) => l || !Prefers(n)).ToArray(), keep, pixels);
            if (set.Refused > 0) set = Settle(colours, row, locked, keep, pixels);
            plan.Swaps.AddRange(set.Swaps);
            plan.CanKeep = set.Open > 0 && set.Refused > 0;
            plan.Colours = set.Added.Count;
            plan.Glowing = _glow == null ? 0 : set.Added.Count(a => _glow.Glows(row * size + a.Number));

            foreach (GameVersions v in palettes)
            {
                byte[] pal = (byte[])Read(Palette(piece, v)).Clone();
                foreach ((int number, ushort colour) in set.Added)
                {
                    if (v == _version && (colours[row * size + number] & 0x7FFF) != colour) plan.NewColours++;
                    NitroBgCodec.PutColour(pal, row * size + number, colour);
                }
                files[Palette(piece, v)] = pal;
            }

            if (!PlaceTiles(piece, pixels, set, merge, files, plan)) return plan;
            plan.Fits = true;
            foreach ((int id, byte[] f) in files) plan.Files[id] = f;
            return plan;
        }

        private static TileFit.RowColours Settle(ushort[] colours, int row, bool[] locked, IReadOnlyCollection<ushort> keep, int[][] pixels)
        {
            TileFit.RowColours set = new TileFit.RowColours(colours, colours, row, locked, keep, shareLocked: false);
            foreach (int[] square in pixels) foreach (int c in square) set.Want(c);
            set.Settle();
            return set;
        }

        private static int[][] Squares(byte[] rgba, Piece piece)
        {
            int rows = piece == Piece.Logo ? LogoRows : ShownRows;
            int[][] squares = new int[Cols * rows][];
            for (int s = 0; s < squares.Length; s++)
            {
                int[] p = new int[TileFit.Pixels];
                for (int i = 0; i < p.Length; i++)
                {
                    int y = s / Cols * 8 + i / 8, x = s % Cols * 8 + i % 8;
                    p[i] = y < 192 ? TileFit.Colour(rgba, (y * 256 + x) * 4) : -1;
                }
                squares[s] = p;
            }
            return squares;
        }

        private bool PlaceTiles(Piece piece, int[][] pixels, TileFit.RowColours set, int merge, Dictionary<int, byte[]> files, Plan plan)
        {
            (int tilesId, int mapId) = Files(piece, _version);
            byte[] Read(int id) => files.TryGetValue(id, out byte[] f) ? f : _member(id);
            byte[] sheet = (byte[])Read(tilesId).Clone(), map = (byte[])Read(mapId).Clone();
            (bool eightBit, int tilesAt) = NitroBgCodec.ReadTileHeader(sheet);
            (int _, int _, int mapAt) = NitroBgCodec.ReadScreenHeader(map);
            int entryBytes = NitroBgCodec.EntryBytes(map);
            // HeartGold and SoulSilver logos share one map, so each square holds both drawings.
            byte[] twin = LayoutOf(piece, _version).Twin ? (byte[])Read(Files(piece, Twin(_version)).Tiles).Clone() : null;
            int stored = twin == null ? NitroBgCodec.TileRoom(sheet) : Math.Min(NitroBgCodec.TileRoom(sheet), NitroBgCodec.TileRoom(twin));
            int room = Math.Max(stored, LayoutOf(piece, _version).Room);

            List<TileFit.Square> squares = new();
            for (int s = 0; s < pixels.Length; s++)
            {
                int was = NitroBgCodec.EntryAt(map, mapAt, NitroBgCodec.SquareIndex(Cols, s % Cols, s / Cols), entryBytes);
                // A colour can sit in several slots; reuse the square's current slot to keep its tile.
                byte[] now = was < 0 ? null : TileFit.Flip(TileFit.Numbers(sheet, tilesAt, was & 0x3FF, eightBit), was & 0xC00);
                byte[] drawn = s >= Cols * ShownRows && now != null ? now : pixels[s].Select((c, i) => (byte)(c < 0 ? 0
                    : now != null && now[i] != 0 && set.Shows(now[i]) == c ? now[i] : set.Number(c))).ToArray();
                byte[][] sheets = twin == null ? new[] { drawn }
                    : new[] { drawn, was < 0 ? new byte[TileFit.Pixels] : TileFit.Flip(TileFit.Numbers(twin, tilesAt, was & 0x3FF, eightBit), was & 0xC00) };
                squares.Add(new TileFit.Square { Sheets = sheets, Was = was < 0 ? -1 : was & 0xFFF });
            }
            IEnumerable<(int, byte[][])> current = Enumerable.Range(0, stored).Select(t => (t, twin == null
                ? new[] { TileFit.Numbers(sheet, tilesAt, t, eightBit) }
                : new[] { TileFit.Numbers(sheet, tilesAt, t, eightBit), TileFit.Numbers(twin, tilesAt, t, eightBit) }));
            HashSet<int> shared = SharedMaps(piece).SelectMany(id => TilesIn(Read(id))).ToHashSet();
            List<(int, byte[][])> kept = shared.Where(t => t < stored).Select(t => (t, new[] { TileFit.Numbers(sheet, tilesAt, t, eightBit) })).ToList();
            List<int> free = Enumerable.Range(0, room).Where(t => !shared.Contains(t)).ToList();
            TileFit.Placement placed = TileFit.Place(squares, kept, free, merge, current);
            (plan.Need, plan.Room, plan.Merged) = (placed.Need, placed.Room, placed.Merged);
            if (!placed.Fits)
            {
                plan.Why = $"{Plural.Of(placed.Need - placed.Room, "tile")} too many. Merge similar tiles or simplify the picture.";
                return false;
            }
            int used = placed.NewTiles.Select(t => t.Slot + 1).DefaultIfEmpty(0).Max();
            if (used > stored) sheet = NitroBgCodec.Grown(sheet, used, eightBit);
            foreach ((int slot, byte[][] tileSheets) in placed.NewTiles)
            {
                TileFit.Put(sheet, tilesAt, slot, tileSheets[0], eightBit);
                if (twin != null) TileFit.Put(twin, tilesAt, slot, tileSheets[1], eightBit);
            }
            int rowBits = LayoutOf(piece, _version).MapRow << 12;
            HashSet<int> newTiles = placed.NewTiles.Select(t => t.Slot).ToHashSet();
            HashSet<int> swapped = set.Swaps.Select(w => (int)w.Colour).ToHashSet();
            for (int s = 0; s < squares.Count; s++)
            {
                int index = NitroBgCodec.SquareIndex(Cols, s % Cols, s / Cols);
                int entry = rowBits | placed.Squares[s].Flip | placed.Squares[s].Tile, before = NitroBgCodec.EntryAt(map, mapAt, index, entryBytes);
                bool clear = squares[s].Sheets[0].All(n => n == 0);
                if (before >= 0 && (before & 0xFFF) == (entry & 0xFFF) && (clear || (before & 0xF000) == rowBits)) entry = before;
                bool shown = s < Cols * ShownRows;
                if (shown && (newTiles.Contains(placed.Squares[s].Tile) || NitroBgCodec.EntryAt(map, mapAt, index, entryBytes) != entry)) plan.NewSquares.Add(s);
                if (shown && pixels[s].Any(swapped.Contains)) plan.ChangedSquares.Add(s);
                NitroBgCodec.PutEntry(map, mapAt, index, entryBytes, entry);
            }
            files[tilesId] = sheet;
            files[mapId] = map;
            if (twin != null) files[Files(piece, Twin(_version)).Tiles] = twin;
            return true;
        }

        private void Release(Piece from, int take, bool forCopyright, bool[] freed, Dictionary<int, byte[]> files, Plan plan)
        {
            int[] uses = Uses(from, _version);
            ushort[] colours = NitroBgCodec.ReadColours(_member(Palette(from, _version)));
            List<int> own = Enumerable.Range(1, 255).Where(s => uses[s] > 0).ToList();
            List<int> gone = own.Where(s => !forCopyright || s / 16 == CopyrightRow).OrderBy(s => uses[s]).Take(Math.Min(take, own.Count - 1)).ToList();
            List<int> left = own.Except(gone).ToList();
            Dictionary<int, int> to = gone.ToDictionary(s => s, s => left.OrderBy(k => TileFit.Distance(colours[k], colours[s])).First());
            foreach (int s in gone)
            {
                freed[s] = true;
                plan.Lost.Add(((ushort)(colours[s] & 0x7FFF), (ushort)(colours[to[s]] & 0x7FFF), uses[s]));
            }
            (int tilesId, int _) = Files(from, _version);
            byte[] sheet = (byte[])_member(tilesId).Clone();
            (bool eightBit, int tilesAt) = NitroBgCodec.ReadTileHeader(sheet);
            int rowBase = eightBit ? 0 : CopyrightRow * 16;
            for (int t = 0; t < NitroBgCodec.TileRoom(sheet); t++)
            {
                byte[] numbers = TileFit.Numbers(sheet, tilesAt, t, eightBit);
                bool changed = false;
                for (int i = 0; i < numbers.Length; i++)
                    if (numbers[i] != 0 && to.TryGetValue(rowBase + numbers[i], out int k)) { numbers[i] = (byte)(k - rowBase); changed = true; }
                if (changed) TileFit.Put(sheet, tilesAt, t, numbers, eightBit);
            }
            files[tilesId] = sheet;
        }
    }
}
