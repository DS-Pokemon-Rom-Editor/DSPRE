using System.Collections.Generic;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>Editors and menus for hg-engine builds, hidden on other ROMs.</summary>
    public sealed class HgEngineBuildEditors : HiddenEditors
    {
        public HgEngineBuildEditors() : base(Condition.NotHgEngineBuild)
        {
        }

        public override IReadOnlyDictionary<string, Entry> Entries { get; } = Build(
            ("HgEngineMenu", "The hg-engine menu", "File"),
            ("HgeRomReviewView", "hg-engine ROM review", "File"));
    }
}
