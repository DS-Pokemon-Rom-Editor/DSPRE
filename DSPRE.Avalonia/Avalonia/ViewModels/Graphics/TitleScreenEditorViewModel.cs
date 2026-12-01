using DSPRE.Avalonia;
using DSPRE.Avalonia.Data;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel;
using Avalonia.Media;
using DSPRE.ROMFiles;
using System.IO;
using System.Runtime.CompilerServices;
using AvaBitmap = Avalonia.Media.Imaging.Bitmap;

namespace DSPRE.Avalonia.ViewModels.Graphics
{
    public partial class TitleScreenEditorViewModel : INotifyPropertyChanged, DSPRE.Editors.IEditorWithUnsavedChanges, ISupportsUndo, IScreenPreviewSource, IDetachable
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        private bool Set<T>(ref T f, T v, [CallerMemberName] string n = null)
        { if (Equals(f, v)) return false; f = v; OnPropertyChanged(n); return true; }

        private readonly TitleScreenGraphics _graphics = new();
        public bool GraphicsAvailable => _graphics.Available;

        // 0 = HeartGold or Diamond, 1 = SoulSilver or Pearl; both are in the same archive.
        private int _selectedTabIndex = RomInfo.GameVersion is RomInfo.GameVersions.HeartGold or RomInfo.GameVersions.Diamond ? 0 : 1;

        public string[] VersionNames { get; } = IsSinnoh ? new[] { "Diamond", "Pearl" } : new[] { "HeartGold", "SoulSilver" };
        public int SelectedTabIndex
        {
            get => _selectedTabIndex;
            set
            {
                if (!Set(ref _selectedTabIndex, value)) return;
                _graphics.Version = IsSinnoh ? (value == 0 ? RomInfo.GameVersions.Diamond : RomInfo.GameVersions.Pearl)
                                             : value == 0 ? RomInfo.GameVersions.HeartGold : RomInfo.GameVersions.SoulSilver;
                RefreshPreviews();
            }
        }

        private AvaBitmap _logoPreview, _backgroundPreview, _copyrightPreview;
        public AvaBitmap LogoPreview { get => _logoPreview; private set { if (Set(ref _logoPreview, value)) OnPropertyChanged(nameof(PiecePreview)); } }
        public AvaBitmap BackgroundPreview { get => _backgroundPreview; private set { if (Set(ref _backgroundPreview, value)) OnPropertyChanged(nameof(PiecePreview)); } }
        public AvaBitmap CopyrightPreview { get => _copyrightPreview; private set { if (Set(ref _copyrightPreview, value)) OnPropertyChanged(nameof(PiecePreview)); } }

        public string[] Pieces { get; } = IsSinnoh ? new[] { "Top screen border", "Logo", "Copyright text", "Logo colours" }
                                                   : new[] { "Background", "Logo", "Copyright text", "Colours", "Glow" };

        public static bool IsPlatinum => RomInfo.GameFamily == RomInfo.GameFamilies.Plat;
        public static bool IsSinnoh => IsPlatinum || RomInfo.GameFamily == RomInfo.GameFamilies.DP;
        public bool HasVersions => !IsPlatinum;

        private AvaBitmap _bottomPreview;
        /// <summary>The DP or Platinum bottom screen border.</summary>
        public AvaBitmap BottomPreview { get => _bottomPreview; private set => Set(ref _bottomPreview, value); }

        // DP and Platinum draw the copyright in front of the 3D model.
        public AvaBitmap CopyrightOverlay => IsSinnoh ? CopyrightPreview : null;
        public string ColoursTip => IsSinnoh ? null : "B background, L logo, C copyright text. An orange bar marks a glowing colour.";

        private int _pieceIndex = 1;
        public int PieceIndex
        {
            get => _pieceIndex;
            set
            {
                if (value < 0 || !Set(ref _pieceIndex, value)) return;
                OnPropertyChanged(nameof(PieceName)); OnPropertyChanged(nameof(PiecePreview));
                OnPropertyChanged(nameof(PieceIsImage)); OnPropertyChanged(nameof(PieceIsColours)); OnPropertyChanged(nameof(ShowsColourOwners)); OnPropertyChanged(nameof(PieceIsGlow));
            }
        }

        public string PieceName => Pieces[_pieceIndex];
        public bool PieceIsImage => _pieceIndex < 3;
        public bool PieceIsColours => _pieceIndex == 3;
        public bool ShowsColourOwners => PieceIsColours && HasGlow;
        public AvaBitmap PiecePreview => _pieceIndex switch { 0 => BackgroundPreview, 1 => LogoPreview, 2 => CopyrightPreview, _ => null };

        private string _statusText = string.Empty;
        public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

        /// <summary>True while imports for either version, or the shared copyright, wait to be saved.</summary>
        public bool HasChanges => _graphics.HasChanges;

        public TitleScreenEditorViewModel()
        {
            RefreshPreviews();
            _saved = AppEvents.WhenSaved(() => { _graphics.Reread(); RefreshPreviews(); }, RomInfo.DirNames.TitleScreenGraphics);
            _graphics.Pending.Changed += () => { OnPropertyChanged(nameof(CanUndo)); OnPropertyChanged(nameof(CanRedo)); OnPropertyChanged(nameof(HasChanges)); OnPropertyChanged(nameof(HasUnsavedChanges)); };
        }

        private readonly IDisposable _saved;

        public void Detach() => _saved?.Dispose();

        public bool CanUndo => _graphics.Pending.CanUndo;
        public bool CanRedo => _graphics.Pending.CanRedo;
        public void Undo() { _graphics.Pending.Undo(); RefreshPreviews(); }
        public void Redo() { _graphics.Pending.Redo(); RefreshPreviews(); }

        // Each import is one pending step until Save.
        private string Imported(Func<string> import)
        {
            string error = _graphics.Pending.Import(import);
            if (error == null) RefreshPreviews();
            return error;
        }

        private void RefreshPreviews()
        {
            if (!GraphicsAvailable)
            {
                LogoPreview = BackgroundPreview = CopyrightPreview = null;
                StatusText = "Title screen graphics aren't available for this ROM.";
                OnPropertyChanged(nameof(HasChanges)); OnPropertyChanged(nameof(HasUnsavedChanges));
                return;
            }
            RawImage logo = _graphics.ComposeLogo();
            RawImage background = _graphics.ComposeBackground();
            RawImage copyright = _graphics.ComposeCopyright();
            LogoPreview = ImageConverter.ToAvaloniaBitmap(logo);
            BackgroundPreview = ImageConverter.ToAvaloniaBitmap(background);
            CopyrightPreview = ImageConverter.ToAvaloniaBitmap(copyright);
            BottomPreview = IsSinnoh ? ImageConverter.ToAvaloniaBitmap(_graphics.ComposeBottomBorder()) : null;
            OnPropertyChanged(nameof(CopyrightOverlay));
            TitleScreenFit fit = HasGlow ? Fit() : null;
            try
            {
                _uses = fit == null ? null : new[] { TitleScreenFit.Piece.Background, TitleScreenFit.Piece.Logo, TitleScreenFit.Piece.Copyright }
                    .Select(p => fit.Uses(p, _graphics.Version)).ToArray();
            }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenEditorViewModel.Uses", ex)) { _uses = null; }
            LoadGlow();
            BuildSwatches();
            RebuildFrame();
            _slots = _frame?.RestingSlots() ?? _graphics.TopScreenSlots();
            ShowColour(-1);
            StatusText = (logo == null || background == null || copyright == null)
                ? "Couldn't decode the current title screen graphics." : string.Empty;
            OnPropertyChanged(nameof(HasChanges)); OnPropertyChanged(nameof(HasUnsavedChanges));
            Changed?.Invoke();
        }

        public event Action Changed;

        public IDisposable DrawScope() => GameTextScreens.UseTitle(_graphics);

        /// <summary>Undoes every import made this session (either version's logo/background/palette, and
        /// the shared copyright), restoring each touched archive member to what it was when this editor
        /// was opened. Does not touch anything not edited this session.</summary>
        // Imports land in the unpacked archive at once; Save keeps them, Discard or closing without saving puts the old bytes back.
        public bool HasUnsavedChanges => HasChanges;
        public string UnsavedChangesDescription => "Title screen";
        public void SaveChanges() { _graphics.AcceptAll(); OnPropertyChanged(nameof(HasChanges)); OnPropertyChanged(nameof(HasUnsavedChanges)); SaveNotice.Saved(UnsavedChangesDescription); }
        public void DiscardChanges() => RevertChanges();

        public void RevertChanges()
        {
            _graphics.RevertAll();
            RefreshPreviews();
        }

        public DSPRE.Graphics.GraphicAssets.Indexed PieceForPainting() => PieceIsImage ? _graphics.PieceForPainting(_pieceIndex) : null;

        public string ImportPainted(int piece, DSPRE.Graphics.GraphicAssets.Indexed art, byte[] pixels, uint[] colours)
            => Imported(() => _graphics.ImportPainted(piece, art, pixels, colours));

        public string ExportLogo(string pngPath) => SavePng(_graphics.ComposeLogo(), pngPath);
        public string ExportBackground(string pngPath) => SavePng(_graphics.ComposeBackground(), pngPath);
        public string ExportCopyright(string pngPath) => SavePng(_graphics.ComposeCopyright(), pngPath);

        public string ImportPalette(string nclrPath)
        {
            byte[] bytes;
            try { bytes = PlainFiles.ReadBytes(nclrPath); }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenEditorViewModel.ImportPalette", ex)) { return ex.Message; }
            return Imported(() => _graphics.ImportPaletteRaw(bytes));
        }

        public string ExportPalette(string nclrPath)
        {
            byte[] bytes = _graphics.ExportPaletteRaw();
            if (bytes == null) return "Couldn't read the current palette.";
            try { PlainFiles.WriteBytes(nclrPath, bytes); return null; }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenEditorViewModel.ExportPalette", ex)) { return ex.Message; }
        }

        public ObservableCollection<BottomScreenSwatch> Swatches { get; } = new ObservableCollection<BottomScreenSwatch>();

        private void BuildSwatches()
        {
            Swatches.Clear();
            ushort[] colours = NitroBgCodec.ReadColours(_graphics.ExportPaletteRaw());
            (string Mark, string Name)[] owners = Owners(colours.Length);
            for (int i = 0; i < colours.Length; i++)
            {
                (byte r, byte g, byte b) = NitroBgCodec.Colour(colours[i]);
                uint argb = 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;
                bool glows = HasGlow && _graphics.Glow.Glows(i);
                string tip = $"Colour {i}" + (owners[i].Name == null ? "" : ", " + owners[i].Name) + (glows ? ", glows" : "");
                Swatches.Add(new BottomScreenSwatch { At = i, Argb = argb, Fill = new SolidColorBrush(Color.FromUInt32(argb)), Tip = tip, Mark = owners[i].Mark, Glows = glows });
            }
        }

        // Pixels per colour of each HGSS piece, indexed by TitleScreenFit.Piece.
        private int[][] _uses;

        // Which piece shows each colour; HGSS pieces share one palette.
        private (string Mark, string Name)[] Owners(int count)
        {
            (string, string)[] owners = new (string, string)[count];
            if (_uses == null) return owners;
            foreach ((TitleScreenFit.Piece piece, string mark, string name) in new[] { (TitleScreenFit.Piece.Background, "B", "background"),
                         (TitleScreenFit.Piece.Logo, "L", "logo"), (TitleScreenFit.Piece.Copyright, "C", "copyright text") })
            {
                int[] uses = _uses[(int)piece];
                for (int i = 1; i < count && i < uses.Length; i++)
                    if (uses[i] > 0) owners[i] = owners[i].Item1 == null ? (mark, name) : (owners[i].Item1 + mark, owners[i].Item2 + " and " + name);
            }
            return owners;
        }

        private short[] _slots;
        private AvaBitmap _highlight;
        /// <summary>Dims the top screen except pixels in the hovered colour.</summary>
        public AvaBitmap Highlight { get => _highlight; private set => Set(ref _highlight, value); }

        public void ShowColour(int at)
        {
            if (at < 0 || _slots == null) { Highlight = null; return; }
            RawImage overlay = new RawImage(TitleScreenGraphics.LogoWidth, TitleScreenGraphics.LogoHeight);
            for (int i = 0; i < _slots.Length; i++)
                if (_slots[i] != at) overlay.Bgra[i * 4 + 3] = 190;
            Highlight = ImageConverter.ToAvaloniaBitmap(overlay);
        }

        public uint ColourAt(int at) => at >= 0 && at < Swatches.Count ? Swatches[at].Argb : 0xFF000000u;

        /// <summary>One undo step per popup (it passes itself as group).</summary>
        public void SetColour(int at, uint argb, object group)
        {
            string error = _graphics.SetColour(at, argb, group);
            if (error != null) { StatusText = error; return; }
            RefreshPreviews();
        }

        private static string SavePng(DSPRE.RawImage raw, string path)
        {
            if (raw == null) return "Couldn't decode this image.";
            try { ImageConverter.ToAvaloniaBitmap(raw).Save(path, global::Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default); return null; }
            catch (Exception ex) when (AppLogger.Noted("TitleScreenEditorViewModel.SavePng", ex)) { return ex.Message; }
        }
    }
}
