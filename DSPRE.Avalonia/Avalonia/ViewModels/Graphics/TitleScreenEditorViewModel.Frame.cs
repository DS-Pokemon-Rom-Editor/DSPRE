using System;
using System.Collections.Generic;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using DSPRE.Screens;

namespace DSPRE.Avalonia.ViewModels.Graphics
{
    public partial class TitleScreenEditorViewModel
    {
        private TitleScreenFrame _frame;
        private SinnohTitleFrame _sinnohTop;
        private const int SinnohPlaySteps = 65;
        private int[] _glowSteps;
        private DispatcherTimer _timer;
        private int _tick, _shownFade = -1, _shownGlow = -1;
        private bool _intro;
        private readonly WriteableBitmap[] _frames = new WriteableBitmap[2];
        private int _next;

        public bool HasGlow => !IsSinnoh;

        private WriteableBitmap _topScreen;
        public WriteableBitmap TopScreen { get => _topScreen; private set => Set(ref _topScreen, value); }

        private void RebuildFrame()
        {
            _frame = HasGlow ? _graphics.Frame(_graphics.Glow) : null;
            _sinnohTop = HasGlow ? null : _graphics.SinnohFrame();
            _glowSteps = _frame?.Glow.Steps() ?? Array.Empty<int>();
            (_shownFade, _shownGlow) = (-1, -1);
            DrawFrame();
            RebuildScene();
        }

        private bool _attached, _animate, _playingOnce;
        private const int TitleLogicPerSecond = 30;

        /// <summary>Keeps the glow, models and camera running.</summary>
        public bool Animate
        {
            get => _animate;
            set { if (Set(ref _animate, value)) UpdateTimer(); }
        }

        public void StartPreview()
        {
            _attached = true;
            _startLineVersion = null;
            RebuildScene();
            UpdateTimer();
        }

        public void StopPreview() { _attached = false; UpdateTimer(); }

        private void UpdateTimer()
        {
            bool run = _attached && (_animate || _playingOnce);
            if (run && _timer == null)
            {
                _timer = new DispatcherTimer(TimeSpan.FromSeconds(1.0 / TitleLogicPerSecond), DispatcherPriority.Render, (_, _) => Tick());
                _timer.Start();
            }
            else if (!run && _timer != null)
            {
                _timer.Stop();
                _timer = null;
            }
        }

        private void Tick()
        {
            _tick++;
            DrawFrame();
            StepScene();
            bool done = HasGlow ? !_intro : _scene == null || _scene.Frame >= SinnohPlaySteps;
            if (_playingOnce && done) { _playingOnce = false; UpdateTimer(); }
        }

        public TitleScreenFit Fit() => _graphics.Fit(_graphics.Glow);

        public byte[] Screen(TitleScreenFit.Piece piece, IReadOnlyDictionary<int, byte[]> files, RomInfo.GameVersions version, int glowStep)
        {
            if (HasGlow) return _graphics.Frame(_graphics.Glow, files, version)?.Render(TitleScreenFrame.FadeFrames, glowStep);
            return piece == TitleScreenFit.Piece.Copyright ? _graphics.SinnohBottom(files, version) : _graphics.SinnohFrame(files, version)?.Render();
        }

        // HGSS versions share the logo layout and copyright; Diamond and Pearl share all layouts.
        public RomInfo.GameVersions[] VersionsOf(TitleScreenFit.Piece piece) =>
            IsPlatinum ? new[] { RomInfo.GameVersions.Platinum }
            : IsSinnoh ? new[] { RomInfo.GameVersions.Diamond, RomInfo.GameVersions.Pearl }
            : piece == TitleScreenFit.Piece.Background ? new[] { _graphics.Version } : new[] { RomInfo.GameVersions.HeartGold, RomInfo.GameVersions.SoulSilver };

        public string ApplyPlan(TitleScreenFit.Plan plan) => Imported(() => _graphics.ApplyFit(plan));

        /// <summary>Restarts the logo blend and glow.</summary>
        public void PlayIntro()
        {
            _tick = 0;
            _intro = HasGlow;
            _playingOnce = true;
            DrawFrame();
            Guard(() => _scene?.Restart());
            ShowScene();
            UpdateTimer();
        }

        private void DrawFrame()
        {
            if (_sinnohTop != null)
            {
                if (_shownFade < 0) ShowTop(_sinnohTop.Render());
                _shownFade = 0;
                return;
            }
            if (_frame == null) { TopScreen = null; return; }
            int fade = _intro ? TitleScreenFrame.FadeAt(_tick) : TitleScreenFrame.FadeFrames;
            if (fade == TitleScreenFrame.FadeFrames) _intro = false;
            int glow = _glowSteps.Length == 0 ? 0 : _glowSteps[_tick % _glowSteps.Length];
            if (fade == _shownFade && glow == _shownGlow) return;
            (_shownFade, _shownGlow) = (fade, glow);
            ShowTop(_frame.Render(fade, glow));
        }

        private void ShowTop(byte[] rgba)
        {
            // Alternate two bitmaps so the Image redraws.
            WriteableBitmap target = _frames[_next] ??= new WriteableBitmap(
                new global::Avalonia.PixelSize(TitleScreenFrame.Width, TitleScreenFrame.Height), new global::Avalonia.Vector(96, 96),
                PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            _next ^= 1;
            using (ILockedFramebuffer fb = target.Lock())
                System.Runtime.InteropServices.Marshal.Copy(rgba, 0, fb.Address, rgba.Length);
            TopScreen = target;
        }
    }
}
