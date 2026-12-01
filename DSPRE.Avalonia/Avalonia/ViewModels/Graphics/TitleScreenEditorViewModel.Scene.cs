using System;
using Avalonia.Media.Imaging;
using DSPRE.Avalonia.Gl;
using DSPRE.Screens;

namespace DSPRE.Avalonia.ViewModels.Graphics
{
    public partial class TitleScreenEditorViewModel
    {
        private TitleModelScene _scene;
        private RomInfo.GameVersions? _sceneVersion, _startLineVersion;

        /// <summary>Raised each frame so the view redraws the 3D scene.</summary>
        public event Action SceneChanged;

        public TitleModelScene Scene => _scene;

        private Bitmap _startLine;
        public Bitmap StartLine { get => _startLine; private set => Set(ref _startLine, value); }

        private bool _startLineShown;
        public bool StartLineShown
        {
            get => _startLineShown;
            private set { if (Set(ref _startLineShown, value)) { OnPropertyChanged(nameof(StartLineOnTop)); OnPropertyChanged(nameof(StartLineOnBottom)); } }
        }

        // DP and Platinum print PRESS START on the top screen, HGSS TOUCH TO START on the bottom.
        public bool StartLineOnTop => StartLineShown && IsSinnoh;
        public bool StartLineOnBottom => StartLineShown && !IsSinnoh;

        private void RebuildScene()
        {
            if (_sceneVersion != _graphics.Version)
            {
                _scene = TitleModelScene.Load(_graphics.Version);
                _sceneVersion = _graphics.Version;
            }
            if (_startLineVersion != _graphics.Version)
            {
                byte[] line = GameTextScreens.TitleStartOverlay(_graphics.Version);
                StartLine = line == null ? null : ImageConverter.FromRgba(line, 256, 192);
                _startLineVersion = _graphics.Version;
            }
            ShowScene();
        }

        private void StepScene()
        {
            Guard(() => _scene?.Step());
            ShowScene();
        }

        private void Guard(Action step)
        {
            try { step(); }
            catch (Exception ex)
            {
                AppLogger.WarnOnce("TitleScreenEditorViewModel.Scene", ex);
                _scene = null;
            }
        }

        private void ShowScene()
        {
            StartLineShown = TitleScreenFrame.StartLineShown(IsSinnoh, _scene?.Frame ?? 0);
            SceneChanged?.Invoke();
        }
    }
}
