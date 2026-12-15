using System;
using DSPRE.Avalonia.BattleAnim.Particles;

namespace DSPRE.Avalonia.BattleAnim
{
    /// <summary>A Pokémon copy in the base background layer (LoadPokemonSpriteIntoBg).</summary>
    public sealed class BgCopy
    {
        public const int Lines = 192, FrameSize = 80;

        public int Battler;
        public int ScrollX, ScrollY;
        public bool InFront, Blend, Cleared, Windowed;
        public int WindowTop, WindowBottom;
        public int FadeEvy, FadeRgb15;

        private int _initX, _initY;
        private int[] _writeX, _writeY;
        public int[] WriteX => _writeX;
        public int[] WriteY => _writeY;
        public int[] ShownX { get; private set; }
        public int[] ShownY { get; private set; }

        // BgScrollContext: each swap refills the next buffer with the start scroll.
        public void StartLines(int x, int y)
        {
            _initX = x; _initY = y;
            _writeX = Filled(x); _writeY = Filled(y);
        }

        public void StopLines() { _writeX = _writeY = null; ShownX = ShownY = null; }

        public void EndPass()
        {
            if (_writeX == null) return;
            ShownX = _writeX; ShownY = _writeY;
            _writeX = Filled(_initX); _writeY = Filled(_initY);
        }

        private static int[] Filled(int v) { int[] a = new int[Lines]; Array.Fill(a, v); return a; }

        // ScreenScrollManager_ScrollX: a moving sine wave on the X scroll of lines start to end.
        public Func<bool> SineScrollX(int start, int end, ushort angleIncrement, int amplitudeFx, int speed)
        {
            short[] table = new short[Lines];
            ushort angle = 0;
            for (int i = 0; i < Lines; i++) { table[i] = (short)(SplFx.Mul(SplFx.Sin(angle), amplitudeFx) >> 12); angle += angleIncrement; }
            int scrollPos = 0;
            return () =>
            {
                if (_writeX == null) return false;
                int pos = scrollPos / 100;
                for (int i = start; i <= end && i < Lines; i++)
                {
                    if (i >= 0) _writeX[i] += table[pos];
                    pos = (pos + 1) % Lines;
                }
                scrollPos += speed;
                if (scrollPos >= Lines * 100) scrollPos %= Lines * 100;
                else if (scrollPos < 0) scrollPos += Lines * 100;
                return true;
            };
        }
    }

    /// <summary>Effect routines that move the background copy (script_funcs_2.c).</summary>
    public static class BgCopyEffects
    {
        private const int AnimTaskPriority = 1100;

        // BattleAnimScriptFunc_AcidArmor: melts sideways and down, fades out, waits, fades back.
        public static void AcidArmor(IBattleAnimSystem sys, BgCopy copy)
        {
            int battler = sys.Attacker, dir = sys.TransformDirectionX(battler);
            int left = sys.MonX(battler) - BgCopy.FrameSize / 2, top = sys.MonY(battler) - BgCopy.FrameSize / 2;
            sys.SetMonHidden(battler, true);
            int start = Math.Max(0, top - 8), end = Math.Min(BgCopy.Lines, top + BgCopy.FrameSize + 8);
            copy.StartLines(-left, -top);
            Func<bool> sine = copy.SineScrollX(start, end, BattleAnimMath.DegToIdx(5), 8 * SplFx.One * dir, 80);
            bool sineRunning = true;
            sys.StartSysTask(() => sineRunning && sine(), AnimTaskPriority + 1);
            PosLerp pos = new PosLerp(0, 80 * dir, 0, 40, 24);
            AlphaFade fade = null;
            int state = 0, delay = 0;
            bool Scroll()
            {
                int[] x = copy.WriteX, y = copy.WriteY;
                if (x == null) return pos.Update();
                Array.Fill(x, -left); Array.Fill(y, -top);
                bool active = pos.Update();
                for (int line = start; line <= end; line++)
                {
                    int prev = line - 1 < 0 ? line - 1 + BgCopy.Lines : line - 1;
                    if (prev >= BgCopy.Lines) continue;
                    y[prev] = -top - (end - line) * pos.Y / 100;
                    x[prev] = -left - (start + BgCopy.FrameSize / 2 - line) * pos.X / 100;
                }
                return active;
            }
            bool Task()
            {
                switch (state)
                {
                    case 0:
                        if (!Scroll()) { state++; copy.Blend = true; sys.SetBlendAlpha(31, 0); fade = sys.StartAlphaFade(31, 0, 0, 31, 16); }
                        return true;
                    case 1:
                        Scroll();
                        if (fade.Done) { state++; copy.StopLines(); delay = 0; }
                        return true;
                    case 2:
                        copy.ScrollX = -left; copy.ScrollY = -top;
                        if (++delay > 8) { fade = sys.StartAlphaFade(0, 31, 31, 0, 16); state++; }
                        return true;
                    case 3:
                        if (fade.Done) { sys.SetMonHidden(battler, false); state++; }
                        return true;
                    default:
                        sineRunning = false;
                        copy.Cleared = true;
                        return false;
                }
            }
            Task();
            sys.StartTask(Task, AnimTaskPriority);
        }

        // BattleAnimScriptFunc_Sketch: the copy shows through a window growing up from the sprite's foot.
        public static void Sketch(IBattleAnimSystem sys, BgCopy copy)
        {
            int battler = sys.Defender, bottom = sys.MonY(battler) + BgCopy.FrameSize / 2, below = bottom;
            int width = 0, rows = 0, state = 0;
            sys.SetMonHidden(battler, true);
            copy.Windowed = true; copy.WindowTop = bottom; copy.WindowBottom = below;
            sys.StartTask(() =>
            {
                switch (state)
                {
                    case 0:
                        width += BgCopy.FrameSize - 1;
                        if (width >= BgCopy.FrameSize) { state = 1; width = 0; }
                        return true;
                    case 1:
                    case 2:
                        copy.WindowTop = --bottom; copy.WindowBottom = ++below;
                        state = state == 1 ? 2 : ++rows > BgCopy.FrameSize / 2 - 2 ? 3 : 0;
                        return true;
                    case 3:
                        sys.SetMonHidden(battler, false);
                        state = 4;
                        return true;
                    default:
                        copy.Windowed = false;
                        return false;
                }
            }, AnimTaskPriority);
        }

        public static void Spite(IBattleAnimSystem sys, BgCopy copy)
        {
            int battler = sys.Defender;
            int left = sys.MonX(battler) - BgCopy.FrameSize / 2, top = sys.MonY(battler) - BgCopy.FrameSize / 2;
            copy.Blend = true;
            sys.SetBlendAlpha(0, 16);
            AlphaFade fade = sys.StartAlphaFade(0, 8, 16, 8, 24);
            copy.InFront = true;
            copy.StartLines(-left, -top);
            Func<bool> sine = copy.SineScrollX(top, top + BgCopy.FrameSize, BattleAnimMath.DegToIdx(5), 5 * SplFx.One, 100);
            bool sineRunning = true;
            sys.StartSysTask(() => sineRunning && sine(), 0);
            copy.FadeEvy = 8; copy.FadeRgb15 = 0;
            int sub = 0, delay = 0;
            bool UpdateFade()
            {
                switch (sub)
                {
                    case 0: if (fade.Done) { sub++; delay = 32; } return false;
                    case 1: if (--delay < 0) { sub++; fade = sys.StartAlphaFade(8, 0, 8, 16, 24); } return false;
                    case 2: if (fade.Done) { sub++; sineRunning = false; copy.StopLines(); } return false;
                    default: return true;
                }
            }
            int state = 0;
            sys.StartTask(() =>
            {
                switch (state)
                {
                    case 0: UpdateFade(); state++; return true;
                    case 1: if (UpdateFade()) state++; return true;
                    default: copy.InFront = false; copy.Cleared = true; return false;
                }
            }, AnimTaskPriority);
        }
    }
}
