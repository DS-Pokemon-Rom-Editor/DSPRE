using System;
using System.IO;
using System.Collections.Generic;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Screens
{
    /// <summary>
    /// Reads and writes the title logo, background and copyright strip: HGSS a/0/4/6, Platinum titledemo.narc, where the background is
    /// the top screen's border and the copyright sits on the bottom screen. In HGSS the logo and background share a
    /// palette, so importing either rewrites both. The logo's screen is 256 by 256; only the top 192 rows show, and the rest
    /// is written blank.
    /// </summary>
    public sealed class TitleScreenGraphics
    {
        public const int LogoWidth = 256, LogoHeight = 192;         // visible crop of the real 256x256 screen
        public const int BackgroundWidth = 256, BackgroundHeight = 192;
        public const int CopyrightWidth = 256, CopyrightHeight = 192;

        private const int LogoRealMapRows = 32;   // the real logo NSCR is 32x32 tiles (256x256)
        private const int LogoRealMapCols = 32;
        private const int LogoTileCapacity = 480;  // logo NCGR's real character-pool size
        private const int BackgroundTileCapacity = 768; // 32x24, no reuse in the real data, but budgeted the same
        private const int CopyrightTileCapacity = 96;   // copyright NCGR's real character-pool size

        private readonly ScriptNarc _narc = new(DirNames.TitleScreenGraphics);
        private static bool Pt => GameFamily == GameFamilies.Plat;
        // Platinum's map is 256 colours across one 32 by 32 screen too; its border and bottom border are 16 colours.
        private const int PtLogoTileCapacity = 512, PtBorderTileCapacity = 256, PtCopyrightTileCapacity = 1024;
        /// <summary>Platinum loads the copyright's colours one row in, so its map's row 1 reads the file's row 0.</summary>
        private const int PtCopyrightRow = 1;
        public bool Available => _narc.Available;

        /// <summary>Which game's logo set to read and write; both are in the archive. Defaults to the loaded game. The copyright
        /// strip is shared.</summary>
        public GameVersions Version { get; set; } = GameVersion;

        /// <summary>Imports wait here until the owner saves; drawing and exports read through them.</summary>
        public PendingArchiveWrites Pending { get; } = new PendingArchiveWrites();

        public bool HasChanges => Pending.IsDirty;

        // A copy: Inflate can hand back the very array an import then changes in place.
        private byte[] Current(int id) => (byte[])_narc.Get(id)?.Clone();

        public void AcceptAll() => Pending.Save();
        public void RevertAll() => Pending.Discard();

        // ── Decode ───────────────────────────────────────────────────────────
        public RawImage ComposeLogo()
        {
            if (Pt)
            {
                (int ncgr, int nclr, int nscr) logo = PlatinumTitleMembers.Logo;
                RawImage whole = ComposeVia(logo.ncgr, logo.nclr, logo.nscr, transparentZero: true);
                return whole == null ? null : Crop(whole, LogoHeight);
            }
            (int logo, int palette, int background, int logoNscr, int backgroundNscr) members = TitleScreenMembersFor(Version);
            RawImage full = ComposeVia(members.logo, members.palette, members.logoNscr, transparentZero: true);
            return full == null ? null : Crop(full, LogoHeight);
        }

        public RawImage ComposeBackground()
        {
            if (Pt) return ComposeVia(PlatinumTitleMembers.TopBorder.Ncgr, PlatinumTitleMembers.TopBorder.Nclr, PlatinumTitleMembers.TopBorder.Nscr, transparentZero: false);
            (int logo, int palette, int background, int logoNscr, int backgroundNscr) members = TitleScreenMembersFor(Version);
            return ComposeVia(members.background, members.palette, members.backgroundNscr, transparentZero: false);
        }

        public RawImage ComposeCopyright()
        {
            if (Pt)
            {
                (int ncgr, int nclr, int nscr) c = PlatinumTitleMembers.Copyright;
                return ComposeVia(c.ncgr, c.nclr, c.nscr, transparentZero: true, rowsIn: PtCopyrightRow);
            }
            (int ncgr, int nclr, int nscr) m = TitleScreenCopyrightMembers;
            return ComposeVia(m.ncgr, m.nclr, m.nscr, transparentZero: true);
        }

        /// <summary>Palette slot per top screen pixel; -1 where this palette isn't used.</summary>
        public short[] TopScreenSlots()
        {
            using IDisposable reading = Pending.Reading();
            if (!Available) return null;
            short[] logo, under = null, over = null;
            if (Pt)
            {
                (int ncgr, int nclr, int nscr) l = PlatinumTitleMembers.Logo;
                logo = Slots(l.ncgr, l.nclr, l.nscr, transparentZero: true);
            }
            else
            {
                (int logo, int palette, int background, int logoNscr, int backgroundNscr) m = TitleScreenMembersFor(Version);
                (int ncgr, int nclr, int nscr) c = TitleScreenCopyrightMembers;
                logo = Slots(m.logo, m.palette, m.logoNscr, transparentZero: true);
                under = Slots(m.background, m.palette, m.backgroundNscr, transparentZero: false);
                over = Slots(c.ncgr, c.nclr, c.nscr, transparentZero: true);
            }
            int count = LogoWidth * LogoHeight;
            if (logo == null || logo.Length < count) return null;
            short[] shown = new short[count];
            for (int i = 0; i < count; i++)
            {
                short s = logo[i];
                if (s < 0 && under != null && i < under.Length) s = under[i];
                if (over != null && i < over.Length && over[i] >= 0) s = -1;
                shown[i] = s;
            }
            return shown;
        }

        private short[] Slots(int chrIdx, int palIdx, int scrIdx, bool transparentZero)
        {
            byte[] chr = NitroBgCodec.Inflate(_narc.Get(chrIdx));
            byte[] pal = NitroBgCodec.Inflate(_narc.Get(palIdx));
            byte[] scr = NitroBgCodec.Inflate(_narc.Get(scrIdx));
            if (chr == null || pal == null || scr == null) return null;
            try { return NitroBgCodec.ColourIndices(chr, pal, scr, transparentZero); }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenGraphics.Slots", ex)) { return null; }
        }

        // Piece 0 is the background, 1 the logo, 2 the copyright.
        private (int Chr, int Pal, int Scr, bool ClearZero, int RowsIn, int Height) PieceFiles(int piece)
        {
            if (Pt)
            {
                (int Ncgr, int Nclr, int Nscr) p = piece switch
                {
                    0 => PlatinumTitleMembers.TopBorder,
                    2 => PlatinumTitleMembers.Copyright,
                    _ => PlatinumTitleMembers.Logo,
                };
                return (p.Ncgr, p.Nclr, p.Nscr, piece != 0, piece == 2 ? PtCopyrightRow : 0, piece == 1 ? LogoHeight : BackgroundHeight);
            }
            (int logo, int palette, int background, int logoNscr, int backgroundNscr) m = TitleScreenMembersFor(Version);
            (int ncgr, int nclr, int nscr) c = TitleScreenCopyrightMembers;
            return piece switch
            {
                0 => (m.background, m.palette, m.backgroundNscr, false, 0, BackgroundHeight),
                2 => (c.ncgr, c.nclr, c.nscr, true, 0, CopyrightHeight),
                _ => (m.logo, m.palette, m.logoNscr, true, 0, LogoHeight),
            };
        }

        /// <summary>The colour numbers and palette of a piece; null when it can't be read.</summary>
        public Graphics.GraphicAssets.Indexed PieceForPainting(int piece)
        {
            using IDisposable reading = Pending.Reading();
            if (!Available) return null;
            (int chrIdx, int palIdx, int scrIdx, bool clearZero, int rowsIn, int height) = PieceFiles(piece);
            byte[] chr = NitroBgCodec.Inflate(_narc.Get(chrIdx));
            byte[] pal = NitroBgCodec.Inflate(_narc.Get(palIdx));
            byte[] scr = NitroBgCodec.Inflate(_narc.Get(scrIdx));
            if (chr == null || pal == null || scr == null) return null;
            if (rowsIn > 0) pal = RowsIn(pal, rowsIn);
            short[] slots;
            try { slots = NitroBgCodec.ColourIndices(chr, pal, scr, clearZero); }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenGraphics.PieceForPainting", ex)) { return null; }
            ushort[] colours = NitroBgCodec.ReadColours(pal);
            int count = LogoWidth * height;
            if (colours == null || slots.Length < count) return null;
            int bits = NitroBgCodec.ReadTileHeader(chr).EightBit ? 8 : 4;
            byte[] indices = new byte[count];
            for (int i = 0; i < count; i++) indices[i] = (byte)Math.Clamp((int)slots[i], 0, 255);
            int kept = Math.Min(colours.Length, 256);
            uint[] palette = new uint[kept];
            for (int i = 0; i < kept; i++)
            {
                (byte r, byte g, byte b) = NitroBgCodec.Colour(colours[i]);
                palette[i] = (clearZero && Clear(i, bits) ? 0u : 0xFF000000u) | (uint)r << 16 | (uint)g << 8 | b;
            }
            return new Graphics.GraphicAssets.Indexed { Indices = indices, Palette = palette, Width = LogoWidth, Height = height, ColourCount = kept, BitsPerPixel = bits };
        }

        private static bool Clear(int colour, int bits) => bits == 8 ? colour == 0 : colour % 16 == 0;

        /// <summary>Fits a painted piece the way a PNG import does.</summary>
        public string ImportPainted(int piece, Graphics.GraphicAssets.Indexed art, byte[] indices, uint[] colours)
        {
            bool clearZero = PieceFiles(piece).ClearZero;
            RawImage raw = new RawImage(art.Width, art.Height);
            for (int i = 0; i < art.Width * art.Height && i < indices.Length; i++)
            {
                int n = indices[i];
                uint c = n < colours.Length ? colours[n] : 0;
                raw.Bgra[i * 4] = (byte)c;
                raw.Bgra[i * 4 + 1] = (byte)(c >> 8);
                raw.Bgra[i * 4 + 2] = (byte)(c >> 16);
                raw.Bgra[i * 4 + 3] = clearZero && Clear(n, art.BitsPerPixel) ? (byte)0 : (byte)255;
            }
            return piece switch { 0 => ImportBackground(raw), 2 => ImportCopyright(raw), _ => ImportLogo(raw) };
        }

        /// <summary>Platinum's bottom screen border, or null elsewhere.</summary>
        public RawImage ComposeBottomBorder() =>
            Pt ? ComposeVia(PlatinumTitleMembers.BottomBorder.Ncgr, PlatinumTitleMembers.BottomBorder.Nclr, PlatinumTitleMembers.BottomBorder.Nscr, transparentZero: false) : null;

        /// <param name="rowsIn">How many palette rows in the game loads the colour file.</param>
        private RawImage ComposeVia(int chrIdx, int palIdx, int scrIdx, bool transparentZero, int rowsIn = 0)
        {
            using IDisposable reading = Pending.Reading();
            if (!Available) return null;
            byte[] chr = NitroBgCodec.Inflate(_narc.Get(chrIdx));
            byte[] pal = NitroBgCodec.Inflate(_narc.Get(palIdx));
            if (pal != null && rowsIn > 0) pal = RowsIn(pal, rowsIn);
            byte[] scr = NitroBgCodec.Inflate(_narc.Get(scrIdx));
            if (chr == null || pal == null || scr == null) return null;
            try { return ToRawImage(NitroBgCodec.Composite(chr, pal, scr, transparentZero)); }
            catch (Exception ex)
            {
                AppLogger.Error($"TitleScreenGraphics.ComposeVia(chrIdx={chrIdx}): {ex}");
                return null;
            }
        }

        // A copy of the colour file with every colour moved down by whole rows, the way the game loads it.
        private static byte[] RowsIn(byte[] pal, int rows)
        {
            byte[] moved = (byte[])pal.Clone();
            ushort[] colours = NitroBgCodec.ReadColours(pal);
            if (colours == null) return moved;
            for (int i = 0; i < colours.Length; i++) NitroBgCodec.PutColour(moved, i, i >= rows * 16 ? colours[i - rows * 16] : (ushort)0);
            return moved;
        }

        private static RawImage ToRawImage(NitroBgCodec.BgImage bg)
        {
            RawImage raw = new RawImage(bg.Width, bg.Height);
            byte[] src = bg.Rgba, dst = raw.Bgra;
            for (int i = 0; i + 3 < src.Length; i += 4)
            { dst[i] = src[i + 2]; dst[i + 1] = src[i + 1]; dst[i + 2] = src[i]; dst[i + 3] = src[i + 3]; }
            return raw;
        }

        private static RawImage Crop(RawImage img, int height)
        {
            if (img.Height <= height) return img;
            RawImage cropped = new RawImage(img.Width, height);
            Array.Copy(img.Bgra, 0, cropped.Bgra, 0, img.Width * height * 4);
            return cropped;
        }

        // ── Encode (logo + background, shared palette) ──────────────────────
        public string ImportLogo(RawImage png) => ImportLogoOrBackground(png, isLogo: true);
        public string ImportBackground(RawImage png) => ImportLogoOrBackground(png, isLogo: false);

        private string ImportLogoOrBackground(RawImage png, bool isLogo)
        {
            if (Pt) return isLogo ? ImportPtLogo(png) : ImportPtBorder(png);
            if (!Available) return "This game doesn't have the title screen archive.";
            if (png == null || png.IsEmpty) return "No image.";
            if (png.Width != LogoWidth || png.Height != LogoHeight)
                return $"That picture is {png.Width} by {png.Height}. It has to be {LogoWidth} by {LogoHeight}.";

            (int logo, int palette, int background, int logoNscr, int backgroundNscr) members = TitleScreenMembersFor(Version);
            byte[] palRaw = NitroBgCodec.Inflate(Current(members.palette));
            byte[] logoChrRaw = NitroBgCodec.Inflate(Current(members.logo));
            byte[] logoScrRaw = NitroBgCodec.Inflate(Current(members.logoNscr));
            byte[] bgChrRaw = NitroBgCodec.Inflate(Current(members.background));
            byte[] bgScrRaw = NitroBgCodec.Inflate(Current(members.backgroundNscr));
            if (palRaw == null || logoChrRaw == null || logoScrRaw == null || bgChrRaw == null || bgScrRaw == null)
                return "The current title screen couldn't be read.";

            RawImage logoPng = isLogo ? png : ComposeLogo();
            RawImage bgPng = isLogo ? ComposeBackground() : png;
            if (logoPng == null || bgPng == null) return "The current title screen couldn't be read.";

            EncodedTiles logo, background;
            try
            {
                logo = QuantizeAndTile(logoPng, reserveZero: true, tileCols: LogoRealMapCols, tileRows: 24,
                    tileCapacity: LogoTileCapacity, bytesPerTile: 64, maxColors: 255);
                background = QuantizeAndTile(bgPng, reserveZero: false, tileCols: 32, tileRows: 24,
                    tileCapacity: BackgroundTileCapacity, bytesPerTile: 64, maxColors: 256);
            }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenGraphics.ImportLogoOrBackground", ex)) { return ex.Message; }

            int total = 1 + logo.Colors.Count + background.Colors.Count; // slot 0 is reserved for the logo's transparency
            if (total > 256)
                return $"The logo and background need {total} colours between them; there's room for 256.";

            int bgBase = 1 + logo.Colors.Count;
            (byte r, byte g, byte b)[] palette = new (byte r, byte g, byte b)[256];
            for (int i = 0; i < logo.Colors.Count; i++) palette[1 + i] = logo.Colors[i];
            for (int i = 0; i < background.Colors.Count; i++) palette[bgBase + i] = background.Colors[i];

            // The logo's pixel values are final (0 is see-through); the background's shift by bgBase, as they start from 0.
            byte[] shiftedBgTileData = ShiftIndices(background.TileData, bgBase);

            // The logo's NSCR is 32 by 32; only the top 24 rows show, so the rest is blank.
            ushort[] logoMapEntries = new ushort[LogoRealMapCols * LogoRealMapRows];
            Array.Copy(logo.MapEntries, logoMapEntries, logo.MapEntries.Length);

            try
            {
                WritePalette(palRaw, palette);
                WriteTileData(logoChrRaw, logo.TileData);
                WriteMapData(logoScrRaw, logoMapEntries);
                WriteTileData(bgChrRaw, shiftedBgTileData);
                WriteMapData(bgScrRaw, background.MapEntries);
            }
            catch (InvalidDataException ex) { return ex.Message; }

            _narc.Put(members.palette, palRaw);
            _narc.Put(members.logo, logoChrRaw);
            _narc.Put(members.logoNscr, logoScrRaw);
            _narc.Put(members.background, bgChrRaw);
            _narc.Put(members.backgroundNscr, bgScrRaw);
            return null;
        }

        // ── Encode (copyright, standalone palette) ───────────────────────────
        // Platinum's logo has its own 256 colours: colour 0 is see-through and the rest are the picture's.
        private string ImportPtLogo(RawImage png)
        {
            if (!Available) return "This game doesn't have the title screen archive.";
            if (png == null || png.IsEmpty) return "No image.";
            if (png.Width != LogoWidth || png.Height != LogoHeight)
                return $"That picture is {png.Width} by {png.Height}. It has to be {LogoWidth} by {LogoHeight}.";
            (int ncgr, int nclr, int nscr) m = PlatinumTitleMembers.Logo;
            return ImportPiece(png, m, reserveZero: true, tileCapacity: PtLogoTileCapacity, bytesPerTile: 64, maxColors: 255,
                               mapCells: LogoRealMapCols * LogoRealMapRows, row: 0, colourSlots: 256);
        }

        // The top border is the back layer, so all 16 colours are its own.
        private string ImportPtBorder(RawImage png)
        {
            if (!Available) return "This game doesn't have the title screen archive.";
            if (png == null || png.IsEmpty) return "No image.";
            if (png.Width != BackgroundWidth || png.Height != BackgroundHeight)
                return $"That picture is {png.Width} by {png.Height}. It has to be {BackgroundWidth} by {BackgroundHeight}.";
            return ImportPiece(png, PlatinumTitleMembers.TopBorder, reserveZero: false, tileCapacity: PtBorderTileCapacity, bytesPerTile: 32,
                               maxColors: 16, mapCells: 32 * 24, row: 0, colourSlots: 16);
        }

        private string ImportPiece(RawImage png, (int Ncgr, int Nclr, int Nscr) m, bool reserveZero, int tileCapacity, int bytesPerTile,
                                   int maxColors, int mapCells, int row, int colourSlots)
        {
            byte[] palRaw = NitroBgCodec.Inflate(Current(m.Nclr));
            byte[] chrRaw = NitroBgCodec.Inflate(Current(m.Ncgr));
            byte[] scrRaw = NitroBgCodec.Inflate(Current(m.Nscr));
            if (palRaw == null || chrRaw == null || scrRaw == null) return "The current title screen couldn't be read.";
            // The Japanese logo's file holds fewer tiles, so the room comes from the file.
            int room = (chrRaw.Length - NitroBgCodec.ReadTileHeader(chrRaw).TilesAt) / bytesPerTile;
            EncodedTiles encoded;
            try { encoded = QuantizeAndTile(png, reserveZero, 32, 24, Math.Min(tileCapacity, room), bytesPerTile, maxColors); }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenGraphics.ImportPiece", ex)) { return ex.Message; }
            (byte r, byte g, byte b)[] palette = new (byte r, byte g, byte b)[colourSlots];
            for (int i = 0; i < encoded.Colors.Count; i++) palette[i + (reserveZero ? 1 : 0)] = encoded.Colors[i];
            ushort[] map = new ushort[mapCells];
            for (int i = 0; i < encoded.MapEntries.Length && i < map.Length; i++) map[i] = (ushort)(encoded.MapEntries[i] | row << 12);
            try
            {
                WritePalette(palRaw, palette);
                WriteTileData(chrRaw, encoded.TileData);
                WriteMapData(scrRaw, map);
            }
            catch (InvalidDataException ex) { return ex.Message; }
            _narc.Put(m.Nclr, palRaw);
            _narc.Put(m.Ncgr, chrRaw);
            _narc.Put(m.Nscr, scrRaw);
            return null;
        }

        public string ImportCopyright(RawImage png)
        {
            if (!Available) return "This game doesn't have the title screen archive.";
            if (Pt)
            {
                if (png == null || png.IsEmpty) return "No image.";
                if (png.Width != CopyrightWidth || png.Height != CopyrightHeight)
                    return $"That picture is {png.Width} by {png.Height}. It has to be {CopyrightWidth} by {CopyrightHeight}.";
                return ImportPiece(png, PlatinumTitleMembers.Copyright, reserveZero: true, tileCapacity: PtCopyrightTileCapacity, bytesPerTile: 32,
                                   maxColors: 15, mapCells: 32 * 24, row: PtCopyrightRow, colourSlots: 16);
            }
            if (png == null || png.IsEmpty) return "No image.";
            if (png.Width != CopyrightWidth || png.Height != CopyrightHeight)
                return $"That picture is {png.Width} by {png.Height}. It has to be {CopyrightWidth} by {CopyrightHeight}.";

            (int ncgr, int nclr, int nscr) m = TitleScreenCopyrightMembers;
            byte[] palRaw = NitroBgCodec.Inflate(Current(m.nclr));
            byte[] chrRaw = NitroBgCodec.Inflate(Current(m.ncgr));
            byte[] scrRaw = NitroBgCodec.Inflate(Current(m.nscr));
            if (palRaw == null || chrRaw == null || scrRaw == null)
                return "The current copyright strip couldn't be read.";

            EncodedTiles encoded;
            try
            {
                // 4bpp, bank 0 only: 1 transparent + up to 15 opaque colours.
                encoded = QuantizeAndTile(png, reserveZero: true, tileCols: 32, tileRows: 24,
                    tileCapacity: CopyrightTileCapacity, bytesPerTile: 32, maxColors: 15);
            }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenGraphics.ImportCopyright", ex)) { return ex.Message; }

            (byte r, byte g, byte b)[] palette = new (byte r, byte g, byte b)[16];
            for (int i = 0; i < encoded.Colors.Count; i++) palette[1 + i] = encoded.Colors[i];

            try
            {
                WritePalette(palRaw, palette); // only the first 16-colour bank; the rest of the file is untouched
                WriteTileData(chrRaw, encoded.TileData);
                WriteMapData(scrRaw, encoded.MapEntries);
            }
            catch (InvalidDataException ex) { return ex.Message; }

            _narc.Put(m.nclr, palRaw);
            _narc.Put(m.ncgr, chrRaw);
            _narc.Put(m.nscr, scrRaw);
            return null;
        }

        public string ImportPaletteRaw(byte[] nclrBytes)
        {
            if (!Available) return "This game doesn't have the title screen archive.";
            if (nclrBytes == null || nclrBytes.Length < 4 ||
                nclrBytes[0] != (byte)'R' || nclrBytes[1] != (byte)'L' || nclrBytes[2] != (byte)'C' || nclrBytes[3] != (byte)'N')
                return "That isn't a colour file.";
            int id = Pt ? PlatinumTitleMembers.Logo.Nclr : TitleScreenMembersFor(Version).palette;
            _narc.Put(id, nclrBytes);
            return null;
        }

        /// <summary>Calls with the same group undo as one step.</summary>
        public string SetColour(int at, uint argb, object group = null)
        {
            if (!Available) return "This game doesn't have the title screen archive.";
            int id = Pt ? PlatinumTitleMembers.Logo.Nclr : TitleScreenMembersFor(Version).palette;
            byte[] pal;
            using (Pending.Reading()) pal = NitroBgCodec.Inflate(Current(id));
            if (pal == null) return "The colours couldn't be read.";
            if (!NitroBgCodec.PutColour(pal, at, NitroBgCodec.ToBgr555((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb)))
                return $"Colour {at} isn't in the colour file.";
            Pending.Change(step => step.Put(DirNames.TitleScreenGraphics, id, pal), group);
            return null;
        }

        public byte[] ExportPaletteRaw()
        {
            if (!Available) return null;
            using IDisposable reading = Pending.Reading();
            return NitroBgCodec.Inflate(_narc.Get(Pt ? PlatinumTitleMembers.Logo.Nclr : TitleScreenMembersFor(Version).palette));
        }

        // ── Shared quantize + tile-dedup encoding ────────────────────────────
        private sealed class EncodedTiles
        {
            public List<(byte r, byte g, byte b)> Colors;
            public byte[] TileData;      // tileCapacity * bytesPerTile, zero-padded
            public ushort[] MapEntries;  // tileCols * tileRows, bank 0, no flip
        }

        /// <summary>Turns a PNG into palette indices and unique 8 by 8 tiles, throwing when it needs too many of either. With
        /// <paramref name="reserveZero"/>, see-through pixels take colour 0.</summary>
        private static EncodedTiles QuantizeAndTile(RawImage png, bool reserveZero, int tileCols, int tileRows,
            int tileCapacity, int bytesPerTile, int maxColors)
        {
            int w = tileCols * 8, h = tileRows * 8;
            Dictionary<int, byte> colorToIndex = new Dictionary<int, byte>();
            List<(byte, byte, byte)> colors = new List<(byte, byte, byte)>();
            byte[] raster = new byte[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int si = (y * png.Width + x) * 4;
                    byte b = png.Bgra[si], g = png.Bgra[si + 1], r = png.Bgra[si + 2], a = png.Bgra[si + 3];
                    byte v;
                    if (reserveZero && a < 128)
                    {
                        v = 0;
                    }
                    else
                    {
                        int key = (r << 16) | (g << 8) | b;
                        if (!colorToIndex.TryGetValue(key, out v))
                        {
                            if (colors.Count >= maxColors)
                                throw new InvalidOperationException($"That picture uses more than {maxColors} colours.");
                            v = (byte)(colors.Count + (reserveZero ? 1 : 0));
                            colorToIndex[key] = v;
                            colors.Add((r, g, b));
                        }
                    }
                    raster[y * w + x] = v;
                }

            bool is8 = bytesPerTile == 64;
            List<byte[]> tileList = new List<byte[]>();
            Dictionary<string, int> tileLookup = new Dictionary<string, int>();
            ushort[] mapEntries = new ushort[tileCols * tileRows];
            for (int ty = 0; ty < tileRows; ty++)
                for (int tx = 0; tx < tileCols; tx++)
                {
                    byte[] block = PackTile(raster, w, tx, ty, is8);
                    string key = Convert.ToBase64String(block);
                    if (!tileLookup.TryGetValue(key, out int tileIndex))
                    {
                        if (tileList.Count >= tileCapacity)
                            throw new InvalidOperationException(
                                $"That picture needs more than {tileCapacity} different 8 by 8 tiles. Use flatter colours or more repeated blocks.");
                        tileIndex = tileList.Count;
                        tileLookup[key] = tileIndex;
                        tileList.Add(block);
                    }
                    mapEntries[ty * tileCols + tx] = (ushort)tileIndex;
                }

            byte[] tileData = new byte[tileCapacity * bytesPerTile];
            for (int i = 0; i < tileList.Count; i++)
                Array.Copy(tileList[i], 0, tileData, i * bytesPerTile, bytesPerTile);

            return new EncodedTiles { Colors = colors, TileData = tileData, MapEntries = mapEntries };
        }

        private static byte[] PackTile(byte[] raster, int w, int tx, int ty, bool is8)
        {
            byte[] block = new byte[is8 ? 64 : 32];
            for (int py = 0; py < 8; py++)
                for (int px = 0; px < 8; px++)
                {
                    byte v = raster[(ty * 8 + py) * w + (tx * 8 + px)];
                    if (is8)
                    {
                        block[py * 8 + px] = v;
                    }
                    else
                    {
                        int off = (py * 8 + px) / 2;
                        if ((px & 1) == 0) block[off] = (byte)((block[off] & 0xF0) | (v & 0x0F));
                        else block[off] = (byte)((block[off] & 0x0F) | ((v & 0x0F) << 4));
                    }
                }
            return block;
        }

        /// <summary>Shifts every pixel value by <paramref name="shift"/>, moving the background into its part of the shared
        /// palette; the caller has checked both fit in 256 colours.</summary>
        private static byte[] ShiftIndices(byte[] tileData, int shift)
        {
            byte[] shifted = new byte[tileData.Length];
            for (int i = 0; i < tileData.Length; i++)
                shifted[i] = (byte)(tileData[i] + shift);
            return shifted;
        }

        private static void WritePalette(byte[] palRaw, (byte r, byte g, byte b)[] palette)
        {
            if (NitroBgCodec.ColourCount(palRaw) < 0) throw new InvalidDataException("The colour file has no palette block.");
            for (int i = 0; i < palette.Length; i++)
            {
                (byte r, byte g, byte b) = palette[i];
                if (!NitroBgCodec.PutColour(palRaw, i, NitroBgCodec.ToBgr555(r, g, b))) break;
            }
        }

        private static void WriteTileData(byte[] memberRaw, byte[] tiles)
        {
            int tileBytesOffset = NitroBgCodec.ReadTileHeader(memberRaw).TilesAt;
            if (tileBytesOffset < 0 || tileBytesOffset + tiles.Length > memberRaw.Length)
                throw new InvalidDataException("The picture needs more tiles than the game's file holds.");
            Array.Copy(tiles, 0, memberRaw, tileBytesOffset, tiles.Length);
        }

        private static void WriteMapData(byte[] scrRaw, ushort[] mapEntries)
        {
            int mapDataOffset = NitroBgCodec.ReadScreenHeader(scrRaw).MapAt;
            int entryBytes = NitroBgCodec.EntryBytes(scrRaw);
            for (int i = 0; i < mapEntries.Length; i++)
                NitroBgCodec.PutEntry(scrRaw, mapDataOffset, i, entryBytes, mapEntries[i]);
        }
    }
}
