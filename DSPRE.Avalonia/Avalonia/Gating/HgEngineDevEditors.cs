using System.Collections.Generic;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>Tools for working on hg-engine itself, hidden without --hge-dev.</summary>
    public sealed class HgEngineDevEditors : HiddenEditors
    {
        public HgEngineDevEditors() : base(Condition.NoHgeDev)
        {
        }

        public override IReadOnlyDictionary<string, Entry> Entries { get; } = Build(
            ("BattleTestsView", "Battle tests", "hg-engine"));
    }
}
