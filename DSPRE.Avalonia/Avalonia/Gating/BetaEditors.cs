using System.Collections.Generic;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>Editors still being tried out, hidden unless DSPRE starts with --beta.</summary>
    public sealed class BetaEditors : HiddenEditors
    {
        public BetaEditors() : base(Condition.NoBeta)
        {
        }

        // Only editors new in 3.0: hiding one that shipped in 2.x takes a working feature away.
        public override IReadOnlyDictionary<string, Entry> Entries { get; } = Build(
            ("AbilityFlagsEditorView", "Ability flags (hg-engine)", "Pokémon"),
            ("HgEngineTablesView", "Battle tables (hg-engine)", "Pokémon"),
            ("AudioEditorView", "Audio editor", "Audio"),
            ("BallCapsuleEditorView", "Ball capsules", "Graphics"),
            ("BannerEditorView", "Game icon & banner", "Graphics"),
            ("BattleSceneBrowserView", "Battle scenes", "Graphics"),
            ("BattleScreenEditorView", "Battle screen", "Graphics"),
            ("BattleScriptEditorView", "Move animations & battle scripts", "Pokémon"),
            ("BerryDataEditorView", "Berry data", "Items"),
            ("BottomScreenEditorView", "Bottom screen", "Graphics"),
            ("BpShopEditorView", "Battle Point shop", "Items"),
            ("BugContestEditorView", "Bug Contest editor", "Pokémon"),
            ("BreedingItemsView", "Breeding items", "Pokémon"),
            ("CellAnimationEditorView", "Cell animations", "Graphics"),
            ("DistortionWorldView", "Distortion World", "World"),
            ("DungeonCutinEditorView", "Dungeon cut-in editor", "Graphics"),
            ("EncounterSlotOddsView", "Encounter slot odds", "Pokémon"),
            ("FollowerTalkEditorView", "Follower talk", "Pokémon"),
            ("FontEditorView", "Font editor", "Text"),
            ("FriendshipChangesView", "Friendship changes", "Pokémon"),
            ("GrowthCurveEditorView", "Growth curves", "Pokémon"),
            ("HgEngineFormEditorView", "Form editor (hg-engine)", "Pokémon"),
            ("HpBarLayoutEditorView", "HP bar layout", "Graphics"),
            ("HgeRomReviewView", "hg-engine ROM review", "File"),
            ("MartEditorView", "Mart editor", "Items"),
            ("MoveBackgroundEditorView", "Move backgrounds", "Pokémon"),
            ("MoveTutorEditorView", "Move tutors", "Pokémon"),
            ("ParticleEditorView", "Particle editor", "Graphics"),
            ("ParticleLibraryView", "Particles", "Graphics"),
            ("PokedexGraphicsEditorView", "Pokédex graphics", "Graphics"),
            ("PokegearPhoneBookView", "Pokégear phone book", "Trainers"),
            ("SummaryScreenEditorView", "Summary screen", "Graphics"),
            ("ScreensEditorView", "Screens", "Graphics"),
            ("ProjectChecksView", "Validation and where used", "Tools"),
            ("TilesetBuilderView", "Picture to background", "Graphics"),
            ("TitleScreenEditorView", "Title screen editor", "Graphics"),
            ("TrainerCardEditorView", "Trainer card editor", "Graphics"),
            ("TypeChartEditorView", "Type chart", "Pokémon"),
            ("UndergroundMiningView", "Underground mining", "Items"),
            ("VsIntroEditorView", "VS intro editor", "Trainers"),
            ("WildHeldItemOddsView", "Wild held items", "Pokémon"),
            ("ShinyOddsView", "Shiny odds", "Pokémon"),
            ("WildIntroEditorView", "Wild Pokémon intro editor", "Pokémon"));
    }
}
