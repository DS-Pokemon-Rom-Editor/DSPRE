using System;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        private bool _gameView;
        public bool GameView { get => _gameView; set => Set(ref _gameView, value); }

        // The DS geometry engine holds 2048 polygons a frame.
        public const int MostPolygons = 2048;
        private int _inView;
        public string InViewText => $"{_inView:n0}/{MostPolygons:n0}";
        public double InViewBar => 64 * Math.Min(1.0, _inView / (double)MostPolygons);
        public bool InViewTooMany => _inView > MostPolygons;

        public void ShowInView(int polygons)
        {
            _inView = polygons;
            OnPropertyChanged(nameof(InViewText));
            OnPropertyChanged(nameof(InViewBar));
            OnPropertyChanged(nameof(InViewTooMany));
        }

        /// <summary>Game camera target: the last hovered tile, in global tiles</summary>
        public (int x, int z) GameFocus
        {
            get
            {
                (int cell, int col, int row) = _hover;
                bool hovered = col >= 0 && row >= 0;
                if (!IsHeaderView) return hovered ? (col, row) : (MapFile.MapSize / 2, MapFile.MapSize / 2);
                int at = hovered && cell >= 0 && cell < _headerCells.Count ? cell : Math.Max(0, _selectedHeaderMap);
                if (at >= _headerCells.Count) return (MapFile.MapSize / 2, MapFile.MapSize / 2);
                HeaderMapCell c = _headerCells[at];
                return (c.CellX * MapFile.MapSize + (hovered ? col : 16), c.CellY * MapFile.MapSize + (hovered ? row : 16));
            }
        }
    }
}
