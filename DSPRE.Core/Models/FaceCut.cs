using System;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.Models
{
    public static class FaceCut
    {
        /// <summary>Whole repeats below the lowest picture position; 0 without a repeat.</summary>
        internal static float RepeatShift(float lowest, float period) => period > 0 ? (float)Math.Floor(lowest / period) * period : 0f;

        public static (float s, float t, bool repeatS, bool repeatT) PicturePeriod(MapMesh mesh, MapMesh.Face face)
        {
            MaterialLook look = face.Material >= 0 ? mesh.LookOf(face.Material) : null;
            if (look == null) return (0, 0, false, false);
            float s = look.PeriodAcross, t = look.PeriodDown;
            return (s, t, look.RepeatsAcross && s > 0, look.RepeatsDown && t > 0);
        }

        public static int MixColour(int a, int b, float t)
        {
            if (a < 0 || b < 0) return a;
            int mixed = 0;
            foreach (int shift in new[] { 0, 5, 10 })
                mixed |= Math.Clamp((int)Math.Round(((a >> shift) & 31) * (1 - t) + ((b >> shift) & 31) * t), 0, 31) << shift;
            return mixed;
        }

        // Packed normals hold three signed 10-bit parts with 9 fraction bits.
        private static float NormalPart(int packed, int shift)
        {
            int v = (packed >> shift) & 0x3FF;
            if ((v & 0x200) != 0) v -= 0x400;
            return v / 512f;
        }

        public static int MixNormal(int a, int b, float t)
        {
            if (a < 0 || b < 0 || a == b) return a;
            float x = NormalPart(a, 0) * (1 - t) + NormalPart(b, 0) * t;
            float y = NormalPart(a, 10) * (1 - t) + NormalPart(b, 10) * t;
            float z = NormalPart(a, 20) * (1 - t) + NormalPart(b, 20) * t;
            float len = (float)Math.Sqrt(x * x + y * y + z * z);
            if (len < 1e-6f) return a;
            int Pack(float v) => Math.Clamp((int)Math.Round(v / len * 512f), -512, 511) & 0x3FF;
            return Pack(x) | (Pack(y) << 10) | (Pack(z) << 20);
        }

        private struct Corner
        {
            public float X, Y, Z, S, T;
            public int Colour, Normal;
        }

        private static Corner Between(Corner a, Corner b, float t) => new Corner
        {
            X = a.X + (b.X - a.X) * t,
            Y = a.Y + (b.Y - a.Y) * t,
            Z = a.Z + (b.Z - a.Z) * t,
            S = a.S + (b.S - a.S) * t,
            T = a.T + (b.T - a.T) * t,
            Colour = MixColour(a.Colour, b.Colour, t),
            Normal = MixNormal(a.Normal, b.Normal, t),
        };

        private static List<Corner> ClipPlane(List<Corner> poly, int axis, float at, bool keepAbove)
        {
            if (float.IsInfinity(at)) return poly;
            float Of(Corner c) => axis == 0 ? c.X : c.Z;
            bool Inside(Corner c) => keepAbove ? Of(c) >= at : Of(c) < at;
            List<Corner> kept = new List<Corner>();
            for (int i = 0; i < poly.Count; i++)
            {
                Corner a = poly[i], b = poly[(i + 1) % poly.Count];
                bool ia = Inside(a), ib = Inside(b);
                if (ia) kept.Add(a);
                if (ia != ib) kept.Add(Between(a, b, Math.Clamp((at - Of(a)) / (Of(b) - Of(a)), 0f, 1f)));
            }
            return kept;
        }

        /// <summary>The parts of a face in a box; lower bounds are kept, upper ones not.</summary>
        public static List<MapMesh.Face> InsideBox(MapMesh mesh, MapMesh.Face face, float x0, float x1, float z0, float z1)
        {
            if (face.Corners.Length == 4 && !(Flat(mesh, face) && Convex(mesh, face)))
                return new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 3 } }
                    .SelectMany(half => InsideBox(mesh, Corners(face, half), x0, x1, z0, z1)).ToList();
            List<Corner> poly = new List<Corner>();
            for (int i = 0; i < face.Corners.Length; i++)
            {
                MapMesh.Vertex v = mesh.Vertices[face.Corners[i]];
                (float s, float t) uv = face.OnPicture != null && i < face.OnPicture.Length ? face.OnPicture[i] : (0f, 0f);
                poly.Add(new Corner
                {
                    X = v.X, Y = v.Y, Z = v.Z, S = uv.s, T = uv.t,
                    Colour = face.Colour != null && i < face.Colour.Length ? face.Colour[i] : -1,
                    Normal = face.Normal != null && i < face.Normal.Length ? face.Normal[i] : -1,
                });
            }
            poly = ClipPlane(poly, 0, x0, true);
            poly = ClipPlane(poly, 0, x1, false);
            poly = ClipPlane(poly, 2, z0, true);
            poly = ClipPlane(poly, 2, z1, false);
            poly = DropRepeats(poly);

            List<MapMesh.Face> parts = new List<MapMesh.Face>();
            if (poly.Count < 3) return parts;
            List<List<Corner>> pieces = new List<List<Corner>>();
            if (poly.Count <= 4) pieces.Add(poly);
            else for (int i = 1; i + 1 < poly.Count; i++) pieces.Add(new List<Corner> { poly[0], poly[i], poly[i + 1] });

            (float periodS, float periodT, bool repeatS, bool repeatT) = PicturePeriod(mesh, face);
            bool last = face.ColourLast != null && face.ColourLast.Length > 0 && face.ColourLast[0];
            foreach (List<Corner> piece in pieces)
            {
                if (Area(piece) < 1e-9f) continue;
                // Display lists keep picture positions in 16 bits.
                float shiftS = repeatS ? RepeatShift(piece.Min(c => c.S), periodS) : 0f;
                float shiftT = repeatT ? RepeatShift(piece.Min(c => c.T), periodT) : 0f;
                int[] corners = new int[piece.Count];
                for (int k = 0; k < piece.Count; k++)
                {
                    corners[k] = mesh.Vertices.Count;
                    mesh.Vertices.Add(new MapMesh.Vertex { X = piece[k].X, Y = piece[k].Y, Z = piece[k].Z });
                }
                parts.Add(new MapMesh.Face
                {
                    Shape = face.Shape, Run = -1, Material = face.Material,
                    Corners = corners,
                    OnPicture = piece.Select(c => (c.S - shiftS, c.T - shiftT)).ToArray(),
                    Colour = face.Colour == null ? null : piece.Select(c => c.Colour).ToArray(),
                    Normal = face.Normal == null ? null : piece.Select(c => c.Normal).ToArray(),
                    ColourLast = face.ColourLast == null ? null : piece.Select(_ => last).ToArray(),
                });
            }
            return parts;
        }

        public static bool Flat(MapMesh mesh, MapMesh.Face face)
        {
            if (face.Corners.Length < 4) return true;
            MapMesh.Vertex a = mesh.Vertices[face.Corners[0]], b = mesh.Vertices[face.Corners[1]];
            MapMesh.Vertex c = mesh.Vertices[face.Corners[2]], d = mesh.Vertices[face.Corners[3]];
            float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
            float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            float len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
            return len < 1e-9f || Math.Abs(nx * (d.X - a.X) + ny * (d.Y - a.Y) + nz * (d.Z - a.Z)) / len < 1e-4f;
        }

        public static bool Convex(MapMesh mesh, MapMesh.Face face)
        {
            int n = face.Corners.Length;
            float sign = 0;
            for (int i = 0; i < n; i++)
            {
                MapMesh.Vertex a = mesh.Vertices[face.Corners[i]], b = mesh.Vertices[face.Corners[(i + 1) % n]];
                MapMesh.Vertex c = mesh.Vertices[face.Corners[(i + 2) % n]], d = mesh.Vertices[face.Corners[(i + 3) % n]];
                float ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - b.X, vy = c.Y - b.Y, vz = c.Z - b.Z;
                float wx = d.X - c.X, wy = d.Y - c.Y, wz = d.Z - c.Z;
                float nx1 = uy * vz - uz * vy, ny1 = uz * vx - ux * vz, nz1 = ux * vy - uy * vx;
                float nx2 = vy * wz - vz * wy, ny2 = vz * wx - vx * wz, nz2 = vx * wy - vy * wx;
                float dot = nx1 * nx2 + ny1 * ny2 + nz1 * nz2;
                if (sign == 0) sign = Math.Sign(dot);
                else if (dot != 0 && Math.Sign(dot) != sign) return false;
            }
            return true;
        }

        private static MapMesh.Face Corners(MapMesh.Face face, int[] which) => new MapMesh.Face
        {
            Shape = face.Shape, Run = face.Run, Material = face.Material,
            Corners = which.Select(i => face.Corners[i]).ToArray(),
            OnPicture = face.OnPicture == null ? null : which.Select(i => i < face.OnPicture.Length ? face.OnPicture[i] : (0f, 0f)).ToArray(),
            Colour = face.Colour == null ? null : which.Select(i => i < face.Colour.Length ? face.Colour[i] : -1).ToArray(),
            Normal = face.Normal == null ? null : which.Select(i => i < face.Normal.Length ? face.Normal[i] : -1).ToArray(),
            ColourLast = face.ColourLast == null ? null : which.Select(i => i < face.ColourLast.Length && face.ColourLast[i]).ToArray(),
        };

        private static List<Corner> DropRepeats(List<Corner> poly)
        {
            List<Corner> kept = new List<Corner>();
            for (int i = 0; i < poly.Count; i++)
            {
                Corner a = poly[i], b = poly[(i + 1) % poly.Count];
                if (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) > 1e-6f) kept.Add(a);
            }
            return kept;
        }

        private static float Area(List<Corner> poly)
        {
            float nx = 0, ny = 0, nz = 0;
            for (int i = 1; i + 1 < poly.Count; i++)
            {
                float ux = poly[i].X - poly[0].X, uy = poly[i].Y - poly[0].Y, uz = poly[i].Z - poly[0].Z;
                float vx = poly[i + 1].X - poly[0].X, vy = poly[i + 1].Y - poly[0].Y, vz = poly[i + 1].Z - poly[0].Z;
                nx += uy * vz - uz * vy; ny += uz * vx - ux * vz; nz += ux * vy - uy * vx;
            }
            return (float)Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2f;
        }
    }
}
