using System;

namespace DSPRE.Screens
{
    /// <summary>Reads and writes the HGSS title glow values in overlay 60.</summary>
    public static class TitleGlowCode
    {
        private const RomLocator.Thing Spot = RomLocator.Thing.TitleGlow;
        private const int Peak = 0, Pause = 1, Divisor = 2, Mask = 3, Colour = 4, Shift = 5;

        // cmp r2 (peak, pause), movs r3 (divisor), movs r2 (mask), then lsls r2.
        private static readonly byte[] Opcodes = { 0x2A, 0x2A, 0x23, 0x22 };

        public static string WhyNot()
        {
            if (RomLocator.WhyNot(Spot, 4) is string why) return why;
            byte[] b = FileBytes();
            for (int i = 0; i < Opcodes.Length; i++)
                if (b[i * 2 + 1] != Opcodes[i]) return "Overlay 60 has been changed, so the glow can't be edited.";
            return ((b[Shift * 2] | b[Shift * 2 + 1] << 8) & 0xF83F) == 0x0012 ? null : "Overlay 60 has been changed, so the glow can't be edited.";
        }

        public static byte[] FileBytes()
        {
            byte[] file = RomLocator.ReadFile(Spot);
            int[] at = RomLocator.Where(Spot).Offsets;
            byte[] bytes = new byte[at.Length * 2];
            for (int i = 0; i < at.Length; i++) Array.Copy(file, at[i], bytes, i * 2, 2);
            return bytes;
        }

        public static void WriteFile(byte[] bytes)
        {
            RomLocator.Spot spot = RomLocator.Where(Spot);
            string path = RomLocator.PathOf(spot);
            RomLocator.ReadFile(Spot); // unpacks the overlay before the writes
            for (int i = 0; i < spot.Offsets.Length; i++) DSUtils.WriteToFile(path, bytes[(i * 2)..(i * 2 + 2)], (uint)spot.Offsets[i]);
        }

        public static TitleGlow FromBytes(byte[] b)
        {
            int shift = b[Shift * 2] >> 6 | (b[Shift * 2 + 1] & 0x07) << 2;
            return new TitleGlow(b[Mask * 2] << shift, (ushort)(b[Colour * 2] | b[Colour * 2 + 1] << 8), b[Divisor * 2], b[Peak * 2], b[Pause * 2]);
        }

        /// <summary>Null unless the glowing rows fit in a run of 8.</summary>
        public static byte[] ToBytes(TitleGlow glow, byte[] current)
        {
            int shift = RowShift(glow.Rows);
            if (shift < 0) return null;
            byte[] b = (byte[])current.Clone();
            b[Peak * 2] = (byte)glow.Peak;
            b[Pause * 2] = (byte)glow.Pause;
            b[Divisor * 2] = (byte)glow.Divisor;
            b[Mask * 2] = (byte)(glow.Rows >> shift);
            b[Colour * 2] = (byte)glow.Target;
            b[Colour * 2 + 1] = (byte)(glow.Target >> 8);
            ushort lsls = (ushort)((b[Shift * 2] | b[Shift * 2 + 1] << 8) & ~0x07C0 | shift << 6);
            (b[Shift * 2], b[Shift * 2 + 1]) = ((byte)lsls, (byte)(lsls >> 8));
            return b;
        }

        public static int RowShift(int rows)
        {
            if (rows == 0) return 0;
            for (int shift = 0; shift <= 8; shift++)
                if ((rows >> shift) <= 0xFF && (rows >> shift) << shift == rows) return shift;
            return -1;
        }
    }
}
