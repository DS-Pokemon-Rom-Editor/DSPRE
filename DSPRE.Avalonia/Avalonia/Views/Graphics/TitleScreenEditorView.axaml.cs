using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using DSPRE.Avalonia.ViewModels;
using System.Collections.Generic;

namespace DSPRE.Avalonia.Views.Graphics
{
    public partial class TitleScreenEditorView : UserControl
    {
        private Window Owner => TopLevel.GetTopLevel(this) as Window;

        private readonly TitleScreenEditorViewModel _vm;

        private static readonly FilePickerFileType NclrFilter =
            new("Colours (.nclr)") { Patterns = new[] { "*.nclr", "*.bin" } };

        public TitleScreenEditorView()
        {
            AvaloniaXamlLoader.Load(this);
            _vm = new TitleScreenEditorViewModel();
            DataContext = _vm;
            AttachedToVisualTree += (_, _) => _vm.StartPreview();
            DetachedFromVisualTree += (_, _) => _vm.StopPreview();
            _titleGl = this.FindControl<DSPRE.Avalonia.Gl.NsbmdGlControl>("TitleGl");
            _titleGl.VerticalFieldOfViewDegrees = DSPRE.Avalonia.Gl.TitleModelScene.FieldOfView;
            _titleGl.ClearColour = (0f, 0f, 0f);
            _titleGl.ClearAlpha = TitleScreenEditorViewModel.IsSinnoh ? 0f : 1f;
            _vm.SceneChanged += ShowScene;
            ShowScene();
        }

        private readonly DSPRE.Avalonia.Gl.NsbmdGlControl _titleGl;

        private void ShowScene()
        {
            DSPRE.Avalonia.Gl.TitleModelScene scene = _vm.Scene;
            if (scene?.Model == null || _titleGl == null) return;
            _titleGl.SetVertices(scene.Model);
            _titleGl.SetTextureMatrices(scene.TextureMatrices.Count > 0 ? scene.TextureMatrices : null);
            _titleGl.SetTextureSwaps(scene.TextureSwaps.Count > 0 ? scene.TextureSwaps : null);
            _titleGl.SetMaterialFades(scene.Fades.Count > 0 ? scene.Fades : null);
            _titleGl.SetMaterialColours(scene.Colours.Count > 0 ? scene.Colours : null);
            ((float X, float Y, float Z) target, float yaw, float pitch, float distance) = scene.Camera();
            _titleGl.LookAt(target.X, target.Y, target.Z);
            (_titleGl.Yaw, _titleGl.Pitch, _titleGl.Distance) = (yaw, pitch, distance);
        }

        private async void Guarded(System.Func<System.Threading.Tasks.Task> action, string failed)
        {
            try { await action(); }
            catch (System.Exception ex)
            {
                CrashReporter.LogHandled(ex);
                await DialogHelper.ShowErrorAsync(failed + ex.Message, "Title screen", Owner);
            }
        }

        private void ImportPiece_Click(object sender, RoutedEventArgs e) => Guarded(ImportFittedAsync, "Couldn't import: ");

        private async System.Threading.Tasks.Task ImportFittedAsync()
        {
            DSPRE.Screens.TitleScreenFit.Piece piece = (DSPRE.Screens.TitleScreenFit.Piece)_vm.PieceIndex;
            DSPRE.Screens.TitleScreenFit fit = _vm.Fit();
            if (fit == null) return;
            string path = await PickPngAsync();
            if (path == null) return;
            DSPRE.Screens.TitleScreenFit.Plan plan = await TitleImportPrompt.AskAsync(Owner, fit, piece, path, _vm.HasGlow ? _vm.Glow : null,
                _vm.VersionsOf(piece), (files, version, step) => _vm.Screen(piece, files, version, step));
            if (plan == null) return;
            string error = _vm.ApplyPlan(plan);
            if (error != null) await DialogHelper.ShowErrorAsync($"Couldn't import: {error}", "Title screen", Owner);
            else SaveNotice.Imported(null, path);
        }

        private async System.Threading.Tasks.Task<string> PickPngAsync()
        {
            IReadOnlyList<IStorageFile> files = await TopLevel.GetTopLevel(this).StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import image",
                AllowMultiple = false,
                FileTypeFilter = new List<FilePickerFileType> { DialogHelper.PngFilter }
            });
            return files.Count == 0 ? null : files[0].TryGetLocalPath();
        }

        private void Paint_Click(object sender, RoutedEventArgs e) => Guarded(PaintAsync, "Couldn't open the painter: ");

        private async System.Threading.Tasks.Task PaintAsync()
        {
            int piece = _vm.PieceIndex;
            DSPRE.Graphics.GraphicAssets.Indexed art = _vm.PieceForPainting();
            if (art == null)
            {
                await DialogHelper.ShowErrorAsync("This piece couldn't be read for painting.", "Title screen", Owner);
                return;
            }
            AvaloniaEditorLauncher.OpenPainter("Title screen " + _vm.PieceName.ToLowerInvariant(), art,
                (pixels, colours) => _vm.ImportPainted(piece, art, pixels, colours));
        }

        private void ExportPiece_Click(object sender, RoutedEventArgs e) => Guarded(() => _vm.PieceIndex switch
        {
            0 => ExportPngAsync(_vm.ExportBackground, "background.png"),
            2 => ExportPngAsync(_vm.ExportCopyright, "copyright.png"),
            _ => ExportPngAsync(_vm.ExportLogo, "logo.png"),
        }, "Couldn't export: ");

        private async System.Threading.Tasks.Task ExportPngAsync(System.Func<string, string> export, string suggestedName)
        {
            IStorageFile file = await TopLevel.GetTopLevel(this).StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export image",
                DefaultExtension = "png",
                SuggestedFileName = suggestedName,
                FileTypeChoices = new List<FilePickerFileType> { DialogHelper.PngFilter }
            });
            string path = file?.TryGetLocalPath();
            if (path == null) return;

            string error = export(path);
            if (error != null)
                await DialogHelper.ShowErrorAsync($"Couldn't export: {error}", "Title screen", Owner);
            else SaveNotice.Exported(path);
        }

        private void ImportPalette_Click(object sender, RoutedEventArgs e) => Guarded(ImportPaletteAsync, "Couldn't import: ");

        private async System.Threading.Tasks.Task ImportPaletteAsync()
        {
            IReadOnlyList<IStorageFile> files = await TopLevel.GetTopLevel(this).StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import colours",
                AllowMultiple = false,
                FileTypeFilter = new List<FilePickerFileType> { NclrFilter, DialogHelper.AllFilter }
            });
            if (files.Count == 0) return;
            string path = files[0].TryGetLocalPath();
            if (path == null) return;

            string error = _vm.ImportPalette(path);
            if (error != null)
                await DialogHelper.ShowErrorAsync($"Couldn't import: {error}", "Title screen", Owner);
            else SaveNotice.Imported(null, path);
        }

        private void Swatch_Pressed(object sender, PointerPressedEventArgs e)
        {
            if (sender is not Control c || c.Tag is not int at) return;
            Window owner = Owner;
            if (owner == null) return;
            PaletteColorEditorViewModel editor = new PaletteColorEditorViewModel(
                _vm.PieceName + ", colour " + at, _vm.ColourAt(at), (argb, group) => _vm.SetColour(at, argb, group));

            // Off the swatches so it can't eat the next click.
            PaletteColorEditorView view = new PaletteColorEditorView(editor) { WindowStartupLocation = WindowStartupLocation.Manual };
            view.Position = new global::Avalonia.PixelPoint(owner.Position.X + 48, owner.Position.Y + 140);
            view.Show(owner);
        }

        private void Swatch_PointerEntered(object sender, PointerEventArgs e) =>
            _vm.ShowColour((sender as Control)?.Tag is int at ? at : -1);

        private void Swatch_PointerExited(object sender, PointerEventArgs e) => _vm.ShowColour(-1);

        private void Save_Click(object sender, RoutedEventArgs e) =>
            Guarded(() => { _vm.SaveChanges(); return System.Threading.Tasks.Task.CompletedTask; }, "Couldn't save: ");

        private async void RevertChanges_Click(object sender, RoutedEventArgs e)
        {
            if (!await DialogHelper.ConfirmDiscardAsync(this)) return;
            _vm.RevertChanges();
        }

        private void ExportPalette_Click(object sender, RoutedEventArgs e) => Guarded(ExportPaletteAsync, "Couldn't export: ");

        private async System.Threading.Tasks.Task ExportPaletteAsync()
        {
            IStorageFile file = await TopLevel.GetTopLevel(this).StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export colours",
                DefaultExtension = "nclr",
                SuggestedFileName = "title_palette.nclr",
                FileTypeChoices = new List<FilePickerFileType> { NclrFilter }
            });
            string path = file?.TryGetLocalPath();
            if (path == null) return;

            string error = _vm.ExportPalette(path);
            if (error != null)
                await DialogHelper.ShowErrorAsync($"Couldn't export: {error}", "Title screen", Owner);
            else SaveNotice.Exported(path);
        }

        private void PlayIntro_Click(object sender, RoutedEventArgs e) => _vm.PlayIntro();
    }
}
