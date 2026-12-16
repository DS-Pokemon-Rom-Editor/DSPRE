using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DSPRE.Avalonia.ViewModels.World;

namespace DSPRE.Avalonia.Views.World
{
    public partial class TileSettingsView : UserControl
    {
        private MapTilesViewModel VM => DataContext as MapTilesViewModel;

        public TileSettingsView()
        {
            InitializeComponent();
        }

        private void CollisionCell_PointerPressed(object sender, PointerPressedEventArgs e)
        {
            if (sender is Border { Tag: int index } && VM != null) VM.ChosenCell = index;
        }

        private void SaveCollision_Click(object sender, RoutedEventArgs e) => VM?.SaveCollisionToTileset();

        private async void AnimFrames_Click(object sender, RoutedEventArgs e)
        {
            MapTilesViewModel vm = VM;
            if (vm == null || TopLevel.GetTopLevel(this) is not Window owner) return;
            await DialogHelper.GuardAsync(async () =>
            {
                List<string> files = await DialogHelper.OpenFilesAsync(owner, "Animation frames", new[] { new FilePickerFileType("PNG") { Patterns = new[] { "*.png" } } });
                if (files.Count > 0) vm.AnimateChosen(files.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList());
            }, "The frames weren't loaded.", "Tiles", owner);
        }

        private void AnimStop_Click(object sender, RoutedEventArgs e) => VM?.StopAnimatingChosen();

        private async void AddTiles_Click(object sender, RoutedEventArgs e)
        {
            MapTilesViewModel vm = VM;
            if (vm == null || TopLevel.GetTopLevel(this) is not Window owner) return;
            await DialogHelper.GuardAsync(async () =>
            {
                if (await DialogHelper.OpenFileAsync(owner, "Append tiles", new[] { new FilePickerFileType("Tileset") { Patterns = new[] { "*.pdsts", "*.obj" } } }) is string path)
                    vm.AddTilesFrom(path);
            }, "The tiles weren't added.", "Tiles", owner);
        }

        private void NudgeWest_Click(object sender, RoutedEventArgs e) => VM?.NudgeTile(-1, 0, 0);

        private void NudgeEast_Click(object sender, RoutedEventArgs e) => VM?.NudgeTile(1, 0, 0);

        private void NudgeNorth_Click(object sender, RoutedEventArgs e) => VM?.NudgeTile(0, 0, -1);

        private void NudgeSouth_Click(object sender, RoutedEventArgs e) => VM?.NudgeTile(0, 0, 1);

        private void NudgeUp_Click(object sender, RoutedEventArgs e) => VM?.NudgeTile(0, 1, 0);

        private void NudgeDown_Click(object sender, RoutedEventArgs e) => VM?.NudgeTile(0, -1, 0);

        private void TurnShape_Click(object sender, RoutedEventArgs e) => VM?.TurnTileShape();

        private void Mirror_Click(object sender, RoutedEventArgs e) => VM?.MirrorTile();

        private void MoveEarlier_Click(object sender, RoutedEventArgs e) => VM?.MoveTile(-1);

        private void MoveLater_Click(object sender, RoutedEventArgs e) => VM?.MoveTile(1);

        private void Duplicate_Click(object sender, RoutedEventArgs e) => VM?.DuplicateTile();

        private void RemoveTile_Click(object sender, RoutedEventArgs e) => VM?.RemoveTile();
    }
}
