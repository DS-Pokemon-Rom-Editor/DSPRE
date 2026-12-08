using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.Graphics
{
    /// <summary>A drawing setup, or the divider before the unpaired ones.</summary>
    public sealed record DrawingChoice(int Index, string Label)
    {
        public bool IsChoice => Index >= 0;
        public override string ToString() => Label;
    }

    public partial class BtxEditorViewModel
    {
        private HgssOverworldDisplay _hgss;
        private readonly HashSet<(int Behaviour, int Drawing)> _pairs = new();
        private readonly Dictionary<uint, int> _pendingProperties = new();

        // Ids drawn only as 3D models have a placeholder row (0x3D3D) and nothing to save.
        public bool HasHgssDisplay => _hgss != null && HasSelectedEntry && RomInfo.OverworldTable[SelectedKey].spriteID != 0x3D3D;
        public List<string> EffectsOptions { get; } = new();
        public List<string> BehaviourOptions { get; } = new();
        public ObservableCollection<DrawingChoice> DrawingChoices { get; } = new();

        private void ReadHgssDisplay()
        {
            _hgss = HgssOverworldDisplay.Read(out string error);
            if (_hgss == null)
            {
                if (RomInfo.GameFamily == RomInfo.GameFamilies.HGSS) AppLogger.Warn("Overworld editor: no display settings: " + error);
                return;
            }
            for (int i = 0; i < _hgss.EffectPresets.Count; i++) EffectsOptions.Add($"{i} · {EffectsName(_hgss.EffectPresets[i])}");
            for (int i = 0; i < HgssOverworldDisplay.BehaviourCount; i++) BehaviourOptions.Add($"{i} · {BehaviourName(i)}");
            foreach ((uint _, (uint _, ushort properties)) in RomInfo.OverworldTable)
                _pairs.Add((HgssOverworldDisplay.BehaviourOf(properties), HgssOverworldDisplay.DrawingOf(properties)));
        }

        private int PropertiesOf(uint key) =>
            _pendingProperties.TryGetValue(key, out int p) ? p : RomInfo.OverworldTable[key].properties;

        private int SelectedProperties => HasHgssDisplay ? PropertiesOf(SelectedKey) : 0;

        public int EffectsIndex
        {
            get => HgssOverworldDisplay.EffectsOf(SelectedProperties);
            set { if (value >= 0) SetProperties(value, BehaviourIndex, DrawingIndex); }
        }

        public int BehaviourIndex
        {
            get => HgssOverworldDisplay.BehaviourOf(SelectedProperties);
            set { if (value >= 0) SetProperties(EffectsIndex, value, DrawingIndex); }
        }

        private int DrawingIndex => HgssOverworldDisplay.DrawingOf(SelectedProperties);

        public DrawingChoice SelectedDrawing
        {
            get => DrawingChoices.FirstOrDefault(c => c.Index == DrawingIndex);
            set { if (value?.IsChoice == true) SetProperties(EffectsIndex, BehaviourIndex, value.Index); }
        }

        public string EffectsDetail
        {
            get
            {
                if (!HasHgssDisplay || EffectsIndex >= _hgss.EffectPresets.Count) return null;
                HgssOverworldDisplay.Effects e = _hgss.EffectPresets[EffectsIndex];
                string shadow = e.Shadow switch { 0 => "none", 1 => "standard", 2 => "further back", _ => $"kind {e.Shadow}" };
                string prints = e.Prints switch { 0 => "none", 1 => "footprints", 2 => "tyre tracks", _ => $"kind {e.Prints}" };
                return $"Shadow: {shadow}   Prints: {prints}   Reflects: {(e.Reflects ? "yes" : "no")}";
            }
        }

        public string DrawingWarning
        {
            get
            {
                if (!HasHgssDisplay) return null;
                List<string> notes = new List<string>();
                if (!_pairs.Contains((BehaviourIndex, DrawingIndex))) notes.Add("The game never uses this drawing with this behaviour.");
                if (_frameMap != null && _frameMap.Textures.Count > 0 && _frameMap.Textures.Max() >= _picturePositions.Length)
                    notes.Add($"This drawing uses {_frameMap.Textures.Max() + 1} pictures; the file has {_picturePositions.Length}.");
                return notes.Count == 0 ? null : string.Join(" ", notes);
            }
        }

        private int _copySource = -1;
        public int CopySourceIndex
        {
            get => _copySource;
            set { Set(ref _copySource, value); OnPropertyChanged(nameof(CanCopySettings)); OnPropertyChanged(nameof(CopySettingsTip)); }
        }

        public bool CanCopySettings => HasHgssDisplay && _copySource >= 0 && _copySource < _owKeys.Count;
        public string CopySettingsTip => CanCopySettings ? "Copies all three settings" : "Pick an overworld first";

        public void CopySettings()
        {
            if (!CanCopySettings) return;
            SetProperties(PropertiesOf(_owKeys[_copySource]));
            CopySourceIndex = -1;
        }

        private void SetProperties(int effects, int behaviour, int drawing) =>
            SetProperties(HgssOverworldDisplay.Pack(effects, behaviour, drawing));

        private void StageProperties(uint key, int properties)
        {
            if (properties == RomInfo.OverworldTable[key].properties) _pendingProperties.Remove(key);
            else _pendingProperties[key] = properties;
        }

        private void SetProperties(int properties)
        {
            if (!HasHgssDisplay || properties == SelectedProperties) return;
            StageProperties(SelectedKey, properties);
            OnPropertyChanged(nameof(HasUnsavedChanges));
            OnPropertyChanged(nameof(ModifiedCount));
            Edited();
            BuildFacings();
            RefreshHgssDisplay();
        }

        private int _choicesFor = -1;

        private void RefreshHgssDisplay()
        {
            int behaviour = HasHgssDisplay ? BehaviourIndex : -1;
            if (behaviour != _choicesFor)
            {
                _choicesFor = behaviour;
                DrawingChoices.Clear();
            }
            if (behaviour >= 0 && DrawingChoices.Count == 0)
            {
                List<int> all = Enumerable.Range(0, _hgss.Drawings.Count).Append(HgssOverworldDisplay.NoDrawing).ToList();
                foreach (int d in all.Where(d => _pairs.Contains((behaviour, d)))) DrawingChoices.Add(new DrawingChoice(d, DrawingName(d)));
                DrawingChoices.Add(new DrawingChoice(-1, "Not used with this behaviour"));
                foreach (int d in all.Where(d => !_pairs.Contains((behaviour, d)))) DrawingChoices.Add(new DrawingChoice(d, DrawingName(d)));
            }
            foreach (string name in new[] { nameof(HasHgssDisplay), nameof(EffectsIndex), nameof(BehaviourIndex), nameof(SelectedDrawing),
                         nameof(EffectsDetail), nameof(DrawingWarning), nameof(CanCopySettings), nameof(CopySettingsTip) })
                OnPropertyChanged(name);
        }

        private bool SaveProperties(uint key)
        {
            if (!_pendingProperties.TryGetValue(key, out int properties)) return true;
            if (!OverworldTableRows.TrySetProperties(key, properties, out string error)) return Fail("The display settings weren't saved:\n" + error);
            _pendingProperties.Remove(key);
            RomInfo.ReadOWTable();
            return true;
        }

        private string DrawingName(int d)
        {
            if (d == HgssOverworldDisplay.NoDrawing) return $"{d} · None, drawn as a 3D object";
            int animations = d < _hgss.Drawings.Count ? _hgss.Drawings[d].Sequences.Count : 0;
            return $"{d} · {DrawingUse(d)}, {animations} animation{(animations == 1 ? "" : "s")}";
        }

        private static string EffectsName(HgssOverworldDisplay.Effects e)
        {
            List<string> parts = new List<string>();
            if (e.Shadow == 1) parts.Add("Shadow");
            else if (e.Shadow > 1) parts.Add("Shadow further back");
            if (e.Prints == 1) parts.Add("footprints");
            else if (e.Prints > 1) parts.Add("tyre tracks");
            if (e.Reflects) parts.Add("reflection");
            return parts.Count == 0 ? "No effects" : char.ToUpper(parts[0][0]) + string.Join(", ", parts)[1..];
        }

        // What vanilla uses each behaviour and drawing setup for.
        private static string BehaviourName(int b) => b switch
        {
            0 => "Person", 1 => "Still object", 3 => "Hero", 4 => "Hero cycling", 5 => "Hero saving", 6 => "Hero watering",
            7 => "Hero surfing", 8 => "Hero fishing", 9 => "Hero on a ladder", 10 => "Hero healing", 11 => "Hero, unused pose",
            12 => "Nurse", 13 => "Ho-Oh and Lugia", 15 => "3D object", 16 => "Large Pokémon", 17 => "Pokémon",
            18 => "Apricorn tree", 19 => "Hero shaking a tree", _ => "Unused",
        };

        private static string DrawingUse(int d) => d switch
        {
            0 => "Person", 1 => "Rock, item ball", 2 => "Breakable rock", 3 => "Small object", 4 => "Door", 5 => "Nurse",
            6 => "Hero cycling", 7 => "Hero", 8 => "Hero saving", 9 => "Hero surfing", 10 => "Hero watering", 11 => "Hero fishing",
            12 => "Hero on a ladder", 13 => "Hero healing", 14 => "Hero shaking a tree", 15 => "Hero, unused pose",
            16 => "Hero saving", 17 => "Ho-Oh", 18 => "Lugia", 19 => "Pokémon", 20 => "Large Pokémon", 21 => "Apricorn tree",
            22 => "Object", 23 => "Large person", _ => "Unused",
        };
    }
}
