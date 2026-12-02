using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Avalonia.Media.Imaging;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.Graphics
{
    public partial class BtxEditorViewModel
    {
        private static readonly string[] SequenceFacings = { "Up", "Down", "Left", "Right" };
        private const int PauseBeforeReplay = 30;

        private readonly Dictionary<int, HgssOverworldDisplay.FrameMap> _frameMaps = new();
        private HgssOverworldDisplay.FrameMap _frameMap;
        private int[] _picturePositions = Array.Empty<int>();
        private int _tick;

        public ObservableCollection<FacingPreview> ExtraAnimations { get; } = new();
        public bool HasExtraAnimations => ExtraAnimations.Count > 0;

        // HGSS plays the setup's animations through its frame map, one unit per 30 Hz tick
        private bool AddGameAnimations(double width, double height)
        {
            _frameMap = null;
            if (!HasHgssDisplay || _btxData == null || _pictures.Count == 0) return false;
            int d = HgssOverworldDisplay.DrawingOf(SelectedProperties);
            if (d >= _hgss.Drawings.Count) return false;
            HgssOverworldDisplay.Drawing drawing = _hgss.Drawings[d];
            if (drawing.FrameMapMember < 0 || drawing.Sequences.Count == 0) return false;
            if (!_frameMaps.TryGetValue(drawing.FrameMapMember, out HgssOverworldDisplay.FrameMap map))
            {
                try { map = HgssOverworldDisplay.ReadFrameMap(drawing.FrameMapMember); }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException)
                {
                    AppLogger.WarnOnce("BtxEditorViewModel.FrameMap", ex);
                    return false;
                }
                _frameMaps[drawing.FrameMapMember] = map;
            }
            _frameMap = map;
            _picturePositions = OverworldSprites.PicturePositions(_btxData);

            List<FacingPreview> first = new List<FacingPreview>();
            for (int i = 0; i < drawing.Sequences.Count; i++)
            {
                HgssOverworldDisplay.Sequence s = drawing.Sequences[i];
                string label = i < 4 ? SequenceFacings[i] : $"{SequenceFacings[i % 4]} {i / 4 + 1}";
                FacingPreview preview = new FacingPreview
                {
                    Label = label, Facing = i, Width = width, Height = height, HasWalking = s.End > s.Start,
                    MovingTip = s.Loops ? "Looping" : "Played once", Sequence = s,
                };
                if (i < 4) first.Add(preview);
                else ExtraAnimations.Add(preview);
            }
            foreach (int i in new[] { 1, 0, 2, 3 })
                if (i < first.Count) Facings.Add(first[i]);
            return true;
        }

        private void ShowGameFrame(FacingPreview f)
        {
            if (f.Sequence is not HgssOverworldDisplay.Sequence s) return;
            int span = s.End - s.Start + 1;
            f.Looking = GamePicture(s.Start);
            if (span <= 0) return;
            int time = s.Loops ? _tick % span : Math.Min(_tick % (span + PauseBeforeReplay), span - 1);
            if (f.HasWalking) f.Walking = GamePicture(s.Start + time);
        }

        private Bitmap GamePicture(int time)
        {
            int texture = _frameMap.TextureAt(time);
            return texture >= 0 && texture < _picturePositions.Length ? PictureAt(_picturePositions[texture]) : null;
        }
    }
}
