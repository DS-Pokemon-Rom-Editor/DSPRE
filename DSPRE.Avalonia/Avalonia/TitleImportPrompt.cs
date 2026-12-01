using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DSPRE.Avalonia.Data;
using DSPRE.ROMFiles;
using DSPRE.Screens;
using Piece = DSPRE.Screens.TitleScreenFit.Piece;

namespace DSPRE.Avalonia
{
    /// <summary>Previews a title import, and the glow on HGSS.</summary>
    public sealed class TitleImportPrompt
    {
        private readonly TitleScreenFit _fit;
        private readonly Piece _piece;
        private readonly byte[] _rgba, _before;
        private readonly Func<IReadOnlyDictionary<int, byte[]>, RomInfo.GameVersions, int, byte[]> _screen;
        private readonly RomInfo.GameVersions[] _versions;
        private readonly TitleGlow _glow;
        private readonly TileFitPanel _fitPanel = new TileFitPanel();
        private readonly Image _main = new Image { Stretch = Stretch.Uniform };
        private readonly ToggleButton _showAfter;
        private readonly CheckBox _brightest = new CheckBox { Content = "Glow at its brightest" };
        private readonly ComboBox _from = new ComboBox { MinWidth = 140 };
        private readonly NumericUpDown _take = new NumericUpDown { Minimum = 0, Maximum = 255, Value = 0, Increment = 1, FormatString = "0", MinWidth = 110 };
        private readonly TextBlock _glowNote = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _lostNote = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly WrapPanel _lost = new WrapPanel();
        private readonly WrapPanel _cards = new WrapPanel();
        private readonly Button _import = new Button { Content = "Import" };
        private readonly DispatcherTimer _redraw = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        private readonly List<Piece> _donors;
        private TitleScreenFit.Plan _plan;
        private byte[] _after;

        private static string Name(Piece p, TitleGlow glow) =>
            p switch { Piece.Background => glow == null ? "Top screen border" : "Background", Piece.Logo => "Logo", _ => "Copyright text" };

        private TitleImportPrompt(TitleScreenFit fit, Piece piece, byte[] rgba, TitleGlow glow, RomInfo.GameVersions[] versions,
                                  Func<IReadOnlyDictionary<int, byte[]>, RomInfo.GameVersions, int, byte[]> screen)
        {
            (_fit, _piece, _rgba, _glow, _versions, _screen) = (fit, piece, rgba, glow, versions, screen);
            _before = fit.Picture(piece);
            _showAfter = TileFitPanel.BeforeAfter(ShowAll);
            _donors = glow == null ? new List<Piece>() : Enum.GetValues<Piece>().Where(p => TitleScreenFit.CanTake(piece, p)).ToList();
            _brightest.IsVisible = glow != null;
            _from.ItemsSource = new[] { "Nothing" }.Concat(_donors.Select(p => Name(p, glow))).ToList();
            _from.SelectedIndex = 0;
            RenderOptions.SetBitmapInterpolationMode(_main, BitmapInterpolationMode.None);
        }

        /// <summary>Returns the plan to write, or null when cancelled.</summary>
        /// <param name="glow">Null where the game has no glow.</param>
        /// <param name="screen">Draws a version's screen from the plan's files at a glow step.</param>
        public static async Task<TitleScreenFit.Plan> AskAsync(Window owner, TitleScreenFit fit, Piece piece, string path, TitleGlow glow,
            RomInfo.GameVersions[] versions, Func<IReadOnlyDictionary<int, byte[]>, RomInfo.GameVersions, int, byte[]> screen)
        {
            string title = "Import " + Name(piece, glow).ToLowerInvariant();
            if (await TileFitPanel.ReadPictureAsync(path, title) is not (byte[] rgba, int w, int h)) return null;
            if (w != 256 || h != 192)
            {
                await DialogHelper.ShowErrorAsync($"That picture is {w} by {h}. It needs 256 by 192.", title, owner);
                return null;
            }
            return await new TitleImportPrompt(fit, piece, rgba, glow, versions, screen).ShowAsync(owner, title);
        }

        private async Task<TitleScreenFit.Plan> ShowAsync(Window owner, string title)
        {
            bool imported = false;
            Window win = new Window { Title = title, Width = 1180, Height = 800, WindowStartupLocation = WindowStartupLocation.CenterOwner, MinWidth = 900, MinHeight = 500 };
            _import.Click += (_, _) => { imported = true; win.Close(); };
            Button cancel = new Button { Content = "Cancel", IsCancel = true };
            cancel.Click += (_, _) => win.Close();
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 6, Margin = new global::Avalonia.Thickness(0, 10, 0, 0) };
            buttons.Children.Add(_import);
            buttons.Children.Add(cancel);

            StackPanel left = new StackPanel { Spacing = 6 };
            left.Children.Add(new Viewbox { Stretch = Stretch.Uniform, MaxWidth = 512, Child = new Border { Background = Brushes.Black, Child = _main } });
            _fitPanel.ShowNewChanged += ShowAll;
            _fitPanel.MergeChanged += Refit;
            _fitPanel.KeepChanged += Refit;
            left.Children.Add(_fitPanel.View);

            StackPanel take = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = _donors.Count > 0 };
            take.Children.Add(new TextBlock { Text = "Take colours from", VerticalAlignment = VerticalAlignment.Center });
            take.Children.Add(_from);
            take.Children.Add(_take);
            _from.SelectionChanged += (_, _) => Refit();
            _take.ValueChanged += (_, _) => Refit();

            StackPanel right = new StackPanel { Spacing = 6 };
            right.Children.Add(new TextBlock { Text = Name(_piece, _glow), FontWeight = FontWeight.SemiBold });
            right.Children.Add(_showAfter);
            right.Children.Add(_fitPanel.ColoursView);
            right.Children.Add(take);
            right.Children.Add(_lostNote);
            right.Children.Add(_lost);
            right.Children.Add(_glowNote);

            Grid top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 16 };
            Grid.SetColumn(right, 1);
            top.Children.Add(left);
            top.Children.Add(right);
            StackPanel all = new StackPanel { Spacing = 12 };
            all.Children.Add(top);
            StackPanel screens = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new global::Avalonia.Thickness(0, 12, 0, 0) };
            string screen = _glow == null && _piece == Piece.Copyright ? "Bottom screen in game" : "Top screen in game";
            screens.Children.Add(new TextBlock { Text = screen, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            _brightest.IsCheckedChanged += (_, _) => _redraw.Start();
            screens.Children.Add(_brightest);
            right.Children.Add(screens);
            right.Children.Add(_cards);
            ScrollViewer scroll = new ScrollViewer { Content = all };
            DockPanel body = DialogSizing.Body(scroll, buttons);
            body.Margin = new global::Avalonia.Thickness(16);
            win.Content = body;
            DialogSizing.Grow(win, scroll);

            _redraw.Tick += (_, _) =>
            {
                _redraw.Stop();
                _after = _plan?.Fits == true ? _fit.Picture(_piece, _plan.Files) : null;
                ShowAll();
            };
            Refit();
            await win.ShowDialog(owner);
            _redraw.Stop();
            return imported && _plan?.Fits == true ? _plan : null;
        }

        private void Refit()
        {
            int pick = _from.SelectedIndex;
            Piece from = pick > 0 ? _donors[pick - 1] : _piece;
            int take = pick > 0 ? (int)(_take.Value ?? 0) : 0;
            _take.IsEnabled = pick > 0;
            _plan = _fit.Make(_piece, _rgba, 256, 192, _fitPanel.Merge, _fitPanel.Keep, from, take);
            string why = _plan.Why ?? $"Fits, with {Plural.Of(_plan.Room - _plan.Need, "tile")} to spare.";
            _fitPanel.Show(_plan.Need, _plan.Room, _plan.Merged, why);
            _fitPanel.ShowColours(_plan.NewColours, _plan.Swaps, _plan.CanKeep);
            _glowNote.Text = _plan.Fits ? GlowLine() : "";
            _lostNote.Text = _plan.Lost.Count == 0 ? "" : $"{Name(from, _glow)} loses {Plural.Of(_plan.Lost.Count, "colour")}. Each pair shows a colour and its replacement.";
            _lostNote.IsVisible = _lost.IsVisible = _plan.Lost.Count > 0;
            _glowNote.IsVisible = _glowNote.Text.Length > 0;
            _lost.Children.Clear();
            foreach ((ushort colour, ushort shown, int pixels) in _plan.Lost.OrderByDescending(l => l.Pixels).Take(24))
                _lost.Children.Add(LostChip(colour, shown, pixels));
            _import.IsEnabled = _plan.Fits;
            ToolTip.SetTip(_import, _plan.Fits ? null : why);
            _redraw.Stop();
            _redraw.Start();
        }

        private string GlowLine()
        {
            int all = _plan.Colours, glowing = _plan.Glowing;
            if (all == 0 || _glow == null) return "";
            if (glowing == all) return all == 1 ? "The only colour glows." : $"All {all} colours glow.";
            if (glowing == 0) return all == 1 ? "The only colour doesn't glow." : $"None of the {all} colours glow.";
            return _piece == Piece.Background ? $"{all - glowing} of the {all} colours don't glow." : $"{glowing} of the {all} colours glow.";
        }

        private static Control LostChip(ushort colour, ushort shown, int pixels)
        {
            StackPanel chip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new global::Avalonia.Thickness(0, 0, 10, 6) };
            chip.Children.Add(Swatch(colour));
            chip.Children.Add(Swatch(shown));
            ToolTip.SetTip(chip, Plural.Of(pixels, "pixel"));
            return chip;
        }

        private static Border Swatch(ushort colour)
        {
            (byte r, byte g, byte b) = NitroBgCodec.Colour(colour);
            return new Border { Width = 18, Height = 18, BorderThickness = new global::Avalonia.Thickness(1), BorderBrush = Brushes.Gray, Background = new SolidColorBrush(Color.FromRgb(r, g, b)) };
        }

        private void ShowAll()
        {
            bool after = _showAfter.IsChecked == true && _after != null;
            byte[] rgba = (byte[])(after ? _after : _before).Clone();
            if (after && (_fitPanel.ShowNew || _fitPanel.ShowChanged))
            {
                if (_fitPanel.ShowNew) foreach (int s in _plan.NewSquares) TileFitPanel.Outline(rgba, 256, 192, s % 32 * 8, s / 32 * 8);
                if (_fitPanel.ShowChanged) foreach (int s in _plan.ChangedSquares) TileFitPanel.Outline(rgba, 256, 192, s % 32 * 8, s / 32 * 8, changedColour: true);
            }
            _main.Source = ImageConverter.FromRgba(rgba, 256, 192);
            ShowCards(after);
        }

        private void ShowCards(bool after)
        {
            int step = _brightest.IsChecked == true && _glow != null ? _glow.Peak + 1 : 0;
            _cards.Children.Clear();
            foreach (RomInfo.GameVersions v in _versions)
            {
                byte[] shown = _screen(after && _plan?.Fits == true ? _plan.Files : null, v, step);
                if (shown == null) continue;
                Image image = new Image { Width = 256, Height = 192, Stretch = Stretch.Uniform, Source = ImageConverter.FromRgba(shown, 256, 192) };
                RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
                StackPanel card = new StackPanel { Spacing = 2, Margin = new global::Avalonia.Thickness(0, 0, 8, 8) };
                card.Children.Add(image);
                card.Children.Add(new TextBlock { Text = v.ToString(), FontWeight = FontWeight.SemiBold });
                card.Children.Add(new TextBlock { Text = !after ? "Current" : _plan?.Fits != true ? "Doesn't fit" : "After import", FontSize = 12 });
                _cards.Children.Add(card);
            }
        }
    }
}
