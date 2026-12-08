using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using DSPRE.Avalonia.ViewModels;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.Views.Tools
{
    public partial class ResearchHelperView : Window
    {
        private ResearchHelperViewModel VM => (ResearchHelperViewModel)DataContext;

        public ResearchHelperView(ResearchHelperViewModel vm)
        {
            DataContext = vm;
            InitializeComponent();
            Opened += async (_, _) => await vm.LoadAllDataAsync();
        }

        private async void Reload_Click(object sender, RoutedEventArgs e) => await VM.LoadAllDataAsync();

        private void VarSearch_Click(object sender, RoutedEventArgs e) => VM?.SearchVariableUsage();
        private void VarClear_Click(object sender, RoutedEventArgs e)  => VM?.ClearVariableResults();

        private void FlagSearch_Click(object sender, RoutedEventArgs e) => VM?.SearchFlagUsage();
        private void FlagClear_Click(object sender, RoutedEventArgs e)  => VM?.ClearFlagResults();

        private void OwSearch_Click(object sender, RoutedEventArgs e) => VM?.SearchOverworldEntryUsage();
        private void OwClear_Click(object sender, RoutedEventArgs e)  => VM?.ClearOwResults();

        private void TrainerWatchSearch_Click(object sender, RoutedEventArgs e) => VM?.SearchTrainerUsage();
        private void TrainerWatchClear_Click(object sender, RoutedEventArgs e)  => VM?.ClearTrainerResults();

        private void ClassWatchSearch_Click(object sender, RoutedEventArgs e) => VM?.SearchClassUsage();
        private void ClassWatchClear_Click(object sender, RoutedEventArgs e)  => VM?.ClearClassResults();

        private void FileWatcherSearch_Click(object sender, RoutedEventArgs e)
            => VM?.SearchScriptFileReferences();

        private void IdWatcherSearch_Click(object sender, RoutedEventArgs e)
            => VM?.SearchScriptIdUsage();

        private void HeaderSearch_Click(object sender, RoutedEventArgs e)
            => VM?.SearchHeaderInfo();

        private void Row_DoubleTapped(object sender, TappedEventArgs e)
        {
            if (sender is DataGrid dg) VM?.OpenRow(dg.SelectedItem);
        }

        private void HeaderPropsGrid_DoubleTapped(object sender, TappedEventArgs e)
        {
            // Weather, music and the like have no editor to open, so they are copied.
            if (sender is DataGrid dg && dg.SelectedItem is HeaderProperty p && VM?.OpenRow(p) != true)
            {
                IClipboard clip = TopLevel.GetTopLevel(this)?.Clipboard;
                clip?.SetTextAsync(p.Value ?? "");
                if (VM != null) VM.StatusText = $"{p.Name} value copied to clipboard";
            }
        }

        private void IncomingWarpsGrid_DoubleTapped(object sender, TappedEventArgs e)
        {
            if (sender is DataGrid dg && dg.SelectedItem is HeaderWarpResult r && VM != null)
            {
                // Find the header that owns this event file, then navigate to it
                int headerCount = RomInfo.GetHeaderCount();
                for (int i = 0; i < headerCount; i++)
                {
                    try
                    {
                        MapHeader h = MapHeader.GetMapHeader((ushort)i);
                        if (h != null && h.EventFileID == r.EventFileID)
                        {
                            VM.NavigateToHeader(i);
                            return;
                        }
                    }
                    catch (System.Exception caught) when (AppLogger.Noted("ResearchHelperView.IncomingWarpsGrid_DoubleTapped", caught)) { }   // a header that can't be read is skipped
                }
                VM.StatusText = $"Couldn't find header for event file {r.EventFileID}";
            }
        }

        private void OutgoingWarpsGrid_DoubleTapped(object sender, TappedEventArgs e)
        {
            if (sender is DataGrid dg && dg.SelectedItem is HeaderOutgoingWarpResult r && VM != null)
                VM.NavigateToHeader(r.DestHeader);
        }
    }
}
