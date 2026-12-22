using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using DSPRE.Avalonia.ViewModels.Shell;

namespace DSPRE.Avalonia.Views.Shell
{
    /// <summary>What the main window shows until a project is open.</summary>
    public partial class LandingPanel : UserControl
    {
        private MainWindowView Main => TopLevel.GetTopLevel(this) as MainWindowView;

        public LandingPanel()
        {
            InitializeComponent();
            VersionText.Text = AppInfo.GetDSPREVersion();
            // The list handles Enter itself, so the handler has to see handled events too.
            RecentList.AddHandler(KeyDownEvent, Recent_KeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
        }

        private async void OpenRom_Click(object sender, RoutedEventArgs e) => await Main.OpenRomInteractiveAsync();
        private async void OpenFolder_Click(object sender, RoutedEventArgs e) => await Main.OpenFolderInteractiveAsync();
        private async void OpenHgEngineFolder_Click(object sender, RoutedEventArgs e) => await Main.OpenHgEngineFolderInteractiveAsync();
        private void Tutorial_Click(object sender, RoutedEventArgs e) => WelcomeView.ShowWelcome(Main);
        private void Settings_Click(object sender, RoutedEventArgs e) => AvaloniaEditorLauncher.OpenSettings();

        private void Recent_Prepared(object sender, ContainerPreparedEventArgs e)
        {
            if (RecentList.Items[e.Index] is RecentProjectsViewModel.RecentEntry entry) _ = entry.ReadAsync();
        }

        private async void Recent_DoubleTapped(object sender, TappedEventArgs e) => await OpenSelectedAsync();

        private async void Recent_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await OpenSelectedAsync();
        }

        private async Task OpenSelectedAsync()
        {
            if (RecentList.SelectedItem is RecentProjectsViewModel.RecentEntry entry) await Main.OpenRecentAsync(entry.Path);
        }
    }
}
