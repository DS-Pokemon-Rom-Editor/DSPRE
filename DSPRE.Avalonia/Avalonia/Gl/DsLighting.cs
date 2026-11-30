using System;

namespace DSPRE.Avalonia.Gl
{
    /// <summary>DS vertex lighting at a NORMAL command, after melonDS CalculateLighting.</summary>
    public sealed class DsLighting
    {
        private readonly (float X, float Y, float Z)?[] _directions = new (float, float, float)?[4];
        private readonly (float R, float G, float B)[] _colours = new (float, float, float)[4];
        private (float X, float Y, float Z) _forward = (0, 0, -1);

        public void SetLight(int id, (float X, float Y, float Z) direction, (float R, float G, float B) colour)
        {
            _directions[id] = direction;
            _colours[id] = colour;
        }

        public void SetView((float X, float Y, float Z) forward)
        {
            float l = MathF.Sqrt(forward.X * forward.X + forward.Y * forward.Y + forward.Z * forward.Z);
            _forward = l > 0 ? (forward.X / l, forward.Y / l, forward.Z / l) : (0, 0, -1);
        }

        public (float R, float G, float B) Light((float X, float Y, float Z) n, int lightBits, (float R, float G, float B) diffuse,
                                                 (float R, float G, float B) ambient, (float R, float G, float B) specular, (float R, float G, float B) emission)
        {
            float r = emission.R, g = emission.G, b = emission.B;
            float nf = Dot(n, _forward);
            for (int i = 0; i < 4; i++)
            {
                if ((lightBits >> i & 1) == 0 || _directions[i] is not (float X, float Y, float Z) l) continue;
                (float lr, float lg, float lb) = _colours[i];
                // In view space the light is negated and z runs toward the viewer.
                float dot = -Dot(l, n), shine = 0;
                if (dot > 0)
                {
                    r += diffuse.R * lr * dot; g += diffuse.G * lg * dot; b += diffuse.B * lb * dot;
                    float half = dot - nf, den = 1 + Dot(l, _forward);
                    shine = den <= 0 ? 0 : Math.Clamp(half * half / den - 1, 0, 1);
                }
                r += (specular.R * shine + ambient.R) * lr;
                g += (specular.G * shine + ambient.G) * lg;
                b += (specular.B * shine + ambient.B) * lb;
            }
            return (Math.Min(1, r), Math.Min(1, g), Math.Min(1, b));
        }

        private static float Dot((float X, float Y, float Z) a, (float X, float Y, float Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    }
}
