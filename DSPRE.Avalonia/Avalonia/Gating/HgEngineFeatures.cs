using System.Collections.Generic;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>Editor parts only an hg-engine folder has, hidden until one is open.</summary>
    public sealed class HgEngineFeatures : HiddenFeatures
    {
        public HgEngineFeatures() : base(Condition.NoHgEngineFolder)
        {
        }

        public override IReadOnlyDictionary<string, Entry> Entries { get; } = Build(
            ("HgEngine.PokemonTab", "hg-engine tab", "Pokémon editor"),
            ("HgEngine.TrainerBattleType", "Battle type list", "Trainer editor"),
            ("HgEngine.TrainerDataType", "Trainer data type", "Trainer editor"),
            ("HgEngine.TrainerPartyAdvanced", "Advanced party fields", "Trainer editor"),
            ("HgEngine.OverworldNumbering", "Next free number note", "Add overworld"));
    }
}
