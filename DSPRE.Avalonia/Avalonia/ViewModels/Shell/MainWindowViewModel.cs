using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using global::Avalonia.Controls;
using DSPRE.Avalonia;
using DSPRE.HgEngine;
using static DSPRE.RomInfo;
using System.Collections.Generic;

namespace DSPRE.Avalonia.ViewModels.Shell
{
    /// <summary>
    /// The main window: ROM state, menu availability and the embedded editor tabs.
    /// </summary>
    public class MainWindowViewModel : INotifyPropertyChanged
    {
        public static int UnpackArchivesAgain(List<DirNames> dirs, List<string> failed) => ArchiveMembers.UnpackAgain(dirs, failed);

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

        // ── Embedded editor sub-VMs ────────────────────────────────────────────
        public HeaderEditorViewModel HeaderVM { get; }

        // ── ROM state ──────────────────────────────────────────────────────────
        public bool IsRomLoaded => AvaloniaEditorLauncher.IsRomLoaded;

        /// <summary>Track changes: the summary bar and the changes panel.</summary>
        public ChangesViewModel Changes { get; } = new ChangesViewModel();

        // ── Per-editor availability: hg-engine ROMs disable editors for data hg-engine owns, unless a
        //    checkout is linked.
        // ── hidden editors ────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Hidden editors leave the menus instead of greying out. A new instance on every read, so raising it
        /// re-reads the indexer.
        /// </summary>
        public GateLookup Shown => new GateLookup();

        /// <summary>The status bar line when the unfinished editors are switched on.</summary>
        public string BetaNotice => $"Beta features on: {Gates.BetaEditors.Count} unfinished editors.";

        public bool HasBetaNotice => Gates.Beta;

        public sealed class GateLookup
        {
            public bool this[string window] => Gates.Shows(window);
        }

        /// <summary>Whether an editor can open now, by its own availability rule. A new instance on every read, like Shown.</summary>
        public UsableLookup Usable => new UsableLookup();

        public sealed class UsableLookup
        {
            public bool this[string window] => Gates.CanOpen(window);
        }

        private static bool HgAllows => !IsHGE || HgEngineProject.IsActive;

        /// <summary>Why an editor is greyed out on an hg-engine project with no linked checkout, or nothing.</summary>
        public string HgeUnlinkedNote => HgAllows ? null : HgEngineNote;

        /// <summary>The hg-engine link reason before any other. A new instance on every read, so raising it re-reads the indexer.</summary>
        public BlockedReason BlockedNote => new BlockedReason(HgeUnlinkedNote);

        public sealed class BlockedReason
        {
            private readonly string _hge;
            public BlockedReason(string hge) { _hge = hge; }
            public string this[string window] => _hge ?? Gates.WhyNot(window);
        }

        public bool CanUseBattleScriptEditor => Gates.CanOpen("BattleScriptEditorView");
        public bool CanUseMoveBackgrounds => Gates.CanOpen("MoveBackgroundEditorView");
        public bool CanUseFontEditor => Gates.CanOpen("FontEditorView");
        public bool CanUseBattleSceneBrowser => Gates.CanOpen("BattleSceneBrowserView");
        public bool CanUseCellAnimations => Gates.CanOpen("CellAnimationEditorView");
        public bool CanUseParticles => Gates.CanOpen("ParticleLibraryView");
        public bool CanUseBallCapsules => Gates.CanOpen("BallCapsuleEditorView");
        public bool CanUseTilesetBuilder => Gates.CanOpen("TilesetBuilderView");
        public bool CanUseAudioEditor => Gates.CanOpen("AudioEditorView");
        public bool CanUseProjectChecks => Gates.CanOpen("ProjectChecksView");
        public bool CanUseBannerEditor => Gates.CanOpen("BannerEditorView");
        public bool CanUseNamingScreenEditor => Gates.CanOpen("NamingScreenEditor");
        public bool CanUseDataExports => Gates.CanOpen("DataExports");
        // This editor stays open on an hg-engine ROM with no checkout, since it only reads the ROM.
        public bool CanUseHgeRomReview => Gates.CanOpen("HgeRomReviewView");
        public bool CanUseDistortionWorld => Gates.CanOpen("DistortionWorldView");
        public bool CanUseWildHeldItems => Gates.CanOpen("WildHeldItemOddsView");
        public bool CanUseGrowthCurves => Gates.CanOpen("GrowthCurveEditorView");
        public bool CanUseBreedingItems => Gates.CanOpen("BreedingItemsView");
        public bool CanUseBerryData => Gates.CanOpen("BerryDataEditorView");
        public bool CanUseTypeChart => Gates.CanOpen("TypeChartEditorView");
        public bool CanUseVsIntroEditor => Gates.CanOpen("VsIntroEditorView");
        public bool CanUseWildIntroEditor => Gates.CanOpen("WildIntroEditorView");
        public bool CanUseMoveTutors => Gates.CanOpen("MoveTutorEditorView");
        public bool CanUseMining => Gates.CanOpen("UndergroundMiningView");
        public bool CanUseBpShop => Gates.CanOpen("BpShopEditorView");
        public bool CanUseFriendship => Gates.CanOpen("FriendshipChangesView");
        public bool CanUseSlotOdds => Gates.CanOpen("EncounterSlotOddsView");
        // Tables a game family doesn't have are hidden, not greyed out.
        public bool HasMoveTutors => !IsRomLoaded || GameFamily != GameFamilies.DP;
        public bool IsDpOrPlatinum => !IsRomLoaded || GameFamily != GameFamilies.HGSS;
        public bool CanUsePokemonEditor => Gates.CanOpen("PokemonEditorView");
        // PokeFormDataTbl.c exists only in source, so this needs the checkout link, not the HgAllows gate.
        public bool CanUseHgEngineFormEditor => Gates.CanOpen("HgEngineFormEditorView");
        public bool CanUseAbilityFlagsEditor => Gates.CanOpen("AbilityFlagsEditorView");
        public bool CanUseBattleScreen => Gates.CanOpen("BattleScreenEditorView");

        public bool CanUseMoveEditor => Gates.CanOpen("MoveDataEditorView");
        public bool CanUseItemEditor => Gates.CanOpen("ItemEditorView");
        public bool CanUseMartEditor => Gates.CanOpen("MartEditorView");
        public string MartEditorNote => Gates.WhyNot("MartEditorView");
        public bool CanUseTrainerEditor => Gates.CanOpen("TrainerEditorView");
        // hg-engine keeps trainer sprites in its source, which the editor reads and writes once a checkout is linked.
        public bool CanUseTrainerSpriteEditor => Gates.CanOpen("TrainerSpriteEditorView");
        public bool CanUseVsSeekerRematchEditor => Gates.CanOpen("VsSeekerRematchView");
        public bool CanUsePokegearRematchEditor => Gates.CanOpen("PokegearRematchView");
        public bool CanUsePokegearPhoneBook => Gates.CanOpen("PokegearPhoneBookView");
        public bool CanUseTrainerFlagBulkEditor => Gates.CanOpen("TrainerFlagBulkEditorView");
        public bool CanUseBattleTowerEditor => Gates.CanOpen("BattleTowerEditorView");
        public string FrontierEditorName => EditorAvailability.FrontierEditorName;
        public bool CanUseStarterEditor => Gates.CanOpen("StarterEditorView");
        public bool CanUseDungeonCutinEditor => Gates.CanOpen("DungeonCutinEditorView");
        public bool CanUseTitleScreenEditor => Gates.CanOpen("TitleScreenEditorView");
        public bool CanUseTrainerCardEditor => Gates.CanOpen("TrainerCardEditorView");
        public string TitleScreenEditorNote => Gates.WhyNot("TitleScreenEditorView");
        public string DungeonCutinEditorNote => Gates.WhyNot("DungeonCutinEditorView");
        public string TrainerCardEditorNote => Gates.WhyNot("TrainerCardEditorView");
        public bool CanUseBottomScreenEditor => Gates.CanOpen("BottomScreenEditorView");
        public string BottomScreenEditorNote => Gates.WhyNot("BottomScreenEditorView");

        public bool CanUseWildEditors => Gates.CanOpen("WildEditorView");
        // With a linked hg-engine checkout only its Headbutt tab is safe; hg-engine builds the rest itself.
        public bool CanUseSpecialEncountersEditor => IsRomLoaded && (!IsHGE || (IsHgssRom && HgEngineProject.IsActive));
        public bool IsHgEngineLinked    => HgEngineProject.IsActive;
        // hg-engine's real `make` build, not one of the 5 read/write-covered domains, so this only
        // needs the checkout link itself (like CanUseHgEngineFormEditor), not the HgAllows gate.
        public bool CanCompileRom       => IsRomLoaded && HgEngineProject.IsActive;

        public bool BuildAndRunCompiles
        {
            get => SettingsManager.Settings?.BuildAndRunCompiles ?? true;
            set
            {
                DspreSettings settings = SettingsManager.Settings;
                if (settings == null || settings.BuildAndRunCompiles == value) return;
                settings.BuildAndRunCompiles = value;
                SettingsManager.Save();
                OnPropertyChanged();
            }
        }

        /// <summary>Why Compile ROM and the source-backed editors are greyed out, or nothing when they are not.</summary>
        public string HgEngineNote =>
            !IsRomLoaded ? "Open a ROM first."
            : !IsHGE ? "This ROM isn't an hg-engine build."
            : !HgEngineProject.IsLinked ? "No hg-engine checkout is linked."
            : !HgEngineProject.Enabled ? "The linked hg-engine checkout is switched off for this project."
            : "Runs the linked checkout's real make build and produces test.nds.";
        public bool IsHgssRom           => IsRomLoaded && GameFamily == GameFamilies.HGSS;

        // Music & battle tables; Diamond and Pearl only have the battle music table.
        public bool CanUseMiscTables => Gates.CanOpen("TableEditorView");
        public bool ShowMiscTables => !IsRomLoaded || !TableEditorViewModel.OnlyIntroLinks;

        // ── Busy state while a ROM is being opened/unpacked/saved, or an editor is unpacking its own data ──
        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (_isBusy == value) return;
                _isBusy = value;
                OnPropertyChanged();
                ShowFacts(value);
            }
        }

        private string _busyFact = "";
        /// <summary>A Pokémon fact on the loading card, changing while it stays up.</summary>
        public string BusyFact
        {
            get => _busyFact;
            private set { if (_busyFact != value) { _busyFact = value; OnPropertyChanged(); } }
        }

        private global::Avalonia.Threading.DispatcherTimer _factTimer;

        private void ShowFacts(bool on)
        {
            _factTimer?.Stop();
            if (!on) return;
            BusyFact = PokeFacts.Next();
            _factTimer ??= new global::Avalonia.Threading.DispatcherTimer { Interval = PokeFacts.Interval };
            _factTimer.Tick -= NextFact;
            _factTimer.Tick += NextFact;
            _factTimer.Start();
        }

        private void NextFact(object sender, System.EventArgs e) => BusyFact = PokeFacts.Next();

        private string _busyText = "";
        public string BusyText
        {
            get => _busyText;
            set { if (_busyText != value) { _busyText = value; OnPropertyChanged(); } }
        }

        private string _busyHint = "";
        public string BusyHint
        {
            get => _busyHint;
            set { if (_busyHint != value) { _busyHint = value; OnPropertyChanged(); } }
        }

        // ── Live status-bar line ───────────────────────────────────────────────
        public const string IdleStatus = "Open a game to start editing.";
        private string _statusText = IdleStatus;
        public string StatusText
        {
            get => _statusText;
            set { if (_statusText != value) { _statusText = value; OnPropertyChanged(); } }
        }

        public string Title =>
            IsRomLoaded
                ? $"DSPRE - {GetGameDisplayName()}{RomIdSuffix}{ProjectNameSuffix}"
                : "DSPRE";

        /// <summary>
        /// " [CPUE, America]": the ROM's game code and its region, since the language alone does not tell an American
        /// cartridge from a European one. Only Platinum has a European English code (CPUP); Diamond, Pearl and HGSS
        /// share the E code with America, told apart by the revision byte as DSPRE has always done (0x0A is Europe).
        /// </summary>
        private static string RomIdSuffix
        {
            get
            {
                string id = RomID;
                if (string.IsNullOrWhiteSpace(id)) return "";
                string region = id.Length == 4 ? id[3] switch
                {
                    'E' => RomRevision == 0x0A ? "Europe" : "America", 'P' => "Europe", 'J' => "Japan", 'K' => "Korea",
                    'F' => "France", 'D' => "Germany", 'I' => "Italy", 'S' => "Spain",
                    _ => null,
                } : null;
                return region == null ? $" [{id}]" : $" [{id}, {region}]";
            }
        }

        /// <summary>" - name" of the open project folder, so two open projects of the same game can be told apart.</summary>
        private static string ProjectNameSuffix
        {
            get
            {
                string dir = RomInfo.WorkDir?.TrimEnd(System.IO.Path.DirectorySeparatorChar, '/');
                if (string.IsNullOrEmpty(dir)) return "";
                string name = System.IO.Path.GetFileName(dir);
                const string contents = "_DSPRE_contents";
                if (name.EndsWith(contents, System.StringComparison.OrdinalIgnoreCase)) name = name[..^contents.Length];
                return string.IsNullOrEmpty(name) ? "" : " - " + name;
            }
        }

        /// <summary>Re-evaluate ROM-dependent state after a ROM is loaded/closed (enables the editor menus + title).</summary>
        public void RefreshRomState()
        {
            HgEngineProject.Refresh();
            OnPropertyChanged(nameof(IsRomLoaded));
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(CanUseBattleScreen));
            OnPropertyChanged(nameof(CanUsePokemonEditor));
            OnPropertyChanged(nameof(CanUseHgEngineFormEditor));
            OnPropertyChanged(nameof(CanUseAbilityFlagsEditor));
            OnPropertyChanged(nameof(CanUseMoveEditor));
            OnPropertyChanged(nameof(CanUseItemEditor));
            OnPropertyChanged(nameof(CanUseMartEditor));
            OnPropertyChanged(nameof(MartEditorNote));
            OnPropertyChanged(nameof(CanUseTrainerEditor));
            OnPropertyChanged(nameof(CanUseTrainerSpriteEditor));
            OnPropertyChanged(nameof(CanUseVsSeekerRematchEditor));
            OnPropertyChanged(nameof(CanUsePokegearRematchEditor));
            OnPropertyChanged(nameof(CanUsePokegearPhoneBook));
            OnPropertyChanged(nameof(CanUseTrainerFlagBulkEditor));
            OnPropertyChanged(nameof(CanUseBattleTowerEditor)); OnPropertyChanged(nameof(FrontierEditorName));
            OnPropertyChanged(nameof(CanUseStarterEditor));
            OnPropertyChanged(nameof(CanUseDungeonCutinEditor));
            OnPropertyChanged(nameof(CanUseTitleScreenEditor));
            OnPropertyChanged(nameof(CanUseTrainerCardEditor));
            OnPropertyChanged(nameof(DungeonCutinEditorNote));
            OnPropertyChanged(nameof(TitleScreenEditorNote));
            OnPropertyChanged(nameof(TrainerCardEditorNote));
            OnPropertyChanged(nameof(CanUseBottomScreenEditor));
            OnPropertyChanged(nameof(BottomScreenEditorNote));
            OnPropertyChanged(nameof(CanUseWildEditors));
            OnPropertyChanged(nameof(CanUseSpecialEncountersEditor));
            OnPropertyChanged(nameof(IsHgssRom));
            OnPropertyChanged(nameof(CanUseMiscTables));
            OnPropertyChanged(nameof(ShowMiscTables));
            OnPropertyChanged(nameof(IsHgEngineLinked));
            OnPropertyChanged(nameof(CanCompileRom));
            OnPropertyChanged(nameof(HgEngineNote));
            OnPropertyChanged(nameof(HgeUnlinkedNote));
            OnPropertyChanged(nameof(BlockedNote));
            OnPropertyChanged(nameof(Shown));
            Gates.Refresh();
            OnPropertyChanged(nameof(Usable));
            OnPropertyChanged(nameof(CanUseBattleScriptEditor));
            OnPropertyChanged(nameof(CanUseMoveBackgrounds));
            OnPropertyChanged(nameof(CanUseFontEditor));
            OnPropertyChanged(nameof(CanUseBattleSceneBrowser));
            OnPropertyChanged(nameof(CanUseCellAnimations));
            OnPropertyChanged(nameof(CanUseParticles));
            OnPropertyChanged(nameof(CanUseBallCapsules));
            OnPropertyChanged(nameof(CanUseTilesetBuilder));
            OnPropertyChanged(nameof(CanUseAudioEditor));
            OnPropertyChanged(nameof(CanUseProjectChecks));
            OnPropertyChanged(nameof(CanUseBannerEditor));
            OnPropertyChanged(nameof(CanUseNamingScreenEditor));
            OnPropertyChanged(nameof(CanUseDataExports));
            OnPropertyChanged(nameof(CanUseHgeRomReview));
            OnPropertyChanged(nameof(CanUseDistortionWorld));
            OnPropertyChanged(nameof(CanUseWildHeldItems));
            OnPropertyChanged(nameof(CanUseGrowthCurves));
            OnPropertyChanged(nameof(CanUseBreedingItems));
            OnPropertyChanged(nameof(CanUseBerryData));
            OnPropertyChanged(nameof(CanUseTypeChart));
            OnPropertyChanged(nameof(CanUseVsIntroEditor));
            OnPropertyChanged(nameof(CanUseWildIntroEditor));
            OnPropertyChanged(nameof(CanUseMoveTutors));
            OnPropertyChanged(nameof(CanUseMining));
            OnPropertyChanged(nameof(CanUseBpShop));
            OnPropertyChanged(nameof(CanUseFriendship));
            OnPropertyChanged(nameof(CanUseSlotOdds));
            OnPropertyChanged(nameof(HasMoveTutors));
            OnPropertyChanged(nameof(IsDpOrPlatinum));
            RefreshRecents();
        }

        /// <summary>Called after the hg-engine link/enable state changes (Link dialog), to refresh the
        /// menu without a full ROM-state pass.</summary>
        public void RefreshHgEngineState()
        {
            OnPropertyChanged(nameof(IsHgEngineLinked));
            OnPropertyChanged(nameof(CanUsePokemonEditor));
            OnPropertyChanged(nameof(CanUseHgEngineFormEditor));
            OnPropertyChanged(nameof(CanUseAbilityFlagsEditor));
            OnPropertyChanged(nameof(CanUseMoveEditor));
            OnPropertyChanged(nameof(CanUseItemEditor));
            OnPropertyChanged(nameof(CanUseMartEditor));
            OnPropertyChanged(nameof(MartEditorNote));
            OnPropertyChanged(nameof(CanUseTrainerEditor));
            OnPropertyChanged(nameof(CanUseTrainerSpriteEditor));
            OnPropertyChanged(nameof(CanUseTrainerFlagBulkEditor));
            OnPropertyChanged(nameof(CanUseWildEditors));
            OnPropertyChanged(nameof(CanCompileRom));
            OnPropertyChanged(nameof(HgEngineNote));
            OnPropertyChanged(nameof(HgeUnlinkedNote));
            OnPropertyChanged(nameof(BlockedNote));
            OnPropertyChanged(nameof(Shown));
            Gates.Refresh();
            OnPropertyChanged(nameof(Usable));
            OnPropertyChanged(nameof(CanUseBattleScriptEditor));
            OnPropertyChanged(nameof(CanUseMoveBackgrounds));
            OnPropertyChanged(nameof(CanUseFontEditor));
            OnPropertyChanged(nameof(CanUseBattleSceneBrowser));
            OnPropertyChanged(nameof(CanUseCellAnimations));
            OnPropertyChanged(nameof(CanUseParticles));
            OnPropertyChanged(nameof(CanUseBallCapsules));
            OnPropertyChanged(nameof(CanUseTilesetBuilder));
            OnPropertyChanged(nameof(CanUseAudioEditor));
            OnPropertyChanged(nameof(CanUseProjectChecks));
            OnPropertyChanged(nameof(CanUseBannerEditor));
            OnPropertyChanged(nameof(CanUseNamingScreenEditor));
            OnPropertyChanged(nameof(CanUseDataExports));
            OnPropertyChanged(nameof(CanUseHgeRomReview));
            OnPropertyChanged(nameof(CanUseDistortionWorld));
            OnPropertyChanged(nameof(CanUseWildHeldItems));
            OnPropertyChanged(nameof(CanUseGrowthCurves));
            OnPropertyChanged(nameof(CanUseBreedingItems));
            OnPropertyChanged(nameof(CanUseBerryData));
            OnPropertyChanged(nameof(CanUseTypeChart));
            OnPropertyChanged(nameof(CanUseVsIntroEditor));
            OnPropertyChanged(nameof(CanUseWildIntroEditor));
            OnPropertyChanged(nameof(CanUseMoveTutors));
            OnPropertyChanged(nameof(CanUseMining));
            OnPropertyChanged(nameof(CanUseBpShop));
            OnPropertyChanged(nameof(CanUseFriendship));
            OnPropertyChanged(nameof(CanUseSlotOdds));
            OnPropertyChanged(nameof(HasMoveTutors));
            OnPropertyChanged(nameof(IsDpOrPlatinum));
            OnPropertyChanged(nameof(CanUseBattleScreen));
            OnPropertyChanged(nameof(CanUseVsSeekerRematchEditor));
            OnPropertyChanged(nameof(CanUsePokegearRematchEditor));
            OnPropertyChanged(nameof(CanUsePokegearPhoneBook));
            OnPropertyChanged(nameof(CanUseBattleTowerEditor)); OnPropertyChanged(nameof(FrontierEditorName));
            OnPropertyChanged(nameof(CanUseStarterEditor));
            OnPropertyChanged(nameof(CanUseDungeonCutinEditor));
            OnPropertyChanged(nameof(CanUseTitleScreenEditor));
            OnPropertyChanged(nameof(CanUseTrainerCardEditor));
            OnPropertyChanged(nameof(DungeonCutinEditorNote));
            OnPropertyChanged(nameof(TitleScreenEditorNote));
            OnPropertyChanged(nameof(TrainerCardEditorNote));
            OnPropertyChanged(nameof(CanUseBottomScreenEditor));
            OnPropertyChanged(nameof(BottomScreenEditorNote));
            OnPropertyChanged(nameof(CanUseSpecialEncountersEditor));
            OnPropertyChanged(nameof(CanUseMiscTables));
            OnPropertyChanged(nameof(ShowMiscTables));
        }

        // ── Recent projects for the pre-ROM empty state ────────────────────────
        public RecentProjectsViewModel Recents { get; } = new();

        public void RefreshRecents() => Recents.Reload();

        // ── Design-time constructor ────────────────────────────────────────────
        public MainWindowViewModel()
        {
            HeaderVM = new HeaderEditorViewModel();
        }

        // ── Runtime constructor ────────────────────────────────────────────────
        public MainWindowViewModel(bool runtime)
        {
            HeaderVM = new HeaderEditorViewModel(runtime);
            RefreshRecents();
        }
    }
}
