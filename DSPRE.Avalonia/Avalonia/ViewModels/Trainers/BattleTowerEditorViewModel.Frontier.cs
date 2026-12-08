using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.Trainers
{
    public partial class BattleTowerEditorViewModel
    {
        private const int HallTab = 2, ClassOverworldTab = 3;
        private FrontierClassOverworlds _classOverworlds;
        private readonly Dictionary<BattleTowerPokemonSetFile, int> _poolSelection = new();

        public bool HasHall => GameDirs.ContainsKey(DirNames.BattleHallPokemon);

        private void LoadFiles()
        {
            _trainerFile = new BattleTowerTrainerFile(true);
            _towerSets = new BattleTowerPokemonSetFile(true);
            _hallSets = HasHall ? new BattleTowerPokemonSetFile(true, DirNames.BattleHallPokemon) : null;
            _setFile = ActiveTabIndex == HallTab && _hallSets != null ? _hallSets : _towerSets;
            _poolSelection.Clear();
            ClassOverworldsNote = FrontierClassOverworlds.WhyNot();
            try { _classOverworlds = ClassOverworldsNote == null ? FrontierClassOverworlds.Load() : null; }
            catch (Exception ex) when (AppLogger.Noted("BattleTowerEditorViewModel.LoadFiles", ex))
            {
                _classOverworlds = null;
                ClassOverworldsNote = ex.Message;
            }
            RefreshClassRows();
        }

        private void PickSetPool()
        {
            BattleTowerPokemonSetFile pool = ActiveTabIndex == HallTab && _hallSets != null ? _hallSets : _towerSets;
            if (pool == null || pool == _setFile) return;
            _poolSelection[_setFile] = Math.Max(0, _selectedSetIndex);
            _setFile = pool;
            RefreshSetList(_poolSelection.GetValueOrDefault(pool));
        }

        private static void Refill(BattleTowerPokemonSetFile file, List<BattleTowerPokemonSet> sets)
        {
            if (file == null || sets == null) return;
            file.Sets.Clear();
            foreach (BattleTowerPokemonSet set in sets) file.Sets.Add(set);
        }

        // Null when every part saved.
        private string SaveParts()
        {
            List<string> errors = new List<string>();
            if (_trainerFile.Save() is string trainers) errors.Add("The trainers weren't saved:\n" + trainers);
            if (_towerSets.Save() is string sets) errors.Add("The Pokémon sets weren't saved:\n" + sets);
            if (_hallSets?.Save() is string hall) errors.Add("The Battle Hall sets weren't saved:\n" + hall);
            if (_classOverworlds?.Save() is string classes) errors.Add("The class overworlds weren't saved:\n" + classes);
            return errors.Count == 0 ? null : string.Join("\n\n", errors);
        }

        public bool HasClassOverworlds => _classOverworlds != null;

        private string _classOverworldsNote;
        public string ClassOverworldsNote { get => _classOverworldsNote; private set => Set(ref _classOverworldsNote, value); }

        public ObservableCollection<string> ClassRowLabels { get; } = new();

        private int _selectedClassRow = -1;
        public int SelectedClassRow
        {
            get => _selectedClassRow;
            set { if (Set(ref _selectedClassRow, value)) RaiseClassRow(); }
        }

        private FrontierClassOverworlds.Row CurrentClassRow =>
            _classOverworlds != null && _selectedClassRow >= 0 && _selectedClassRow < _classOverworlds.Rows.Count ? _classOverworlds.Rows[_selectedClassRow] : null;

        public bool IsClassRowSelected => CurrentClassRow != null;

        public int RowClassIndex
        {
            get => CurrentClassRow is { } row && row.TrainerClass < TrainerClassNames.Count ? row.TrainerClass : -1;
            set { if (value >= 0 && CurrentClassRow is { } row && row.TrainerClass != value) { row.TrainerClass = (ushort)value; ClassRowEdited(); } }
        }

        public decimal? RowOverworld
        {
            get => CurrentClassRow?.Overworld;
            set { if (value is decimal v && CurrentClassRow is { } row && row.Overworld != (ushort)v) { row.Overworld = (ushort)v; ClassRowEdited(); } }
        }

        public int RowOverworldEntry => CurrentClassRow?.Overworld ?? -1;

        public string ClassTableNote => _classOverworlds == null ? null
            : $"A class with no row is drawn as overworld {_classOverworlds.Fallback}. If a class has several rows, the first counts.";

        // Numbered, since several classes share a name.
        private static List<string> NumberedClassNames() => GetTrainerClassNames().Select((n, i) => $"[{i:D3}] {n}").ToList();

        private string ClassName(int cls) => cls < TrainerClassNames.Count ? TrainerClassNames[cls] : $"[{cls:D3}]";

        private List<string> ClassRowTexts() => _classOverworlds?.Rows
            .Select(r => $"{ClassName(r.TrainerClass)}: overworld {r.Overworld}").ToList() ?? new List<string>();

        private void RefreshClassRows()
        {
            int keep = _selectedClassRow;
            ListSync.Apply(ClassRowLabels, ClassRowTexts());
            _selectedClassRow = keep < ClassRowLabels.Count ? keep : ClassRowLabels.Count - 1;
            if (_selectedClassRow < 0 && ClassRowLabels.Count > 0) _selectedClassRow = 0;
            OnPropertyChanged(nameof(SelectedClassRow));
            OnPropertyChanged(nameof(HasClassOverworlds));
            OnPropertyChanged(nameof(ClassTableNote));
            RaiseClassRow();
            RaiseTrainerOverworld();
        }

        private void ClassRowEdited()
        {
            int row = _selectedClassRow;
            ClassRowLabels[row] = ClassRowTexts()[row];
            // Replacing the row clears the list's selection.
            _selectedClassRow = row;
            OnPropertyChanged(nameof(SelectedClassRow));
            RaiseClassRow();
            RaiseTrainerOverworld();
            MarkDirty();
        }

        private void RaiseClassRow()
        {
            OnPropertyChanged(nameof(IsClassRowSelected));
            OnPropertyChanged(nameof(RowClassIndex));
            OnPropertyChanged(nameof(RowOverworld));
            OnPropertyChanged(nameof(RowOverworldEntry));
        }

        public int TrainerOverworld => _classOverworlds != null && CurrentTrainer != null ? _classOverworlds.OverworldOf(CurrentTrainer.TrainerType) : -1;

        public string TrainerOverworldText
        {
            get
            {
                if (_classOverworlds == null || CurrentTrainer == null) return null;
                return _classOverworlds.HasRow(CurrentTrainer.TrainerType)
                    ? $"Overworld {TrainerOverworld}"
                    : $"This class has no row, so it uses overworld {_classOverworlds.Fallback}";
            }
        }

        public bool TrainerClassHasNoRow => _classOverworlds != null && CurrentTrainer != null && !_classOverworlds.HasRow(CurrentTrainer.TrainerType);

        private void RaiseTrainerOverworld()
        {
            OnPropertyChanged(nameof(TrainerOverworld));
            OnPropertyChanged(nameof(TrainerOverworldText));
            OnPropertyChanged(nameof(TrainerClassHasNoRow));
        }

        public void GoToClassOverworld()
        {
            if (_classOverworlds == null || CurrentTrainer == null) return;
            ActiveTabIndex = ClassOverworldTab;
            SelectedClassRow = _classOverworlds.Rows.FindIndex(r => r.TrainerClass == CurrentTrainer.TrainerType);
        }
    }
}
