using System;
using DSPRE.HgEngine;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>When a list hides its keys, and the reason given for it.</summary>
    public sealed class Condition
    {
        private readonly Func<bool> _hiding;
        private readonly Func<string, string> _why;

        private Condition(Func<bool> hiding, Func<string, string> why)
        {
            _hiding = hiding;
            _why = why;
        }

        public bool Hiding => _hiding();

        public string WhyHidden(string name) => _why(name);

        public static readonly Condition NoBeta = new(() => !Gates.Beta, n => $"{n} isn't available yet.");

        public static readonly Condition NoHgeDev = new(() => !Gates.HgeDev, n => $"{n} isn't available.");

        public static readonly Condition NoHgEngineFolder = new(() => !HgEngineProject.IsActive,
            n => $"{n} needs an hg-engine folder project (File > Open hg-engine folder).");

        public static readonly Condition HgEngineFolder = new(() => HgEngineProject.IsActive,
            n => $"{n} isn't used on hg-engine projects.");

        public static readonly Condition NotHgEngineBuild = new(() => !RomInfo.IsHGE, n => $"{n} is only for hg-engine ROMs.");
    }
}
