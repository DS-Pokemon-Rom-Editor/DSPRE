using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using DSPRE.ROMFiles;
using DSPRE.Screens;

namespace DSPRE.Avalonia.ViewModels.Graphics
{
    public partial class TitleScreenEditorViewModel
    {
        private PendingArchiveWrites.Target _glowTarget;
        private bool _loadingGlow;

        public bool PieceIsGlow => _pieceIndex == 4;
        public bool CanEditGlow => _glowTarget != null;
        private string _glowWhyNot;
        private bool _glowChecked;
        public string GlowWhyNot
        {
            get
            {
                if (!_glowChecked) (_glowWhyNot, _glowChecked) = (HasGlow ? TitleGlowCode.WhyNot() : null, true);
                return _glowWhyNot;
            }
        }
        public TitleGlow Glow => _graphics.Glow;

        public ObservableCollection<GlowRowToggle> GlowRows { get; } = new();

        private void LoadGlow()
        {
            if (!HasGlow) return;
            if (_glowTarget == null && GlowWhyNot == null)
            {
                byte[] onDisk = TitleGlowCode.FileBytes();
                _glowTarget = new PendingArchiveWrites.Target("glow", () => onDisk, bytes => { TitleGlowCode.WriteFile(bytes); onDisk = bytes; });
            }
            _graphics.Glow = _glowTarget != null && _graphics.Pending.Read(_glowTarget) is byte[] bytes ? TitleGlowCode.FromBytes(bytes) : TitleGlow.Shipped;
            _loadingGlow = true;
            if (GlowRows.Count == 0)
                for (int row = 0; row < 16; row++) GlowRows.Add(new GlowRowToggle(row, () => SetRows()));
            foreach (GlowRowToggle t in GlowRows) t.IsOn = (Glow.Rows >> t.Row & 1) != 0;
            _loadingGlow = false;
            foreach (string name in new[] { nameof(GlowRed), nameof(GlowGreen), nameof(GlowBlue), nameof(GlowBrush), nameof(GlowDivisor),
                                            nameof(GlowFramesUp), nameof(GlowPause), nameof(GlowStrongest), nameof(GlowNote), nameof(CanEditGlow) })
                OnPropertyChanged(name);
        }

        private void SetGlow(TitleGlow glow)
        {
            if (_loadingGlow || _glowTarget == null || glow == Glow) return;
            byte[] bytes = TitleGlowCode.ToBytes(glow, _graphics.Pending.Read(_glowTarget));
            if (bytes == null)
            {
                StatusText = "Glowing colours must fit in 8 rows next to each other.";
                LoadGlow();
                return;
            }
            _graphics.Pending.Import(() => { _graphics.Pending.Stage(_glowTarget, bytes); return null; });
            RefreshPreviews();
        }

        private void SetRows() => SetGlow(Glow with { Rows = GlowRows.Where(t => t.IsOn).Sum(t => 1 << t.Row) });

        public int GlowRed { get => Glow.Target & 0x1F; set => SetGlow(Glow with { Target = (ushort)(Glow.Target & ~0x1F | Math.Clamp(value, 0, 31)) }); }
        public int GlowGreen { get => Glow.Target >> 5 & 0x1F; set => SetGlow(Glow with { Target = (ushort)(Glow.Target & ~0x3E0 | Math.Clamp(value, 0, 31) << 5) }); }
        public int GlowBlue { get => Glow.Target >> 10 & 0x1F; set => SetGlow(Glow with { Target = (ushort)(Glow.Target & ~0x7C00 | Math.Clamp(value, 0, 31) << 10) }); }

        public IBrush GlowBrush
        {
            get
            {
                (byte r, byte g, byte b) = NitroBgCodec.Colour(Glow.Target);
                return new SolidColorBrush(Color.FromRgb(r, g, b));
            }
        }

        public int GlowDivisor { get => Glow.Divisor; set => SetGlow(Glow with { Divisor = Math.Clamp(value, Math.Max(1, Glow.Peak + 1), 255) }); }

        // The glow runs one step past the peak, so peak + 1 can't be more than the divisor.
        public int GlowFramesUp { get => Glow.Peak + 1; set => SetGlow(Glow with { Peak = Math.Clamp(value, 1, Glow.Divisor) - 1 }); }

        public int GlowPause { get => Glow.Pause + 1; set => SetGlow(Glow with { Pause = Math.Clamp(value, 1, 256) - 1 }); }

        public string GlowStrongest => $"{(Glow.Peak + 1) * 100 / Math.Max(1, Glow.Divisor)}%";

        public string GlowNote
        {
            get
            {
                if (_uses == null) return "";
                string Line(TitleScreenFit.Piece piece, string name)
                {
                    int[] uses = _uses[(int)piece];
                    int used = Enumerable.Range(1, 255).Count(s => uses[s] > 0), glowing = Enumerable.Range(1, 255).Count(s => uses[s] > 0 && Glow.Glows(s));
                    return $"{name}: {glowing} of {used} colours glow.";
                }
                return string.Join("\n", Line(TitleScreenFit.Piece.Background, "Background"), Line(TitleScreenFit.Piece.Logo, "Logo"),
                                   Line(TitleScreenFit.Piece.Copyright, "Copyright text"));
            }
        }
    }

    public sealed class GlowRowToggle : INotifyPropertyChanged
    {
        private readonly Action _changed;
        private bool _on;

        public GlowRowToggle(int row, Action changed) => (Row, _changed) = (row, changed);

        public event PropertyChangedEventHandler PropertyChanged;
        public int Row { get; }
        public string Label => $"{Row * 16}-{Row * 16 + 15}";

        public bool IsOn
        {
            get => _on;
            set
            {
                if (_on == value) return;
                _on = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOn)));
                _changed();
            }
        }
    }
}
