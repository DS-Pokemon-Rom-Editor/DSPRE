using System;
using System.IO;
using System.Linq;
using Fn = DSPRE.RomInfo.PartyPanelFunction;
using Site = DSPRE.RomInfo.PartyPanelSite;

namespace DSPRE.ROMFiles
{
    /// <summary>
    /// Lets Platinum and HGSS party panels be any size up to 96 tiles, changing arm9's size numbers in place.
    /// </summary>
    public static class PartyPanelSizePatch
    {
        /// <summary>A panel's size in tiles and its HP bar strip, the tiles eggs blank and switches redraw.</summary>
        public sealed record Size(int Width, int Height, int StripColumn, int StripRow, int StripLength, int StripTile)
        {
            // The strip's first entry in a panel buffer, and its byte offset in the party menu's work area.
            internal int Strip => StripRow * Width + StripColumn;
            internal int StripSource => BackPanel + 2 * Strip;
        }

        private static bool Pt => RomInfo.GameFamily == RomInfo.GameFamilies.Plat;
        private static int BackPanel => Pt ? PtPartyStrip.BackPanel : 0x3D4;

        /// <summary>16 by 6, the strip at column 6 of row 3, nine tiles long.</summary>
        public static Size Original => new Size(16, 6, 6, 3, 9, RomLocator.PartyStripTile);

        /// <summary>The panel buffers hold 96 tiles each, so no panel can be bigger.</summary>
        public const int MaxArea = 96;
        /// <summary>The panel art stacks three panels in its 32 rows.</summary>
        public const int MaxHeight = 32 / 3;

        private static ushort OldOf(Site s) => s.Old == PartyPanelOps.SameAsOriginalSize ? s.New(Original) : s.Old;

        private static Site[] Sites => RomLocator.PartyPanelSizeSites ?? Array.Empty<Site>();

        private static uint AddressOf(RomInfo.PartyPanelCodeSites code, Fn function) => function switch
        {
            Fn.Draw => code.Draw,
            Fn.Empty => code.Empty,
            Fn.Loader => code.Loader,
            Fn.Capture => code.Capture,
            Fn.Ticks => code.Ticks,
            Fn.Step => code.Step,
            _ => code.Redraw,
        };

        private static int FileOffset(RomInfo.PartyPanelCodeSites code, Site site) => (int)(AddressOf(code, site.Function) - ARM9.Address) + site.Offset;

        private static ushort[] ReadSites(RomInfo.PartyPanelCodeSites code)
        {
            if (code == null || !File.Exists(RomInfo.Arm9Path)) return null;
            byte[] arm9 = File.ReadAllBytes(RomInfo.Arm9Path);
            ushort[] now = new ushort[Sites.Length];
            for (int i = 0; i < Sites.Length; i++)
            {
                int at = FileOffset(code, Sites[i]);
                if (at < 0 || at + 2 > arm9.Length) return null;
                now[i] = (ushort)(arm9[at] | arm9[at + 1] << 8);
            }
            return now;
        }

        /// <summary>Platinum, HeartGold and SoulSilver, every language.</summary>
        public static bool SupportsCurrentRom => RomLocator.PartyPanelCodeSites != null;

        /// <summary>Null when the patch isn't in or something else changed the code.</summary>
        public static Size Read()
        {
            ushort[] now = ReadSites(RomLocator.PartyPanelCodeSites);
            if (now == null) return null;
            int Imm(Fn function, int offset) => now[Array.FindIndex(Sites, s => s.Function == function && s.Offset == offset)] & 0xFF;
            Size size = new Size(Imm(Fn.Draw, 0x044), Imm(Fn.Draw, 0x048), Imm(Fn.Draw, 0x082), Imm(Fn.Draw, 0x06E),
                                 Imm(Fn.Draw, 0x074), Imm(Fn.Draw, 0x088));
            if (WhyNotSize(size) != null) return null;
            for (int i = 0; i < Sites.Length; i++)
                if (now[i] != Sites[i].New(size)) return null;
            return size;
        }

        public static bool IsApplied => Read() != null;

        /// <summary>Why the patch can't go in, or null when it can.</summary>
        public static string WhyNotApplicable()
        {
            RomInfo.PartyPanelCodeSites code = RomLocator.PartyPanelCodeSites;
            if (code == null) return "Only Platinum, HeartGold and SoulSilver have this patch.";
            ushort[] now = ReadSites(code);
            if (now == null) return "The ARM9 couldn't be read.";
            if (Read() != null) return "The patch is already applied.";
            uint[] movedStrip = Pt ? PtPartyStrip.Places() : Array.Empty<uint>();
            for (int i = 0; i < Sites.Length; i++)
                if (now[i] != OldOf(Sites[i]) && !movedStrip.Contains((uint)FileOffset(code, Sites[i])))
                    return "Something else has already changed the party menu code, so DSPRE leaves it alone.";
            return null;
        }

        /// <summary>Why a size can't be used, or null when it can.</summary>
        public static string WhyNotSize(Size s)
        {
            if (s.Width < 1 || s.Height < 1) return "A panel needs at least one tile each way.";
            if (s.Width * s.Height > MaxArea) return $"A panel can have at most {MaxArea} tiles.";
            if (s.Height > MaxHeight) return $"A panel can be at most {MaxHeight} tiles tall.";
            if (s.StripLength < 1 || s.StripColumn + s.StripLength > s.Width || s.StripRow >= s.Height) return "The HP bar strip has to fit inside the panel.";
            if (s.StripTile is < 0 or > 0xFF) return "The HP bar strip's tile number has to be 255 or lower.";
            return null;
        }

        /// <summary>Writes the game's own size, so nothing changes until a size is set.</summary>
        public static void Apply()
        {
            if (WhyNotApplicable() is string why) throw new InvalidOperationException(why);
            (int column, int row) = (Pt ? PtPartyStrip.Read() : null) ?? (Original.StripColumn, Original.StripRow);
            WriteSites(Original with { StripColumn = column, StripRow = row });
        }

        public static void Write(Size size)
        {
            if (WhyNotSize(size) is string why) throw new ArgumentException(why);
            if (Read() == null) throw new InvalidOperationException("The panel size patch isn't applied.");
            WriteSites(size);
        }

        private static void WriteSites(Size size)
        {
            RomInfo.PartyPanelCodeSites code = RomLocator.PartyPanelCodeSites;
            foreach (Site site in Sites)
            {
                ushort value = site.New(size);
                DSUtils.WriteToFile(RomInfo.Arm9Path, new[] { (byte)value, (byte)(value >> 8) }, (uint)FileOffset(code, site));
            }
        }

        /// <summary>For undo.</summary>
        public static byte[] ToBytes(Size s) => new[]
        {
            (byte)s.Width, (byte)s.Height, (byte)s.StripColumn, (byte)s.StripRow, (byte)s.StripLength, (byte)s.StripTile,
        };

        public static Size FromBytes(byte[] b) => b == null || b.Length < 6 ? null : new Size(b[0], b[1], b[2], b[3], b[4], b[5]);
    }

    internal static class PartyPanelOps
    {
        internal static ushort Movs(int rd, int imm) => ThumbImm8.Make(ThumbImm8.Op.Movs, rd, imm);
        internal static ushort Cmp(int rn, int imm) => ThumbImm8.Make(ThumbImm8.Op.Cmp, rn, imm);
        internal static ushort Adds(int rd, int imm) => ThumbImm8.Make(ThumbImm8.Op.Adds, rd, imm);
        internal static ushort Adds3(int rd, int rn, int imm) => (ushort)(0x1C00 | imm << 6 | rn << 3 | rd);
        internal static ushort Lsls(int rd, int rm, int shift) => (ushort)(shift << 6 | rm << 3 | rd);
        internal static Func<PartyPanelSizePatch.Size, ushort> Fixed(ushort value) => _ => value;
        internal const ushort Nop = 0x46C0;
        internal const ushort SameAsOriginalSize = 0xFFFF;
    }
}
