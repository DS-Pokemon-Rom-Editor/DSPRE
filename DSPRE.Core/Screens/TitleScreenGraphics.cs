using System;
using System.IO;
using System.Collections.Generic;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Screens
{
    /// <summary>
    /// Reads and writes the title logo, background and copyright: HGSS a/0/4/6, DP and Platinum titledemo.narc.
    /// Imports go through <see cref="TitleScreenFit"/>.
    /// </summary>
    public sealed class TitleScreenGraphics
    {
        public const int LogoWidth = 256, LogoHeight = 192;         // visible crop of the real 256x256 screen
        public const int BackgroundHeight = 192;
        public const int CopyrightWidth = 256, CopyrightHeight = 192;


        private readonly ScriptNarc _narc = new(DirNames.TitleScreenGraphics);
        private static bool Pt => GameFamily == GameFamilies.Plat;
        private static bool Sinnoh => Pt || GameFamily == GameFamilies.DP;

        private ((int Ncgr, int Nclr, int Nscr) Logo, (int Ncgr, int Nclr, int Nscr) Top, (int Ncgr, int Nclr, int Nscr) Bottom,
                 (int Ncgr, int Nclr, int Nscr) Copyright) PartsOf(GameVersions v) => Pt
            ? (PlatinumTitleMembers.Logo, PlatinumTitleMembers.TopBorder, PlatinumTitleMembers.BottomBorder, PlatinumTitleMembers.Copyright)
            : DiamondPearlTitleMembers(v);

        private ((int Ncgr, int Nclr, int Nscr) Logo, (int Ncgr, int Nclr, int Nscr) Top, (int Ncgr, int Nclr, int Nscr) Bottom,
                 (int Ncgr, int Nclr, int Nscr) Copyright) Parts => PartsOf(Version);
        /// <summary>DP and Platinum load the copyright colours a row in, so map row 1 is file row 0.</summary>
        private const int SinnohCopyrightRow = 1;
        public bool Available => _narc.Available;

        /// <summary>Which game's logo set to read and write; both are in the archive. Defaults to the loaded game. The copyright
        /// strip is shared.</summary>
        public GameVersions Version { get; set; } = GameVersion;

        /// <summary>Imports wait here until the owner saves; drawing and exports read through them.</summary>
        public PendingArchiveWrites Pending { get; } = new PendingArchiveWrites();

        public bool HasChanges => Pending.IsDirty;

        public TitleGlow Glow { get; set; } = TitleGlow.Shipped;

        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte[]> _onDisk = new();

        // Members are read from the project once; pending edits come from the store.
        private byte[] Get(int id)
        {
            if (Pending.Read(DirNames.TitleScreenGraphics, id) is byte[] pending) return (byte[])pending.Clone();
            byte[] bytes = _onDisk.GetOrAdd(id, _narc.Get);
            return (byte[])bytes?.Clone();
        }

        public void AcceptAll() => Pending.Save();
        public void RevertAll() { Pending.Discard(); _onDisk.Clear(); }

        /// <summary>Drops the members read so far, after another editor saved the archive.</summary>
        public void Reread() => _onDisk.Clear();

        // ── Decode ───────────────────────────────────────────────────────────
        public RawImage ComposeLogo()
        {
            if (Sinnoh)
            {
                (int Ncgr, int Nclr, int Nscr) logo = Parts.Logo;
                RawImage whole = ComposeVia(logo.Ncgr, logo.Nclr, logo.Nscr, transparentZero: true);
                return whole == null ? null : Crop(whole, LogoHeight);
            }
            (int logo, int palette, int background, int logoNscr, int backgroundNscr) members = TitleScreenMembersFor(Version);
            RawImage full = ComposeVia(members.logo, members.palette, members.logoNscr, transparentZero: true);
            return full == null ? null : Crop(full, LogoHeight);
        }

        public RawImage ComposeBackground()
        {
            if (Sinnoh) return ComposeVia(Parts.Top.Ncgr, Parts.Top.Nclr, Parts.Top.Nscr, transparentZero: false);
            (int logo, int palette, int background, int logoNscr, int backgroundNscr) members = TitleScreenMembersFor(Version);
            return ComposeVia(members.background, members.palette, members.backgroundNscr, transparentZero: false);
        }

        public RawImage ComposeCopyright()
        {
            if (Sinnoh)
            {
                (int Ncgr, int Nclr, int Nscr) c = Parts.Copyright;
                return ComposeVia(c.Ncgr, c.Nclr, c.Nscr, transparentZero: true, rowsIn: SinnohCopyrightRow);
            }
            (int ncgr, int nscr) m = TitleScreenCopyrightMembers;
            return ComposeVia(m.ncgr, TitleScreenMembersFor(Version).palette, m.nscr, transparentZero: true);
        }

        /// <summary>The HGSS top screen; null in DP and Platinum.</summary>
        /// <param name="replaced">Files a planned import would write.</param>
        public TitleScreenFrame Frame(TitleGlow glow, IReadOnlyDictionary<int, byte[]> replaced = null, GameVersions? version = null)
        {
            if (Sinnoh || !Available) return null;
            (int logo, int palette, int background, int logoNscr, int backgroundNscr) m = TitleScreenMembersFor(version ?? Version);
            (int ncgr, int nscr) c = TitleScreenCopyrightMembers;
            byte[] M(int id) => replaced != null && replaced.TryGetValue(id, out byte[] f) ? f : Member(id);
            byte[] pal = M(m.palette), logoScr = M(m.logoNscr);
            if (pal == null || logoScr == null || M(m.logo) == null || M(m.background) == null) return null;
            short[] Indices(int chr, int scr) => M(chr) == null || M(scr) == null ? null : NitroBgCodec.ColourIndices(M(chr), pal, M(scr), true);
            (int width, int height, int _) = NitroBgCodec.ReadScreenHeader(logoScr);
            return new TitleScreenFrame(Indices(m.background, m.backgroundNscr), Indices(m.logo, m.logoNscr), width, height,
                                        Indices(c.ncgr, c.nscr), NitroBgCodec.ReadColours(pal), glow);
        }

        /// <summary>The DP or Platinum top screen, or null in HGSS.</summary>
        /// <param name="replaced">Files a planned import would write.</param>
        public SinnohTitleFrame SinnohFrame(IReadOnlyDictionary<int, byte[]> replaced = null, GameVersions? version = null)
        {
            if (!Sinnoh || !Available) return null;
            byte[] M(int id) => replaced != null && replaced.TryGetValue(id, out byte[] f) ? f : Member(id);
            ((int Ncgr, int Nclr, int Nscr) logo, (int Ncgr, int Nclr, int Nscr) border, _, _) = PartsOf(version ?? Version);
            byte[] borderColours = M(border.Nclr), logoColours = M(logo.Nclr);
            if (borderColours == null || logoColours == null) return null;
            short[] Indices(int chr, byte[] pal, int scr) => M(chr) == null || M(scr) == null ? null : NitroBgCodec.ColourIndices(M(chr), pal, M(scr), true);
            return new SinnohTitleFrame(Indices(border.Ncgr, borderColours, border.Nscr), Pt ? Indices(border.Ncgr, borderColours, PlatinumTitleBorderOverlay) : null,
                                        Indices(logo.Ncgr, logoColours, logo.Nscr), NitroBgCodec.ReadColours(borderColours), NitroBgCodec.ReadColours(logoColours));
        }

        /// <summary>The DP or Platinum bottom screen without its 3D model, as RGBA.</summary>
        public byte[] SinnohBottom(IReadOnlyDictionary<int, byte[]> replaced = null, GameVersions? version = null)
        {
            if (!Sinnoh || !Available) return null;
            byte[] M(int id) => replaced != null && replaced.TryGetValue(id, out byte[] f) ? f : Member(id);
            (_, _, (int Ncgr, int Nclr, int Nscr) border, (int Ncgr, int Nclr, int Nscr) copy) = PartsOf(version ?? Version);
            if (M(border.Ncgr) == null || M(border.Nclr) == null || M(border.Nscr) == null || M(copy.Ncgr) == null || M(copy.Nclr) == null) return null;
            byte[] rgba = NitroBgCodec.Composite(M(border.Ncgr), M(border.Nclr), M(border.Nscr), false).Rgba;
            byte[] over = NitroBgCodec.Composite(M(copy.Ncgr), RowsIn(M(copy.Nclr), SinnohCopyrightRow), M(copy.Nscr), true).Rgba;
            byte[] screen = new byte[256 * 192 * 4];
            for (int i = 0; i < 256 * 192; i++)
            {
                byte[] from = i * 4 + 3 < over.Length && over[i * 4 + 3] > 0 ? over : rgba;
                if (i * 4 + 3 < from.Length) Array.Copy(from, i * 4, screen, i * 4, 4);
            }
            return screen;
        }

        private byte[] Member(int id)
        {
            using IDisposable reading = Pending.Reading();
            return NitroBgCodec.Inflate(Get(id));
        }

        /// <summary>Plans picture imports. DP and Platinum have no glow.</summary>
        public TitleScreenFit Fit(TitleGlow glow) => !Available ? null : new TitleScreenFit(Member, Version, Sinnoh ? null : glow);

        public string ApplyFit(TitleScreenFit.Plan plan)
        {
            if (plan?.Fits != true) return plan?.Why ?? "This picture doesn't fit.";
            foreach ((int id, byte[] file) in plan.Files) _narc.Put(id, file);
            return null;
        }

        private string ImportFitted(TitleScreenFit.Piece piece, RawImage png)
        {
            if (png == null || png.IsEmpty) return "No image.";
            TitleScreenFit.Plan plan = Fit(Glow).Make(piece, png.ToRgba(), png.Width, png.Height, 0, null, piece, 0);
            // The painter has no swap window, so extra colours are refused.
            if (plan.Fits && plan.Swaps.Count > 0) return $"That picture has {Plural.Of(plan.Swaps.Count, "colour")} too many.";
            return ApplyFit(plan);
        }

        /// <summary>Palette slot per top screen pixel; -1 where this palette isn't used.</summary>
        public short[] TopScreenSlots()
        {
            using IDisposable reading = Pending.Reading();
            if (!Available) return null;
            short[] logo, under = null, over = null;
            if (Sinnoh)
            {
                (int Ncgr, int Nclr, int Nscr) l = Parts.Logo;
                logo = Slots(l.Ncgr, l.Nclr, l.Nscr, transparentZero: true);
            }
            else
            {
                (int logo, int palette, int background, int logoNscr, int backgroundNscr) m = TitleScreenMembersFor(Version);
                (int ncgr, int nscr) c = TitleScreenCopyrightMembers;
                logo = Slots(m.logo, m.palette, m.logoNscr, transparentZero: true);
                under = Slots(m.background, m.palette, m.backgroundNscr, transparentZero: false);
                over = Slots(c.ncgr, m.palette, c.nscr, transparentZero: true);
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
            byte[] chr = NitroBgCodec.Inflate(Get(chrIdx));
            byte[] pal = NitroBgCodec.Inflate(Get(palIdx));
            byte[] scr = NitroBgCodec.Inflate(Get(scrIdx));
            if (chr == null || pal == null || scr == null) return null;
            try { return NitroBgCodec.ColourIndices(chr, pal, scr, transparentZero); }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenGraphics.Slots", ex)) { return null; }
        }

        // Piece 0 is the background, 1 the logo, 2 the copyright.
        private (int Chr, int Pal, int Scr, bool ClearZero, int RowsIn, int Height) PieceFiles(int piece)
        {
            if (Sinnoh)
            {
                (int Ncgr, int Nclr, int Nscr) p = piece switch
                {
                    0 => Parts.Top,
                    2 => Parts.Copyright,
                    _ => Parts.Logo,
                };
                return (p.Ncgr, p.Nclr, p.Nscr, piece != 0, piece == 2 ? SinnohCopyrightRow : 0, piece == 1 ? LogoHeight : BackgroundHeight);
            }
            (int logo, int palette, int background, int logoNscr, int backgroundNscr) m = TitleScreenMembersFor(Version);
            (int ncgr, int nscr) c = TitleScreenCopyrightMembers;
            return piece switch
            {
                0 => (m.background, m.palette, m.backgroundNscr, false, 0, BackgroundHeight),
                2 => (c.ncgr, m.palette, c.nscr, true, 0, CopyrightHeight),
                _ => (m.logo, m.palette, m.logoNscr, true, 0, LogoHeight),
            };
        }

        /// <summary>The colour numbers and palette of a piece; null when it can't be read.</summary>
        public Graphics.GraphicAssets.Indexed PieceForPainting(int piece)
        {
            using IDisposable reading = Pending.Reading();
            if (!Available) return null;
            (int chrIdx, int palIdx, int scrIdx, bool clearZero, int rowsIn, int height) = PieceFiles(piece);
            byte[] chr = NitroBgCodec.Inflate(Get(chrIdx));
            byte[] pal = NitroBgCodec.Inflate(Get(palIdx));
            byte[] scr = NitroBgCodec.Inflate(Get(scrIdx));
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

        /// <summary>Fits a painted piece through the same fitter as a PNG import.</summary>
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

        /// <summary>The DP or Platinum bottom screen border; null in HGSS.</summary>
        public RawImage ComposeBottomBorder() =>
            Sinnoh ? ComposeVia(Parts.Bottom.Ncgr, Parts.Bottom.Nclr, Parts.Bottom.Nscr, transparentZero: false) : null;

        /// <param name="rowsIn">How many palette rows in the game loads the colour file.</param>
        private RawImage ComposeVia(int chrIdx, int palIdx, int scrIdx, bool transparentZero, int rowsIn = 0)
        {
            using IDisposable reading = Pending.Reading();
            if (!Available) return null;
            byte[] chr = NitroBgCodec.Inflate(Get(chrIdx));
            byte[] pal = NitroBgCodec.Inflate(Get(palIdx));
            if (pal != null && rowsIn > 0) pal = RowsIn(pal, rowsIn);
            byte[] scr = NitroBgCodec.Inflate(Get(scrIdx));
            if (chr == null || pal == null || scr == null) return null;
            try { return ToRawImage(NitroBgCodec.Composite(chr, pal, scr, transparentZero)); }
            catch (Exception ex)
            {
                AppLogger.Error($"TitleScreenGraphics.ComposeVia(chrIdx={chrIdx}): {ex}");
                return null;
            }
        }

        // A copy of the colour file moved down by whole rows, where the game loads it.
        internal static byte[] RowsIn(byte[] pal, int rows)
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
            if (!Available) return "This game doesn't have the title screen archive.";
            if (png == null || png.IsEmpty) return "No image.";
            if (png.Width != LogoWidth || png.Height != LogoHeight)
                return $"That picture is {png.Width} by {png.Height}. It needs {LogoWidth} by {LogoHeight}.";

            return ImportFitted(isLogo ? TitleScreenFit.Piece.Logo : TitleScreenFit.Piece.Background, png);
        }

        public string ImportCopyright(RawImage png)
        {
            if (!Available) return "This game doesn't have the title screen archive.";
            if (png == null || png.IsEmpty) return "No image.";
            if (png.Width != CopyrightWidth || png.Height != CopyrightHeight)
                return $"That picture is {png.Width} by {png.Height}. It needs {CopyrightWidth} by {CopyrightHeight}.";
            return ImportFitted(TitleScreenFit.Piece.Copyright, png);
        }

        public string ImportPaletteRaw(byte[] nclrBytes)
        {
            if (!Available) return "This game doesn't have the title screen archive.";
            if (nclrBytes == null || nclrBytes.Length < 4 ||
                nclrBytes[0] != (byte)'R' || nclrBytes[1] != (byte)'L' || nclrBytes[2] != (byte)'C' || nclrBytes[3] != (byte)'N')
                return "That isn't a colour file.";
            int id = Sinnoh ? Parts.Logo.Nclr : TitleScreenMembersFor(Version).palette;
            int want = NitroBgCodec.ReadColours(Member(id))?.Length ?? 0, got = NitroBgCodec.ReadColours(nclrBytes)?.Length ?? 0;
            if (got != want) return $"That file has {got} colours. This palette has {want}.";
            _narc.Put(id, nclrBytes);
            return null;
        }

        /// <summary>Calls with the same group undo as one step.</summary>
        public string SetColour(int at, uint argb, object group = null)
        {
            if (!Available) return "This game doesn't have the title screen archive.";
            int id = Sinnoh ? Parts.Logo.Nclr : TitleScreenMembersFor(Version).palette;
            byte[] pal;
            using (Pending.Reading()) pal = NitroBgCodec.Inflate(Get(id));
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
            return NitroBgCodec.Inflate(Get(Sinnoh ? Parts.Logo.Nclr : TitleScreenMembersFor(Version).palette));
        }

    }
}
