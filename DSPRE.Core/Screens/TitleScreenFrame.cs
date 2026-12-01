using System;
using System.Collections.Generic;

namespace DSPRE.Screens
{
    /// <summary>The HGSS top title screen on a given frame, from title_screen.c.</summary>
    public sealed class TitleScreenFrame
    {
        public const int Width = 256, Height = 192;
        public const int FadeFrames = 31;
        private const int FadeWait = 3;
        public const int LogoRise = FadeFrames / 2;

        private readonly short[] _background, _logo, _copyright;
        private readonly int _logoWidth, _logoHeight;
        private readonly ushort[] _colours;

        public TitleGlow Glow { get; }

        public TitleScreenFrame(short[] background, short[] logo, int logoWidth, int logoHeight, short[] copyright, ushort[] colours, TitleGlow glow)
        {
            _background = background;
            _logo = logo;
            (_logoWidth, _logoHeight) = (logoWidth, logoHeight);
            _copyright = copyright;
            _colours = colours;
            Glow = glow;
        }

        public const int StartDelay = 30;

        public static bool StartLineShown(bool sinnoh, int frame) => sinnoh
            ? frame >= 33 && (frame - 1) % 32 < 16
            : frame - frame % 45 >= StartDelay && frame % 45 < 30;

        public static int FadeAt(int frame) => Math.Clamp(frame - StartDelay - (FadeWait - 1), 0, FadeFrames);

        // The game writes the offset before counting up, so it trails the blend by a step.
        private static int OffsetAt(int fade) => fade == 0 ? 0 : (fade - 1) / 2;

        public short[] RestingSlots()
        {
            short[] shown = new short[Width * Height];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x;
                    short s = Slot(_copyright, i);
                    if (s < 0) s = LogoSlot(x, y, LogoRise);
                    if (s < 0) s = Slot(_background, i);
                    shown[i] = s < 0 ? (short)0 : s;
                }
            return shown;
        }

        public byte[] Render(int fade, int glowStep)
        {
            ushort[] colours = Glow.Apply(_colours, glowStep);
            int eva = Math.Min(fade, 16), evb = Math.Min(FadeFrames - fade, 16);
            int offset = OffsetAt(fade);
            byte[] rgba = new byte[Width * Height * 4];
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x;
                    short over = Slot(_copyright, i);
                    int colour;
                    if (over >= 0) colour = Six(Colour(colours, over));
                    else
                    {
                        short under = Slot(_background, i);
                        colour = Six(Colour(colours, under < 0 ? 0 : under));
                        short logo = LogoSlot(x, y, offset);
                        if (logo >= 0) colour = Blend(Colour(colours, logo), Colour(colours, under < 0 ? 0 : under), eva, evb);
                    }
                    PutSix(rgba, i, colour);
                }
            return rgba;
        }

        private short LogoSlot(int x, int y, int offset)
        {
            int ly = y + offset;
            if (_logo == null || x >= _logoWidth || ly >= _logoHeight) return -1;
            return _logo[ly * _logoWidth + x];
        }

        internal static short Slot(short[] slots, int i) => slots != null && i < slots.Length ? slots[i] : (short)-1;

        internal static int Colour(ushort[] colours, int slot) => slot < colours.Length ? colours[slot] & 0x7FFF : 0;

        public static int Six(int c) => (c & 0x1F) << 1 | (c >> 5 & 0x1F) << 7 | (c >> 10 & 0x1F) << 13;

        /// <summary>The 2D engine's blend, in its 6-bit channels; weights stop at 16.</summary>
        public static int Blend(int a, int b, int eva, int evb)
        {
            int result = 0;
            for (int k = 0; k < 3; k++)
            {
                int channel = ((a >> 5 * k & 0x1F) * 2 * eva + (b >> 5 * k & 0x1F) * 2 * evb + 8) >> 4;
                result |= Math.Min(63, channel) << 6 * k;
            }
            return result;
        }

        public static void PutSix(byte[] rgba, int i, int six)
        {
            for (int k = 0; k < 3; k++) rgba[i * 4 + k] = (byte)((six >> 6 * k & 0x3F) << 2);
            rgba[i * 4 + 3] = 255;
        }
    }

    /// <summary>Palette rows in Rows move toward Target by step / Divisor.</summary>
    public sealed record TitleGlow(int Rows, ushort Target, int Divisor, int Peak, int Pause)
    {
        public static readonly TitleGlow Shipped = new TitleGlow(0xFF00, 0x318C, 160, 60, 20);

        public bool Glows(int slot) => (Rows >> (slot / 16) & 1) != 0;

        public int[] Steps()
        {
            List<int> steps = new() { 0 };
            for (int step = 1; step <= Peak + 1; step++) steps.Add(step);
            for (int step = Peak; step >= 0; step--) steps.Add(step);
            for (int i = 0; i <= Pause; i++) steps.Add(0);
            return steps.ToArray();
        }

        public ushort[] Apply(ushort[] colours, int step)
        {
            if (step == 0 || Divisor <= 0) return colours;
            ushort[] faded = (ushort[])colours.Clone();
            int tr = Target & 0x1F, tg = Target >> 5 & 0x1F, tb = Target >> 10 & 0x1F;
            for (int slot = 0; slot < faded.Length; slot++)
            {
                if (!Glows(slot)) continue;
                int c = faded[slot], r = c & 0x1F, g = c >> 5 & 0x1F, b = c >> 10 & 0x1F;
                r += (tr - r) * step / Divisor;
                g += (tg - g) * step / Divisor;
                b += (tb - b) * step / Divisor;
                faded[slot] = (ushort)(b << 10 | g << 5 | r);
            }
            return faded;
        }
    }
}
