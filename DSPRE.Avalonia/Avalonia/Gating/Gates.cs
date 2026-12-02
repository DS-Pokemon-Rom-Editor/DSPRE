using System;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.Avalonia.Gating
{
    public static class Gates
    {
        private const string BetaSwitch = "--beta";
        private const string HgeDevSwitch = "--hge-dev";

        public static bool Beta { get; private set; }
#if DEBUG
            = true;
#endif

        public static bool HgeDev { get; private set; }

        public static BetaEditors BetaEditors { get; } = new BetaEditors();

        public static BetaFeatures BetaFeatures { get; } = new BetaFeatures();

        private static readonly HiddenElement[] All =
        {
            BetaEditors, BetaFeatures, new HgEngineDevEditors(), new HgEngineEditors(), new HgEngineBuildEditors(),
            new HgEngineFeatures(), new VanillaFeatures(),
        };

        // Beta editors a warning names as the fix, shown until the next ROM loads.
        private static readonly HashSet<string> Needed = new(StringComparer.OrdinalIgnoreCase);

        public static event Action Changed;

        static Gates()
        {
            ProjectSession.ClearOnLoad(() =>
            {
                lock (Needed) Needed.Clear();
            });
        }

        public static void ReadSwitches(IEnumerable<string> args)
        {
#if !DEBUG
            Beta = Has(args, BetaSwitch);
#endif
            HgeDev = Has(args, HgeDevSwitch);
        }

        private static bool Has(IEnumerable<string> args, string flag) =>
            args != null && args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

        public static bool Shows(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;
            return !All.Any(Hiding(key));
        }

        public static string WhyHidden(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Func<HiddenElement, bool> hiding = Hiding(key);
            return All.OfType<HiddenEditors>().FirstOrDefault(l => hiding(l))?.WhyHidden(NameOf(key));
        }

        private static Func<HiddenElement, bool> Hiding(string key)
        {
            bool needed;
            lock (Needed) needed = Needed.Contains(key);
            return l => l.Hides(key) && !(needed && l.When == Condition.NoBeta);
        }

        /// <summary>Why an editor can't open: hidden, or closed on this ROM. Null when it can.</summary>
        public static string WhyNot(string editor)
        {
            string rom = EditorAvailability.WhyNot(editor);
            return rom == EditorAvailability.NoRom ? rom : WhyHidden(editor) ?? rom;
        }

        public static bool CanOpen(string editor) => WhyNot(editor) == null;

        public static string TitleOf(string editor)
        {
            string title = EditorAvailability.TitleOf(editor);
            return title == editor ? NameOf(editor) : title;
        }

        public static string NameOf(string key) =>
            All.Select(l => l.Entries.TryGetValue(key ?? "", out HiddenElement.Entry e) ? e.Name : null)
               .FirstOrDefault(n => n != null) ?? key;

        /// <summary>Shows a beta editor until another ROM loads. Call Refresh after.</summary>
        public static void AllowBecauseNeeded(string key)
        {
            lock (Needed) Needed.Add(key);
        }

        public static void Refresh() => Changed?.Invoke();

        [System.Diagnostics.Conditional("DEBUG")]
        public static void CheckKey(string key)
        {
            if (!string.IsNullOrEmpty(key) && !All.Any(l => l.Entries.ContainsKey(key)))
                AppLogger.Warn("Gate key on no list: " + key);
        }
    }
}
