using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DSPRE.Avalonia.ViewModels.World;

namespace DSPRE.Avalonia.Views.World
{
    public partial class SmartDrawingsView : UserControl
    {
        private MapTilesViewModel VM => DataContext as MapTilesViewModel;

        public SmartDrawingsView()
        {
            InitializeComponent();
        }

        private void Slot_PointerPressed(object sender, PointerPressedEventArgs e)
        {
            if (VM == null || sender is not Control { Tag: int slot }) return;
            bool empty = e.GetCurrentPoint(this).Properties.IsRightButtonPressed;
            VM.SetSlot(slot, empty);
            e.Handled = true;
        }

        private void AddSmart_Click(object sender, RoutedEventArgs e) => VM?.AddSmartDrawing();

        private void RemoveSmart_Click(object sender, RoutedEventArgs e) => VM?.RemoveSmartDrawing();
    }
}
