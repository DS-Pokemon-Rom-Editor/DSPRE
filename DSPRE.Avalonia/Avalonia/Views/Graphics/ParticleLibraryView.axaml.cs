using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DSPRE.Avalonia.ViewModels.Graphics;

namespace DSPRE.Avalonia.Views.Graphics
{
    public partial class ParticleLibraryView : Window
    {
        private ParticleLibraryViewModel VM => DataContext as ParticleLibraryViewModel;

        public ParticleLibraryView() { AvaloniaXamlLoader.Load(this); }

        public ParticleLibraryView(ParticleLibraryViewModel vm) : this()
        {
            DataContext = vm;
            vm.Attach();
            Closed += (_, _) => vm.Detach();
        }

        private void Open_Click(object sender, RoutedEventArgs e) => Open();
        private void List_DoubleTapped(object sender, TappedEventArgs e) => Open();

        private void CopyToNew_Click(object sender, RoutedEventArgs e)
        {
            if (VM?.CopyToNewFile() != null) Open();
        }

        private void Open()
        {
            ParticleFileRow pick = VM?.Selected;
            if (pick == null) return;
            AvaloniaEditorLauncher.OpenParticleEditor(pick.Source, pick.Index, pick.Name, null, pick.Orthographic);
        }
    }
}
