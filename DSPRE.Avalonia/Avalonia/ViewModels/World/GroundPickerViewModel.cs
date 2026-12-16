using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using DSPRE.Models;
using AvBitmap = global::Avalonia.Media.Imaging.Bitmap;

namespace DSPRE.Avalonia.ViewModels.World
{
    /// <summary>The textures of a map texture pack, for laying a new map's ground.</summary>
    public sealed class GroundPickerViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

        public sealed class Ground
        {
            public string Name { get; init; }
            public string Palette { get; init; }
            public AvBitmap Picture { get; set; }
            public MaterialLook Look { get; init; }
            public string Size { get; init; }
            public override string ToString() => Name;
        }

        private readonly List<Ground> _all = new List<Ground>();

        public ObservableCollection<Ground> Shown { get; } = new ObservableCollection<Ground>();

        public string Title { get; }

        private string _search = "";
        public string Search
        {
            get => _search;
            set { _search = value ?? ""; OnPropertyChanged(); Filter(); }
        }

        private Ground _selected;
        public Ground Selected
        {
            get => _selected;
            set { if (ReferenceEquals(_selected, value)) return; _selected = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSelection)); }
        }
        public bool HasSelection => _selected != null;

        public GroundPickerViewModel() { }

        public GroundPickerViewModel(string title, IEnumerable<Ground> grounds, string usual)
        {
            Title = title;
            _all.AddRange(grounds);
            Filter();
            Selected = _all.FirstOrDefault(g => g.Name == usual) ?? _all.FirstOrDefault();
        }

        private void Filter()
        {
            Ground keep = Selected;
            Shown.Clear();
            foreach (Ground g in _all.Where(g => _search.Length == 0 || g.Name.Contains(_search, System.StringComparison.OrdinalIgnoreCase))) Shown.Add(g);
            Selected = keep != null && Shown.Contains(keep) ? keep : Shown.FirstOrDefault();
        }
    }
}
