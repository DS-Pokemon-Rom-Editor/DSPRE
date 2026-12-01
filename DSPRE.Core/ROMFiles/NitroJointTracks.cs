using System;
using System.Collections.Generic;

namespace DSPRE.ROMFiles
{
    /// <summary>Reads one NSBCA joint animation and gives each joint's values on a frame.</summary>
    /// <remarks>Ported from SkeletalAnimationSet.java in github.com/turtleisaac/Nds4j.</remarks>
    public sealed class NitroJointTracks
    {
        private const int Identity = 0x1, TIdentity = 0x2, TBase = 0x4, RIdentity = 0x40, RBase = 0x80, RConst = 0x100;
        private const int SIdentity = 0x200, SBase = 0x400;
        private static readonly int[] TConst = { 0x8, 0x10, 0x20 }, SConst = { 0x800, 0x1000, 0x2000 };
        private const uint Step2 = 0x40000000, Step4 = 0x80000000, Fx16 = 0x20000000;

        private enum Mode { Identity, Base, Present }

        public int FrameCount { get; }
        private readonly List<Node> _nodes = new();

        public static List<string> Names(byte[] file)
        {
            List<string> names = new();
            int jnt0 = Block(file, "JNT0");
            if (jnt0 < 0) return names;
            int dict = jnt0 + 8;
            int count = U16(file, dict) >> 8, entry = dict + U16(file, dict + 6), at = entry + U16(file, entry + 2);
            for (int i = 0; i < count; i++)
            {
                if (!Inside(file, at + i * 16, 16)) throw Short();
                names.Add(System.Text.Encoding.ASCII.GetString(file, at + i * 16, 16).TrimEnd('\0').Trim());
            }
            return names;
        }

        public static List<NitroJointTracks> Read(byte[] file)
        {
            List<NitroJointTracks> all = new();
            int jnt0 = Block(file, "JNT0");
            if (jnt0 < 0) return all;
            int dict = jnt0 + 8;
            int count = U16(file, dict) >> 8, entry = dict + U16(file, dict + 6), unit = U16(file, entry);
            for (int i = 0; i < count; i++) all.Add(new NitroJointTracks(file, jnt0 + (int)U32(file, entry + 4 + i * unit)));
            return all;
        }

        private static int Block(byte[] file, string magic)
        {
            if (file == null || file.Length < 16) return -1;
            int blocks = U16(file, 0xE);
            for (int i = 0; i < blocks && 0x10 + i * 4 + 4 <= file.Length; i++)
            {
                int at = (int)U32(file, 0x10 + i * 4);
                if (at + 4 <= file.Length && System.Text.Encoding.ASCII.GetString(file, at, 4) == magic) return at;
            }
            return -1;
        }

        private NitroJointTracks(byte[] d, int start)
        {
            FrameCount = U16(d, start + 4);
            int nodes = U16(d, start + 6);
            int rot3 = (int)U32(d, start + 12), rot5 = (int)U32(d, start + 16);
            for (int n = 0; n < nodes; n++)
                _nodes.Add(new Node(d, start, start + U16(d, start + 20 + n * 2), rot3, rot5, FrameCount));
        }

        /// <summary>Translation, rotation and scale on a frame; null keeps the model's value.</summary>
        public (float[] T, float[] R, float[] S) Sample(int node, int frame) =>
            node < 0 || node >= _nodes.Count ? (null, null, null) : _nodes[node].Sample(frame);

        public bool Touches(int node) => node >= 0 && node < _nodes.Count && !_nodes[node].AllBase;

        private sealed class Node
        {
            private readonly Mode _t = Mode.Base, _r = Mode.Base, _s = Mode.Base;
            private readonly Track[] _tracks = new Track[6];
            private readonly RotTrack _rot;

            public bool AllBase => _t == Mode.Base && _r == Mode.Base && _s == Mode.Base;

            public Node(byte[] d, int start, int p, int rot3, int rot5, int frames)
            {
                int info = (int)U32(d, p);
                p += 4;
                if ((info & Identity) != 0) { _t = _r = _s = Mode.Identity; return; }
                _t = (info & TIdentity) != 0 ? Mode.Identity : (info & TBase) != 0 ? Mode.Base : Mode.Present;
                if (_t == Mode.Present)
                    for (int k = 0; k < 3; k++)
                    {
                        _tracks[k] = (info & TConst[k]) != 0 ? Track.Constant(Fx32(d, p)) : Track.Variable(d, U32(d, p), start + (int)U32(d, p + 4), frames, false);
                        p += (info & TConst[k]) != 0 ? 4 : 8;
                    }
                _r = (info & RIdentity) != 0 ? Mode.Identity : (info & RBase) != 0 ? Mode.Base : Mode.Present;
                if (_r == Mode.Present)
                {
                    _rot = (info & RConst) != 0 ? new RotTrack(d, start, rot3, rot5, U16(d, p)) : new RotTrack(d, start, rot3, rot5, U32(d, p), start + (int)U32(d, p + 4), frames);
                    p += (info & RConst) != 0 ? 4 : 8;
                }
                _s = (info & SIdentity) != 0 ? Mode.Identity : (info & SBase) != 0 ? Mode.Base : Mode.Present;
                if (_s == Mode.Present)
                    for (int k = 0; k < 3; k++)
                    {
                        _tracks[3 + k] = (info & SConst[k]) != 0 ? Track.Constant(Fx32(d, p)) : Track.Variable(d, U32(d, p), start + (int)U32(d, p + 4), frames, true);
                        p += 8;
                    }
            }

            public (float[], float[], float[]) Sample(int frame)
            {
                float[] t = _t == Mode.Base ? null : _t == Mode.Identity ? new float[3]
                    : new[] { _tracks[0].At(frame), _tracks[1].At(frame), _tracks[2].At(frame) };
                float[] r = _r == Mode.Base ? null : _r == Mode.Identity ? new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 } : _rot.At(frame);
                float[] s = _s == Mode.Base ? null : _s == Mode.Identity ? new float[] { 1, 1, 1 }
                    : new[] { _tracks[3].At(frame), _tracks[4].At(frame), _tracks[5].At(frame) };
                return (t, r, s);
            }
        }

        private sealed class Track
        {
            private float[] _keys;
            private int _step = 1, _tail;

            public static Track Constant(float value) => new Track { _keys = new[] { value } };

            // Scale keys sit beside their inverse, which is skipped.
            public static Track Variable(byte[] d, uint info, int at, int frames, bool pairs)
            {
                Track t = new Track { _step = StepOf(info), _tail = TailOf(frames, StepOf(info)) };
                bool fx16 = (info & Fx16) != 0;
                int stride = (fx16 ? 2 : 4) * (pairs ? 2 : 1);
                t._keys = new float[ValueCount(frames, t._step)];
                for (int i = 0; i < t._keys.Length; i++) t._keys[i] = fx16 ? Fx16At(d, at + i * stride) : Fx32(d, at + i * stride);
                return t;
            }

            public float At(int frame)
            {
                if (_keys.Length <= 1) return _keys.Length == 0 ? 0 : _keys[0];
                if (TailKey(frame, _keys.Length, _step, _tail) is int key) return _keys[key];
                int seg = frame / _step;
                float frac = (frame - seg * _step) / (float)_step;
                return _keys[seg] + (_keys[seg + 1] - _keys[seg]) * frac;
            }
        }

        private sealed class RotTrack
        {
            private readonly float[][] _keys;
            private readonly int _step = 1, _tail;

            public RotTrack(byte[] d, int start, int rot3, int rot5, int index) =>
                _keys = new[] { Matrix(d, start, rot3, rot5, index) };

            public RotTrack(byte[] d, int start, int rot3, int rot5, uint info, int at, int frames)
            {
                _step = StepOf(info);
                _tail = TailOf(frames, _step);
                _keys = new float[ValueCount(frames, _step)][];
                for (int i = 0; i < _keys.Length; i++) _keys[i] = Matrix(d, start, rot3, rot5, U16(d, at + i * 2));
            }

            public float[] At(int frame)
            {
                if (_keys.Length <= 1) return _keys.Length == 0 ? null : _keys[0];
                if (TailKey(frame, _keys.Length, _step, _tail) is int key) return _keys[key];
                int seg = frame / _step;
                float frac = (frame - seg * _step) / (float)_step;
                float[] o = new float[9];
                for (int i = 0; i < 9; i++) o[i] = _keys[seg][i] + (_keys[seg + 1][i] - _keys[seg][i]) * frac;
                return o;
            }
        }

        // Bit 15 picks the 6-byte pivot pool, else the 10-byte five-value pool.
        private static float[] Matrix(byte[] d, int start, int rot3, int rot5, int raw) =>
            (raw & 0x8000) != 0 ? Pivot(d, start + rot3 + 6 * (raw & 0x7FFF)) : FiveValue(d, start + rot5 + 10 * (raw & 0x7FFF));

        private static float[] Pivot(byte[] d, int p)
        {
            int flags = U16(d, p);
            float[] m = global::LibNDSFormats.NSBMD.NSBMD.MtxPivot(new[] { Fx16At(d, p + 2), Fx16At(d, p + 4) }, flags & 0xF, flags >> 4 & 0xF);
            return new[] { m[0], m[1], m[2], m[4], m[5], m[6], m[8], m[9], m[10] };
        }

        // Two rows from five values, the sixth in their low bits; row three is their cross product.
        private static float[] FiveValue(byte[] d, int p)
        {
            short v0 = (short)U16(d, p), v1 = (short)U16(d, p + 2), v2 = (short)U16(d, p + 4), v3 = (short)U16(d, p + 6), v4 = (short)U16(d, p + 8);
            int packed = v3 & 7 | (v2 & 7) << 3 | (v1 & 7) << 6 | (v0 & 7) << 9;
            if ((v4 & 1) != 0) packed |= 0xF000;
            float High(short v) => ((short)(v & 0xFFF8) >> 3) / 4096f;
            float m00 = High(v0), m01 = High(v1), m02 = High(v2), m10 = High(v3), m11 = High(v4), m12 = (short)packed / 4096f;
            return new[] { m00, m01, m02, m10, m11, m12, m01 * m12 - m02 * m11, m02 * m10 - m00 * m12, m00 * m11 - m01 * m10 };
        }

        private static int StepOf(uint info) => (info & Step4) == Step4 ? 4 : (info & Step2) == Step2 ? 2 : 1;

        private static int TailOf(int frames, int step) => frames > 0 ? (frames - 1) % step : 0;

        // Step-2 and step-4 tracks store their last few frames one key per frame.
        private static int? TailKey(int frame, int count, int step, int tail)
        {
            int last = (count - tail - 1) * step;
            return frame < last ? null : Math.Min(count - 1, count - tail - 1 + (frame - last));
        }

        private static int ValueCount(int frames, int step) => (int)Math.Ceiling(frames / (double)step) + (frames - 1) % step;

        private static int U16(byte[] d, int o) => Inside(d, o, 2) ? d[o] | d[o + 1] << 8 : throw Short();
        private static uint U32(byte[] d, int o) => Inside(d, o, 4) ? (uint)(d[o] | d[o + 1] << 8 | d[o + 2] << 16 | d[o + 3] << 24) : throw Short();
        private static bool Inside(byte[] d, int o, int n) => o >= 0 && o + n <= d.Length;
        private static System.IO.InvalidDataException Short() => new("The joint animation ends early.");
        private static float Fx16At(byte[] d, int o) => (short)U16(d, o) / 4096f;
        private static float Fx32(byte[] d, int o) => (int)U32(d, o) / 4096f;
    }
}
