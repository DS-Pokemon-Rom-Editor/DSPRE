using System.Collections.Generic;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>Editor parts hg-engine replaces, hidden while an hg-engine folder is open.</summary>
    public sealed class VanillaFeatures : HiddenFeatures
    {
        public VanillaFeatures() : base(Condition.HgEngineFolder)
        {
        }

        public override IReadOnlyDictionary<string, Entry> Entries { get; } = Build(
            ("Vanilla.SortListNote", "Sort list note", "Pokémon editor"),
            ("Vanilla.BaseExp", "Base exp", "Pokémon editor"),
            ("Vanilla.HatchResult", "Hatch result", "Pokémon editor"),
            ("Vanilla.TrainerFiles", "Trainer import and export", "Trainer editor"),
            ("Vanilla.TrainerBattleType", "Battle type number", "Trainer editor"),
            ("Vanilla.TrainerPartyFlags", "Custom moves and held items", "Trainer editor"),
            ("Vanilla.AiNotes", "AI notes", "Trainer editor"),
            ("Vanilla.OverworldPatch", "Expansion patch note and appearance ID", "Add overworld"));
    }
}
