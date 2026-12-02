using Avalonia.Controls;
using Avalonia.Interactivity;
using DSPRE.Avalonia.ViewModels;

namespace DSPRE.Avalonia.Views.Text
{
    public partial class ScriptCommandGuideView : Window
    {
        private ScriptCommandGuideViewModel VM => DataContext as ScriptCommandGuideViewModel;

        public ScriptCommandGuideView(ScriptCommandGuideViewModel vm)
        {
            DataContext = vm;
            InitializeComponent();
            Grid.Columns[1].Header = vm.SecondColumn;
            Grid.Columns[3].Header = vm.ThirdColumn;
            if (vm.IsEventScript)
            {
                Grid.Columns[1].Width = new DataGridLength(70);
                Grid.Columns[3].Width = new DataGridLength(260);
            }
            ShowColumns();
            vm.PropertyChanged += (_, _) => ShowColumns();
        }

        public ScriptCommandGuideView() : this(new ScriptCommandGuideViewModel()) { }

        private void ShowColumns()
        {
            if (VM == null) return;
            Grid.Columns[0].Header = VM.IsEventScript && VM.SectionIndex > 2 ? "Name" : "Command";
            Grid.Columns[2].IsVisible = VM.ShowOldName;
            Grid.Columns[3].IsVisible = VM.ShowParams;
            Grid.Columns[4].IsVisible = VM.ShowDescription;
        }

        private async void Import_Click(object sender, RoutedEventArgs e)
        {
            if (VM == null) return;
            await VM.Database.ImportAsync(this);
            VM.Reload();
        }

        private async void Export_Click(object sender, RoutedEventArgs e) { if (VM != null) await VM.Database.ExportAsync(this); }
        private async void OpenFolder_Click(object sender, RoutedEventArgs e) { if (VM != null) await VM.Database.OpenFolderAsync(); }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            VM?.Database.Refresh();
            VM?.Reload();
        }
    }
}
