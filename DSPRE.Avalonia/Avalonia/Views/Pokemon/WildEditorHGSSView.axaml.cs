using DSPRE.Avalonia.ViewModels;

namespace DSPRE.Avalonia.Views.Pokemon
{
    public partial class WildEditorHGSSView : WildEditorViewBase
    {
        public WildEditorHGSSView(WildEditorHGSSViewModel vm)
        {
            InitializeComponent();
            DataContext = vm;
        }
    }
}
