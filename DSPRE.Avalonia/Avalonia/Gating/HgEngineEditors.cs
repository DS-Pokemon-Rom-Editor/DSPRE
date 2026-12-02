using System.Collections.Generic;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>Editors that only work on an hg-engine folder, hidden until one is open.</summary>
    public sealed class HgEngineEditors : HiddenEditors
    {
        public HgEngineEditors() : base(Condition.NoHgEngineFolder)
        {
        }

        public override IReadOnlyDictionary<string, Entry> Entries { get; } = Build(
            ("HgEngineSettingsView", "hg-engine settings", "hg-engine"),
            ("HgEngineHooksView", "hg-engine hooks and byte replacements", "hg-engine"),
            ("BattleTestsView", "Battle tests", "hg-engine"),
            ("HgEngineFormEditorView", "Form editor (hg-engine)", "Pokémon"),
            ("AbilityFlagsEditorView", "Ability flags (hg-engine)", "Pokémon"),
            ("HgEngineTablesView", "Battle tables (hg-engine)", "Pokémon"));
    }
}
