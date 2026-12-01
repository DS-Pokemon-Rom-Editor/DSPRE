using System;
using System.Collections.Generic;
using System.IO;
using DSPRE.ROMFiles;
using DSPRE.Screens;
using LibNDSFormats.NSBMD;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.Gl
{
    public sealed class TitleModelScene
    {
        private static readonly float[] Place = Mat4.Translate(TitleCameraPath.Place.X, TitleCameraPath.Place.Y, TitleCameraPath.Place.Z);
        private static ((float X, float Y, float Z) Eye, (float X, float Y, float Z) Target, (float X, float Y, float Z) Light) Fixed(GameVersions v) =>
            TitleCameraPath.Fixed(v);
        public const float FieldOfView = 32f;
        private readonly DsLighting _lighting = new DsLighting();

        private sealed class Part
        {
            public NSBMD File;
            public JointAnimation Joints;
            public TextureSrtAnimation Slide;
            public TexturePatternAnimation Swap;
            public MaterialColourAnimation Colour;
            public Dictionary<string, NsbmdTextureData> SwapTextures;
            public float[] Transform;
            public float Scale;
        }

        private readonly List<Part> _parts = new();
        private readonly GameVersions _version;
        private TitleCameraPath _camera;
        private NsbmdRenderModel _placeLike;
        private int _frame, _hoverAngle;
        private float _hover;
        private bool Platinum => _version == GameVersions.Platinum;
        private bool Sinnoh => _version is GameVersions.Platinum or GameVersions.Diamond or GameVersions.Pearl;

        public NsbmdRenderModel Model { get; private set; }
        public Dictionary<int, float[]> TextureMatrices { get; } = new();
        public Dictionary<int, string> TextureSwaps { get; } = new();
        public Dictionary<int, float> Fades { get; } = new();
        public Dictionary<int, (float r, float g, float b)> Colours { get; } = new();

        private TitleModelScene(GameVersions version)
        {
            _version = version;
            if (Sinnoh)
            {
                ((float X, float Y, float Z) eye, (float X, float Y, float Z) target, (float X, float Y, float Z) light) = Fixed(version);
                (float X, float Y, float Z) d = (target.X - eye.X, target.Y - eye.Y, target.Z - eye.Z);
                float length = MathF.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
                _lighting.SetLight(0, (d.X / length, d.Y / length, d.Z / length), (1, 1, 1));
                _lighting.SetLight(1, light, (1, 1, 1));
                return;
            }
            // Lights from SetCameraInitialPos. Light 0's +1.0 packs to -1.0 in 10 bits.
            _lighting.SetLight(0, (0, -1f, 0), (1, 1, 1));
            _lighting.SetLight(1, (0, 0.476807f, 0), (1, 1, 1));
        }

        public static TitleModelScene Load(GameVersions version)
        {
            try { return Read(version); }
            catch (Exception ex) when (AppLogger.Noted("TitleModelScene.Load", ex)) { return null; }
        }

        private static TitleModelScene Read(GameVersions version)
        {
            ScriptNarc narc = new ScriptNarc(DirNames.TitleScreenGraphics);
            if (!narc.Available) return null;
            TitleModelScene scene = new TitleModelScene(version);
            byte[] Member(int id) => id < 0 ? null : NitroBgCodec.Inflate(narc.Get(id));
            foreach ((int model, int joints, int slide, int swap, int colour) in TitleModelMembersFor(version))
            {
                byte[] bytes = Member(model);
                if (bytes == null) return null;
                NSBMD file;
                try { file = NSBMDLoader.LoadNSBMD(new MemoryStream(bytes)); }
                catch (Exception ex) when (AppLogger.Noted("TitleModelScene.Load", ex)) { return null; }
                if (file?.Models == null || file.Models.Length == 0) return null;
                ModelAssets.Dress(file, NSBUtils.GetTexturesFromTexturedNSBMD(bytes));
                float scale = file.Models[0].ModelScale;
                Part part = new Part
                {
                    File = file,
                    Joints = JointAnimation.Load(Member(joints)),
                    Slide = slide < 0 ? null : TextureSrtAnimation.Load(Member(slide)),
                    Swap = swap < 0 ? null : TexturePatternAnimation.Load(Member(swap)),
                    Colour = colour < 0 ? null : MaterialColourAnimation.Load(Member(colour)),
                    Transform = Mat4.Multiply(Place, Mat4.Scale(scale, scale, scale)),
                    Scale = scale,
                };
                part.SwapTextures = part.Swap == null ? null : MatrixSceneBuilder.SwapTextures(file, new[] { part.Swap }, "Title model");
                scene._parts.Add(part);
            }
            scene.Restart();
            return scene;
        }

        public void Restart()
        {
            _frame = _hoverAngle = 0;
            _hover = 0;
            _camera = Sinnoh ? null : new TitleCameraPath(_version);
            Build();
        }

        /// <summary>One game frame; the camera waits for the opening delay.</summary>
        public void Step()
        {
            _frame++;
            if (Platinum) Hover();
            else if (!Sinnoh && _frame > TitleScreenFrame.StartDelay) _camera.Step();
            Build();
        }

        public int Frame => _frame;

        // TitleScreen_Render: each offset adds to the last, so Giratina bobs 0 to 9 units down.
        private void Hover()
        {
            _hoverAngle = (_hoverAngle + 2) % 360;
            int degrees = _hoverAngle * 0xFFFF / 360 % 360;
            int sine = (int)MathF.Round(MathF.Sin(degrees * MathF.PI / 180f) * 4096f);
            _hover -= (int)(sine * 0.3) / 4096f;
        }

        private (float X, float Y, float Z) Eye => Sinnoh ? Fixed(_version).Eye : _camera.Eye;

        private (float X, float Y, float Z) Target => Sinnoh ? Fixed(_version).Target : TitleCameraPath.Target;

        private void Build()
        {
            List<(NSBMDModel, Func<int, NSBMDObject, float[]>, float[])> models = new();
            foreach (Part p in _parts)
            {
                NSBMDModel m = p.File.Models[0];
                int at = p.Joints == null ? 0 : _frame % Math.Max(1, p.Joints.FrameCount);
                Func<int, NSBMDObject, float[]> joints = p.Joints == null ? null : (o, part) => p.Joints.MatrixFor(o, at, part, m.ModelScale);
                models.Add((m, joints, Sinnoh ? Mat4.Multiply(Mat4.Translate(0, _hover, 0), Mat4.Scale(p.Scale, p.Scale, p.Scale)) : p.Transform));
            }
            (float X, float Y, float Z) eye = Eye, target = Target;
            _lighting.SetView((target.X - eye.X, target.Y - eye.Y, target.Z - eye.Z));
            Model = NsbmdGeometry.BuildModels(models, _placeLike, _lighting);
            _placeLike ??= Model;
            TextureMatrices.Clear(); TextureSwaps.Clear(); Fades.Clear(); Colours.Clear();
            for (int i = 0; i < _parts.Count; i++)
            {
                int from = i * NsbmdGeometry.SceneKeyStride, to = from + NsbmdGeometry.SceneKeyStride;
                ModelAnimationFrame.AddTextureMatrices(Model, _parts[i].Slide, _frame, TextureMatrices, from, to);
                ModelAnimationFrame.AddTextureSwaps(Model, _parts[i].Swap, _frame, TextureSwaps, from, to);
                ModelAnimationFrame.AddColours(Model, _parts[i].Colour, _frame, Fades, Colours, from, to);
                if (_parts[i].SwapTextures != null)
                    for (int k = 0; k < _parts[i].File.Models[0].Materials.Count; k++) Model.SwappableTextures[from + k] = _parts[i].SwapTextures;
            }
        }

        /// <summary>Camera in drawing space, for the orbit view.</summary>
        public ((float X, float Y, float Z) Target, float Yaw, float Pitch, float Distance) Camera()
        {
            (float X, float Y, float Z) Space((float X, float Y, float Z) p) => ((p.X - Model.Cx) * Model.Scale, (p.Y - Model.Cy) * Model.Scale, (p.Z - Model.Cz) * Model.Scale);
            (float X, float Y, float Z) target = Space(Target), eye = Space(Eye);
            float ox = eye.X - target.X, oy = eye.Y - target.Y, oz = eye.Z - target.Z;
            float distance = MathF.Sqrt(ox * ox + oy * oy + oz * oz);
            return (target, MathF.Atan2(-ox, oz) * 180f / MathF.PI, MathF.Asin(oy / distance) * 180f / MathF.PI, distance);
        }
    }
}
