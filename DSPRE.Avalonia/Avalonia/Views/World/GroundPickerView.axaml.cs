using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DSPRE.Avalonia.ViewModels.World;

namespace DSPRE.Avalonia.Views.World
{
    /// <summary>Returns the chosen ground, or null when cancelled.</summary>
    public partial class GroundPickerView : Window
    {
        private GroundPickerViewModel VM => DataContext as GroundPickerViewModel;

        public GroundPickerView() { InitializeComponent(); }

        public GroundPickerView(GroundPickerViewModel vm) : this()
        {
            DataContext = vm;
            Opened += (_, _) =>
            {
                SearchBox.Focus();
                if (vm.Selected != null) GroundList.ScrollIntoView(vm.Selected);
            };
        }

        private void Use_Click(object sender, RoutedEventArgs e) => Close(VM?.Selected);
        private void Cancel_Click(object sender, RoutedEventArgs e) => Close(null);
        private void List_DoubleTapped(object sender, TappedEventArgs e) { if (VM?.Selected != null) Close(VM.Selected); }
    }
}
