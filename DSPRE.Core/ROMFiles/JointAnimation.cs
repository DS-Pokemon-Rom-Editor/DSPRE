using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LibNDSFormats.NSBMD;

namespace DSPRE.ROMFiles
{
    /// <summary>A joint animation (NSBCA): it moves, turns and resizes model parts, like windmill sails or a lift platform.</summary>
    public sealed class JointAnimation
    {
        private readonly NitroJointTracks _tracks;

        public int FrameCount { get; }

        /// <summary>The model parts this animation drives. Anything else keeps the pose the model gives it.</summary>
        public IReadOnlyList<int> AnimatedObjects { get; }

        /// <summary>The animation's 16-character name in the JNT0 block.</summary>
        public string Name { get; }

        /// <summary>How many animations the file holds. One file can carry several.</summary>
        public int Count { get; }

        private JointAnimation(NitroJointTracks tracks, string name, int count)
        {
            _tracks = tracks;
            FrameCount = Math.Max(1, tracks.FrameCount);
            Count = count;
            Name = name;
            AnimatedObjects = Enumerable.Range(0, 256).Where(tracks.Touches).ToArray();
        }

        /// <summary>The names of every animation in a file, or an empty list when there are none.</summary>
        public static IReadOnlyList<string> NamesIn(byte[] data)
        {
            if (data == null || data.Length < 4) return Array.Empty<string>();
            if (Encoding.ASCII.GetString(data, 0, 4) != "BCA0") return Array.Empty<string>();
            try { return NitroJointTracks.Names(data); }
            catch (Exception ex) { AppLogger.WarnOnce("JointAnimation.NamesIn", ex); return Array.Empty<string>(); }
        }

        /// <summary>Reads one, or null when the file is some other kind of animation.</summary>
        public static JointAnimation Load(byte[] data, int animation = 0)
        {
            if (data == null || data.Length < 4) return null;
            if (Encoding.ASCII.GetString(data, 0, 4) != "BCA0") return null;

            List<NitroJointTracks> tracks;
            List<string> names;
            try { (tracks, names) = (NitroJointTracks.Read(data), NitroJointTracks.Names(data)); }
            catch (Exception ex) { AppLogger.WarnOnce("JointAnimation.Load", ex); return null; }
            if (animation < 0 || animation >= tracks.Count) return null;
            return new JointAnimation(tracks[animation], animation < names.Count ? names[animation] : null, tracks.Count);
        }

        /// <summary>True when any part of this animation moves.</summary>
        public bool Moves => AnimatedObjects.Count > 0;

        /// <summary>
        /// The matrix to use for one model part on one frame, or null when this animation leaves that part
        /// alone.
        /// </summary>
        /// <param name="modelObject">The part as the model has it, for whatever the animation leaves alone.</param>
        /// <param name="modelScale">
        /// The model's scale; animation distances are divided by it too, or parts fly out of place.
        /// </param>
        public float[] MatrixFor(int objectId, int frame, NSBMDObject modelObject = null, float modelScale = 1f)
        {
            if (frame < 0) frame = 0;
            frame %= FrameCount;
            if (!_tracks.Touches(objectId)) return null;
            (float[] t, float[] r9, float[] s) = _tracks.Sample(objectId, frame);
            float[] r = r9 == null ? null : new[] { r9[0], r9[1], r9[2], 0f, r9[3], r9[4], r9[5], 0f, r9[6], r9[7], r9[8], 0f, 0f, 0f, 0f, 1f };

            // Fall back to the model's own value for anything this animation does not drive.
            if (t == null && modelObject?.TransVect != null && modelObject.Trans)
                t = new[] { modelObject.TransVect[0] * modelScale,      // undone again below
                            modelObject.TransVect[1] * modelScale,
                            modelObject.TransVect[2] * modelScale };
            if (r == null && modelObject != null && modelObject.IsRotated)
                r = modelObject.RotateMtx;
            if (s == null && modelObject != null && modelObject.IsScaled && modelObject.Scale != null)
                s = new[] { modelObject.Scale[0], modelObject.Scale[1], modelObject.Scale[2] };

            if (modelScale <= 0f) modelScale = 1f;

            float[] m = NSBMDGlRenderer.LoadIdentity();
            if (t != null)
                m = NSBMDGlRenderer.MultMatrix(m, Translate(t[0] / modelScale, t[1] / modelScale, t[2] / modelScale));
            if (r != null) m = NSBMDGlRenderer.MultMatrix(m, r);
            if (s != null)
                m = NSBMDGlRenderer.MultMatrix(m, NSBMDGlRenderer.Scale(NSBMDGlRenderer.LoadIdentity(), s[0], s[1], s[2]));
            return m;
        }

        private static float[] Translate(float x, float y, float z)
        {
            float[] m = NSBMDGlRenderer.LoadIdentity();
            m[12] = x; m[13] = y; m[14] = z;
            return m;
        }
    }
}
