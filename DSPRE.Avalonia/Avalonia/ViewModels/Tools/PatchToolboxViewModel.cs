using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using global::Avalonia.Media;
using DSPRE.Avalonia;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.Tools
{
    /// <summary>
    /// The ROM patch toolbox. Status and applying go through <see cref="DSPRE.PatchToolboxLogic"/>.
    /// </summary>
    public class PatchToolboxViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

        public ObservableCollection<PatchRowViewModel> Patches { get; } = new ObservableCollection<PatchRowViewModel>();

        /// <summary>The patches grouped by what they change; a patch with no group lands in Other.</summary>
        public ObservableCollection<PatchTabViewModel> Tabs { get; } = new ObservableCollection<PatchTabViewModel>();

        private static readonly string[] TabNames = { "Foundation", "Trainers", "Items and Pokémon", "Moves", "Maps and graphics", "External", "Other" };

        private static readonly Dictionary<string, string> TabOf = new Dictionary<string, string>
        {
            ["trainerCustomPokeballs"] = "Trainers",
            ["arm9"] = "Foundation", ["matrix"] = "Foundation", ["dynamicHeaders"] = "Foundation", ["scrcmdRepoint"] = "Foundation",
            ["trainerClassMetadata"] = "Trainers", ["classIntros"] = "Trainers", ["vsIntroTimings"] = "Trainers", ["vsClassTableExpanded"] = "Trainers", ["trainerClassTablesExpanded"] = "Trainers", ["trainerEncounterBgmRepointed"] = "Trainers", ["trainerShiny"] = "Trainers",
            // Grouped by what the patch is about, not what it edits: name patches sit with their subject.
            ["sentenceCase"] = "Items and Pokémon", ["itemSentenceCase"] = "Items and Pokémon", ["trainerNames"] = "Trainers",
            ["sameHeldItemOdds"] = "Items and Pokémon", ["itemStandardize"] = "Items and Pokémon",
            ["punchingMovesExpanded"] = "Moves", ["soundMovesExpanded"] = "Moves", ["regionalDexCount"] = "Items and Pokémon", ["evolutionSlots"] = "Items and Pokémon", ["typeChartExpanded"] = "Moves", ["swarmTableExpanded"] = "Items and Pokémon", ["bpShopExpanded"] = "Items and Pokémon", ["martsExpanded"] = "Items and Pokémon", ["pickupSlots"] = "Items and Pokémon", ["bugContestPrizes"] = "Items and Pokémon", ["shinyOdds"] = "Items and Pokémon",
            ["fieldMenuColours"] = "Maps and graphics", ["speechBoxColours"] = "Maps and graphics", ["bdhcam"] = "Maps and graphics", ["buildingRotation"] = "Maps and graphics", ["disableTextures"] = "Maps and graphics", ["hpBarText"] = "Maps and graphics", ["buttonFrames"] = "Maps and graphics", ["fightIcon"] = "Maps and graphics", ["partyPanelSize"] = "Maps and graphics", ["bannerPosition"] = "Maps and graphics", ["bannerMotion"] = "Maps and graphics", ["summaryFonts"] = "Maps and graphics", ["bottomPalettes"] = "Maps and graphics", ["bagButtons"] = "Maps and graphics", ["optionsMenu"] = "Maps and graphics", ["screenPositions"] = "Maps and graphics", ["partyFonts"] = "Maps and graphics", ["hpBarFonts"] = "Maps and graphics", ["extraFonts"] = "Maps and graphics",
            ["platPatches"] = "External", ["g4Patcher"] = "External",
        };

        // Words a search should hit beyond the title and description.
        private static readonly Dictionary<string, string> KeywordsOf = new Dictionary<string, string>
        {
            ["trainerCustomPokeballs"] = "pokeball ball capsule seals trainer party apricorn net ultra",
            ["arm9"] = "synthetic overlay memory expansion expand required", ["matrix"] = "matrix 0 map size expand", ["dynamicHeaders"] = "header narc allocate headers",
            ["scrcmdRepoint"] = "script command table custom commands", ["trainerClassMetadata"] = "gender prize eye contact music vs intro class", ["vsIntroTimings"] = "vs intro timing flash slide hold class encounter effect", ["vsClassTableExpanded"] = "vs intro class table room rows music expand",
            ["trainerClassTablesExpanded"] = "class tables expand", ["classIntros"] = "vs intro mugshot class style music diamond pearl platinum", ["trainerEncounterBgmRepointed"] = "encounter music bgm table", ["trainerShiny"] = "shiny trainer party",
            ["sentenceCase"] = "names capital case pokemon", ["itemSentenceCase"] = "names capital case items", ["trainerNames"] = "trainer name length text",
            ["sameHeldItemOdds"] = "held item odds wild", ["itemStandardize"] = "item numbers scripts ground items order",
            ["punchingMovesExpanded"] = "punch punching iron fist move list table expand repoint", ["soundMovesExpanded"] = "sound soundproof move list table expand repoint ai", ["regionalDexCount"] = "regional pokedex dex size count complete professor rating", ["evolutionSlots"] = "evolution evolutions evo slots methods more expand", ["typeChartExpanded"] = "type chart matchups effectiveness expand", ["swarmTableExpanded"] = "swarm swarms outbreak table expand rows", ["bpShopExpanded"] = "battle point bp shop counter tm exchange expand", ["martsExpanded"] = "mart marts shop poke mart items custom expand", ["pickupSlots"] = "pickup ability items level range slots rare independent", ["bugContestPrizes"] = "bug catching contest prize prizes reward first place national park stones", ["shinyOdds"] = "shiny odds rate chance legal wild egg roamer",
            ["fieldMenuColours"] = "bottom screen menu buttons colours palette", ["speechBoxColours"] = "text message speech box battle colour color green pink font palette", ["bdhcam"] = "camera cameras dynamic", ["buildingRotation"] = "building rotation map editor", ["disableTextures"] = "textures dynamic disable", ["hpBarText"] = "hp bar health gauge name level numbers text box background white transparent clear battle", ["buttonFrames"] = "battle button buttons flash press palette colour touch screen bottom command fight art tiles", ["fightIcon"] = "battle pokemon icon fight bottom touch screen move size scale rotate flip",
            ["partyPanelSize"] = "party menu panel size resize width height square layout pokemon slots",
            ["bannerPosition"] = "place name banner location popup sign town route position move",
            ["bannerMotion"] = "place name banner popup animation slide direction bottom ease bounce fade pixelate mosaic",
            ["summaryFonts"] = "summary screen font fonts text size small narrow pokewalker names",
            ["bottomPalettes"] = "summary pokedex party bag pc box boxes bottom screen palette palettes colours 256 extended background picture import",
            ["bagButtons"] = "bag item items buttons move layout touch cursor icon",
            ["optionsMenu"] = "options text speed faster instant menu lock remove row battle style set", ["screenPositions"] = "screens layout move window position start menu ball berries markings options hall of fame item action",
            ["partyFonts"] = "party menu font fonts text size small narrow pokewalker names",
            ["hpBarFonts"] = "hp bar battle font fonts text size small narrow pokewalker names", ["extraFonts"] = "extra more new add font fonts slots custom letters",
            ["platPatches"] = "external platinum patches link", ["g4Patcher"] = "external asm code injection armips patches link kalaay",
        };

        private string _search = "";
        /// <summary>Narrows every tab to the patches whose title, description, author or keywords contain the text.</summary>
        public string Search
        {
            get => _search;
            set
            {
                _search = value ?? ""; OnPropertyChanged();
                foreach (PatchTabViewModel tab in Tabs) tab.Filter(_search);
                if (SelectedTab >= 0 && SelectedTab < Tabs.Count && Tabs[SelectedTab].Rows.Count > 0) return;
                int first = Tabs.ToList().FindIndex(t => t.Rows.Count > 0);
                if (first >= 0) SelectedTab = first;
            }
        }

        private int _selectedTab;
        public int SelectedTab { get => _selectedTab; set { _selectedTab = value; OnPropertyChanged(); } }

        private int _columns = 1;
        /// <summary>Cards per row, decided by the window from its width.</summary>
        public void SetColumns(int columns)
        {
            if (columns == _columns) return;
            _columns = columns;
            foreach (PatchTabViewModel tab in Tabs) tab.Columns = columns;
        }

        /// <summary>Shows one patch: its tab, narrowed to it by its key. Clearing the search shows the rest.</summary>
        public void ShowOnly(string key)
        {
            // The patch's title reads better in the search box than its key, and still finds only it.
            Search = Patches.FirstOrDefault(p => p.Key == key)?.Title ?? key;
            GoToTab(TabOf.TryGetValue(key, out string tab) ? tab : "Other");
        }

        /// <summary>Clears the search and opens the tab holding the patch a row needs first.</summary>
        public void ShowRequired(string key)
        {
            Search = "";
            GoToTab(TabOf.TryGetValue(key, out string tab) ? tab : "Other");
        }

        /// <summary>Switches to the tab a patch's requirement lives on.</summary>
        public void GoToTab(string name)
        {
            int at = Tabs.ToList().FindIndex(t => t.Name == name);
            if (at >= 0) SelectedTab = at;
        }

        private string _headerNote;
        public string HeaderNote
        {
            get => _headerNote;
            private set { _headerNote = value; OnPropertyChanged(); }
        }

        private bool _canGenerateCredits;
        public bool CanGenerateCredits
        {
            get => _canGenerateCredits;
            private set { _canGenerateCredits = value; OnPropertyChanged(); }
        }

        // Design-time
        public PatchToolboxViewModel() { Refresh(); }

        /// <summary>Re-query every patch's status (a single patch can enable another, e.g. ARM9 → BDHCam).</summary>
        public void Refresh()
        {
            Patches.Clear();
            CanGenerateCredits = AvaloniaEditorLauncher.IsRomLoaded;

            if (!AvaloniaEditorLauncher.IsRomLoaded)
            {
                HeaderNote = "No ROM is loaded.";
                return;
            }

            HeaderNote = "Some patches can't be undone";
            _statuses = DSPRE.PatchToolboxLogic.GetPatchStatuses();
            foreach (PatchToolboxLogic.PatchInfo p in _statuses)
                Patches.Add(new PatchRowViewModel(p, KeywordsOf.TryGetValue(p.Key, out string words) ? words : ""));
            BuildTabs();
        }

        private void BuildTabs()
        {
            int keep = _selectedTab;
            Tabs.Clear();
            foreach (string name in TabNames)
            {
                List<PatchRowViewModel> rows = Patches.Where(r => (TabOf.TryGetValue(r.Key, out string t) ? t : "Other") == name).ToList();
                if (rows.Count == 0) continue;
                foreach (PatchRowViewModel row in rows) row.PlacedOn(name);
                PatchTabViewModel tab = new PatchTabViewModel(name, rows) { Columns = _columns };
                tab.Filter(_search);
                Tabs.Add(tab);
            }
            SelectedTab = keep >= 0 && keep < Tabs.Count ? keep : 0;
        }

        private List<DSPRE.PatchToolboxLogic.PatchInfo> _statuses = new();

        /// <summary>Credits for the patches this ROM has, ready to paste.</summary>
        public string CreditsText()
        {
            DSPRE.PatchToolboxLogic.MarkCreditsHandled();
            return DSPRE.PatchToolboxLogic.CreditsText(DSPRE.PatchToolboxLogic.AppliedCreditKeys(_statuses));
        }

        /// <summary>Apply the patch for <paramref name="row"/>, then refresh all statuses.</summary>
        public void Apply(PatchRowViewModel row)
        {
            if (row == null || !row.CanApply) return;
            HashSet<DSPRE.RomInfo.DirNames> written = new HashSet<DSPRE.RomInfo.DirNames>();
            void Note(DSPRE.RomInfo.DirNames dir, int id, byte[] before, byte[] after) => written.Add(dir);
            DSPRE.ArchiveMembers.Written += Note;
            try { DSPRE.PatchToolboxLogic.ApplyByKey(row.Key); }   // shows its own confirm/result prompts
            finally { DSPRE.ArchiveMembers.Written -= Note; }
            AppEvents.RaiseRomPatchStateChanged();         // any open editor gating on a patch flag re-checks
            foreach (DSPRE.RomInfo.DirNames dir in written) AppEvents.RaiseArchiveMemberSaved(dir);
            // The sentence-case patches rewrite names that open editors list.
            if (row.Key == "sentenceCase" || row.Key == "itemSentenceCase") AppEvents.RaiseNamesChanged();
            Refresh();
        }
    }

    /// <summary>One tab of the toolbox: the patches of one area, narrowed by the search box.</summary>
    public class PatchTabViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public string Name { get; }
        private readonly List<PatchRowViewModel> _all;
        public ObservableCollection<PatchRowViewModel> Rows { get; } = new ObservableCollection<PatchRowViewModel>();
        public string Header => Rows.Count == _all.Count ? Name : $"{Name} ({Rows.Count})";

        public PatchTabViewModel(string name, List<PatchRowViewModel> rows) { Name = name; _all = rows; }

        private int _columns = 1;
        public int Columns
        {
            get => _columns;
            set { if (_columns == value) return; _columns = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Columns))); }
        }

        public void Filter(string search)
        {
            Rows.Clear();
            foreach (PatchRowViewModel row in _all)
                if (string.IsNullOrWhiteSpace(search) || row.Matches(search)) Rows.Add(row);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Header)));
        }
    }

    /// <summary>One row in the toolbox: a patch's title, description and current state.</summary>
    public class PatchRowViewModel
    {
        private readonly string _keywords;
        public bool Matches(string search) =>
            SearchMatch.Contains(Title, search) || SearchMatch.Contains(Description, search)
            || SearchMatch.Contains(AuthorText, search) || SearchMatch.Contains(_keywords, search) || SearchMatch.Contains(Key, search);

        /// <summary>The tab holding the patch this one needs first, shown as a link in place of the status.</summary>
        public string RequiresTab { get; private set; }
        /// <summary>The key of the patch this one needs first.</summary>
        public string RequiresKey { get; private set; }
        public bool HasRequires => RequiresTab != null;
        public bool ShowStatusText => RequiresTab == null;
        // An unsupported status can carry a second line naming the versions the patch works on, shown apart from it.
        public string StatusHead => StatusText?.Split('\n')[0];
        public string StatusNote => StatusText != null && StatusText.Contains('\n') ? StatusText[(StatusText.IndexOf('\n') + 1)..] : null;
        public bool HasStatusNote => ShowStatusText && StatusNote != null;
        public string RequiresButtonText => "Go to " + RequiresTab;
        /// <summary>A link to the tab the row already sits on says nothing, so it becomes the plain status.</summary>
        internal void PlacedOn(string tab) { if (RequiresTab == tab) RequiresTab = null; }
        public string Key { get; }
        public string Title { get; }
        public string Description { get; }
        public string AuthorText { get; }
        public bool HasAuthor => AuthorText != null;
        public string StatusText { get; }
        public bool CanApply { get; }
        public string ButtonText { get; }
        public IBrush StatusBrush { get; }
        public string Link { get; }
        public bool HasLink => Link != null;
        /// <summary>Further reading on what the patch changes, shown as a Guide button.</summary>
        public string Guide { get; }
        public bool HasGuide => Guide != null;
        public bool ShowApply => Link == null;
        public List<PatchPartViewModel> Parts { get; } = new List<PatchPartViewModel>();
        public bool HasParts => Parts.Count > 0;
        /// <summary>The patch's notes, for the Notes button.</summary>
        public string Notes { get; }

        public PatchRowViewModel(DSPRE.PatchToolboxLogic.PatchInfo p, string keywords = "")
        {
            _keywords = keywords;
            Notes = DSPRE.PatchNotes.For(p);
            Key = p.Key;
            Title = p.Title;
            Description = p.Description;
            AuthorText = string.IsNullOrEmpty(p.Author) ? null : "by " + p.Author;
            Link = p.Link;
            Guide = p.Guide;
            if (p.Parts != null)
                foreach (PatchToolboxLogic.PatchPart part in p.Parts)
                    Parts.Add(new PatchPartViewModel(part));

            switch (p.State)
            {
                case DSPRE.PatchToolboxLogic.PatchState.Applied when HasParts:
                    StatusText = $"{Parts.Count(part => part.Applied)} of {Parts.Count} found";
                    StatusBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
                    break;
                case DSPRE.PatchToolboxLogic.PatchState.Unsupported when HasParts:
                    StatusText = "None found";
                    StatusBrush = new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E));
                    break;
                case DSPRE.PatchToolboxLogic.PatchState.Applied:
                    StatusText = "Applied";
                    CanApply = false;
                    ButtonText = "Applied";
                    StatusBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32));
                    break;
                case DSPRE.PatchToolboxLogic.PatchState.Unsupported:
                    StatusText = p.Reason ?? "Unsupported";
                    CanApply = false;
                    ButtonText = "N/A";
                    StatusBrush = new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E));
                    break;
                default:
                    StatusText = p.Reason ?? "Available";
                    CanApply = true;
                    ButtonText = string.IsNullOrEmpty(p.ActionLabel) ? "Apply" : p.ActionLabel;
                    StatusBrush = new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0));
                    break;
            }
            if (p.State == DSPRE.PatchToolboxLogic.PatchState.Unsupported && (p.Reason ?? "").StartsWith("Requires ARM9", System.StringComparison.Ordinal))
                (RequiresTab, RequiresKey) = ("Foundation", "arm9");
            else if (p.State == DSPRE.PatchToolboxLogic.PatchState.Unsupported && (p.Reason ?? "").StartsWith("Requires trainer class metadata", System.StringComparison.Ordinal))
                (RequiresTab, RequiresKey) = ("Trainers", "trainerClassMetadata");
        }
    }

    /// <summary>One patch inside a group another tool applies, found or not.</summary>
    public class PatchPartViewModel
    {
        public string Key { get; }
        public string Title { get; }
        public bool Applied { get; }
        public string StatusText { get; }
        public IBrush StatusBrush { get; }

        public PatchPartViewModel(DSPRE.PatchToolboxLogic.PatchPart part)
        {
            Key = part.Key;
            Title = part.Title;
            Applied = part.Applied;
            StatusText = !part.Applied ? "Not found" : string.IsNullOrEmpty(part.Note) ? "Found" : "Found, " + part.Note;
            StatusBrush = new SolidColorBrush(part.Applied ? Color.FromRgb(0x2E, 0x7D, 0x32) : Color.FromRgb(0x9E, 0x9E, 0x9E));
        }
    }
}
