using System;
using static DSPRE.RomInfo;

namespace DSPRE.Screens
{
    /// <summary>The HGSS camera path (title_screen.c) and fixed DP and Platinum cameras.</summary>
    public sealed class TitleCameraPath
    {
        public const int Speed = 5;
        private static readonly (int X, int Y, int Z, int Seconds)[] HgScript = { (180, 177, 301, 10), (335, -293, 296, 5), (180, 177, 301, 5), (625, 152, 256, 10) };
        private static readonly (int X, int Y, int Z, int Seconds)[] SsScript = { (105, 162, 291, 10), (395, 432, 191, 5), (105, 162, 291, 5), (420, 87, 331, 10) };

        public static (float X, float Y, float Z) Target => (-2, 124, -38);

        public static (float X, float Y, float Z) Place => (30, 95, 0);

        // DP and Platinum: ov63_021D86E0, TitleScreen_InitCoordinates.
        public static ((float X, float Y, float Z) Eye, (float X, float Y, float Z) Target, (float X, float Y, float Z) Light) Fixed(GameVersions v) => v switch
        {
            GameVersions.Platinum => ((-64, 192, 484), (0, 100, -18), (-0.5534f, 0.4768f, -0.6828f)),
            GameVersions.Diamond => ((195, 32, 246), (-2, 124, -38), (-0.5535f, 0.4768f, -0.6829f)),
            GameVersions.Pearl => ((-148, 58, 190), (8, -5, 1), (0.5691f, -0.2888f, 0.7695f)),
            _ => throw new ArgumentOutOfRangeException(nameof(v), v, "HGSS titles follow a camera path."),
        };
        public static (float X, float Y, float Z) Start(GameVersions v) => v == GameVersions.HeartGold ? (625, 152, 256) : (420, 87, 331);

        private readonly (int X, int Y, int Z, int Seconds)[] _script;
        private int _scene, _timer;
        private float _x, _y, _z;

        public TitleCameraPath(GameVersions version)
        {
            _script = version == GameVersions.HeartGold ? HgScript : SsScript;
            (_x, _y, _z) = Start(version);
        }

        public (float X, float Y, float Z) Eye => (_x, _y, _z);

        public void Step()
        {
            (int X, int Y, int Z, int Seconds) goal = _script[_scene];
            if (++_timer <= goal.Seconds * 30) return;
            float dx = goal.X - _x, dy = goal.Y - _y, dz = goal.Z - _z;
            _x += Move(dx);
            _y += Move(dy);
            _z += Move(dz);
            if (Math.Abs(dx) > 1 || Math.Abs(dy) > 1 || Math.Abs(dz) > 1) return;
            _timer = 0;
            _scene = (_scene + 1) % _script.Length;
        }

        private static float Move(float d) => d > 1 ? Speed : d < -1 ? -Speed : 0;
    }
}
