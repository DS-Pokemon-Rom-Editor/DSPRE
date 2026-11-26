using System.Collections.Generic;
using System.Text;

namespace DSPRE
{
    /// <summary>
    /// What each toolbox patch does, where its changes are edited afterwards, and anything to know before applying
    /// it, shown from the toolbox's Notes button. Patches without their own notes show their summary and credit.
    /// </summary>
    public static class PatchNotes
    {
        private static readonly Dictionary<string, string> Detail = new()
        {
            ["trainerCustomPokeballs"] =
                "What it does\n" +
                "Repurposes each trainer party member's ball capsule field as a Poké Ball item ID. " +
                "Zero keeps the default Poké Ball. Opponent trainers lose capsule seal effects. Existing nonzero " +
                "capsule values become item IDs, so review existing parties after applying.\n\n" +
                "Where to edit\n" +
                "The Trainer editor switches Ball Capsule to a Poké Ball picker, hides Edit and previews the item icon. " +
                "The picker offers the 16 original balls and the eight HGSS balls, including Apricorn balls and Sport Ball. " +
                "Park Ball isn't supported by the game's setter. Unknown values are preserved until replaced.\n\n" +
                "Requirements\n" +
                "HeartGold or SoulSilver, any language. No ARM9 expansion or synthetic overlay required. " +
                "Not compatible with hg-engine.",
            ["classIntros"] =
                "What it does\n" +
                "Each trainer class gets its own VS intro and battle music. Without it only gym leaders, the Elite Four, Team Galactic " +
                "and the Frontier Brains (the Tower Tycoon in Diamond and Pearl) have one. Gym leader and Elite Four intros take their " +
                "own portrait, name and colours in Platinum, or a face cut from any class's battle sprite in Diamond and Pearl.\n\n" +
                "Where to edit\n" +
                "The VS intro editor's Class intros tab.\n\n" +
                "Good to know\n" +
                "The Battle Frontier (the Battle Tower in Diamond and Pearl), link and double battles, and in Platinum the Fight Area " +
                "tag battle with Volkner still pick their intro by the kind of battle.\n\n" +
                "Requirements\n" +
                "US or European English Diamond, Pearl or Platinum, with the ARM9 expansion. Not compatible with hg-engine.",
            ["trainerClassMetadata"] =
                "What it does\n" +
                "Each trainer class gets its own record in a/1/5/5 holding its gender, prize money, eye-contact music, " +
                "battle music and VS intro, in place of the game's shared tables. Classes can then be copied and the " +
                "last one removed.\n\n" +
                "Where to edit\n" +
                "Gender, prize, eye-contact and battle music: the Trainer editor's Classes tab, which also copies and " +
                "removes classes.\n" +
                "VS intro (style, name shown and art): the VS intro editor, which lists every class's own intro.\n\n" +
                "VS styles\n" +
                "0 Dynamic terrain/time: the Poké Ball intros. The game picks normal, water or cave from the tile the " +
                "player stands on, and early or late from the time of day (late from 20:00 to 03:59; cave battle " +
                "backgrounds always count as late).\n" +
                "1 Gym Leader / Rival: the portrait slides in with a banner and the VS mark. The name is a fixed " +
                "trainer name or the rival's saved name.\n" +
                "2 Elite Four / Champion: the portrait in the League frame against the player, with a clash shake.\n" +
                "3 Rocket Admin: the portrait over a backdrop.\n" +
                "4 Kimono Girl: shoji doors slide shut and open.\n" +
                "5 Red: a field of blocks sweeps across the screen.\n" +
                "6 Team Rocket: Rocket R's fly in and shrink away.\n" +
                "7 to 12: one fixed Poké Ball intro each (normal, water and cave, early then late).\n" +
                "13 Frontier Brain: like style 1, with the Frontier VS mark.\n\n" +
                "Requirements\n" +
                "US HeartGold or SoulSilver, the ARM9 expansion and a ds-rom project. Not compatible with hg-engine.",

            ["trainerShiny"] =
                "What it does\n" +
                "Party members ticked Shiny in the Trainer editor battle as shiny. The routine sits in the synthetic " +
                "overlay and the trainer party setup is pointed at it.\n\n" +
                "Where to edit\n" +
                "The Shiny box on each party member in the Trainer editor.\n\n" +
                "Requirements\n" +
                "US HeartGold or SoulSilver (or Italian HeartGold), the ARM9 expansion and a ds-rom project.",
            ["punchingMovesExpanded"] =
                "What it does\n" +
                "The battle code keeps the moves Iron Fist boosts as a list of 15 in its overlay. This moves the list into " +
                "the expanded ARM9 area with room for 64 and points the code at it. The Move data editor changes the " +
                "list only once it is here.\n\n" +
                "Where to edit\n" +
                "The Move data editor's Ability based group: tick Punching on a move.\n\n" +
                "Trainer AI\n" +
                "Nothing more to do: the AI scores a move's damage with Iron Fist counted, so it sees the new list.\n\n" +
                "Guide\n" +
                "https://ds-pokemon-hacking.github.io/docs/generation-iv/guides/editing_moves/#punching-moves\n\n" +
                "Requirements\n" +
                "US HeartGold, Platinum (Rev 1) or Diamond, the ARM9 expansion and a ds-rom project. Not compatible with hg-engine.\n\n" +
                "Research\n" +
                "The list, its count check and its pointer were documented by MrHam88 and the DS Pokémon Hacking wiki's move editing guide.",
            ["evolutionSlots"] =
                "What it does\n" +
                "The game reads a Pokémon's evolutions into a buffer of 7 slots and checks those 7 when a Pokémon levels up, " +
                "is traded or has an item used on it. This raises all four numbers to 42, the most the code's one-byte " +
                "buffer size allows, and pads every evolution file to fill the new buffer, since a shorter file would leave " +
                "leftover memory in the slots the game checks.\n\n" +
                "Where to edit\n" +
                "The Pokémon editor's Evolutions tab, which then lists 42 slots.\n\n" +
                "Limits\n" +
                "42 evolutions per Pokémon.\n\n" +
                "Requirements\n" +
                "US Diamond, Platinum (Rev 1) or HeartGold. Not for hg-engine, which sets its slots in its own source.",
            ["regionalDexCount"] =
                "What it does\n" +
                "The game checks the regional Pokédex against numbers built into its code: how many regional species " +
                "complete it, the professor's last rating step before he calls it complete, and in Diamond, Pearl and " +
                "Platinum the highest regional number it looks up. This sets them from the regional order saved in " +
                "Pokédex lists. Completion leaves out the mythicals the game ignores: Manaphy in Diamond and Pearl, Mew " +
                "and Celebi in HeartGold and SoulSilver.\n\n" +
                "Where to edit\n" +
                "Pokémon > Pokédex lists, Regional dex tab. Saving a different size there offers this patch.\n\n" +
                "Limits\n" +
                "The numbers are single bytes, so the regional Pokédex can hold at most 255 counted species. The " +
                "professor's earlier rating steps keep their numbers.\n\n" +
                "Requirements\n" +
                "US Diamond, Platinum (Rev 1) or HeartGold. Not for hg-engine.",
            ["soundMovesExpanded"] =
                "What it does\n" +
                "The battle code keeps the moves Soundproof blocks as a list of 12 in its overlay. This moves the list into " +
                "the expanded ARM9 area with room for 64 and points the code at it. The Move data editor changes the " +
                "list only once it is here.\n\n" +
                "Where to edit\n" +
                "The Move data editor's Ability based group: tick Sound on a move.\n\n" +
                "Trainer AI\n" +
                "The AI keeps its own list of sound moves in its overlay, which this patch doesn't change, so trainers " +
                "with the Basic flag may still use a new sound move into Soundproof. The DS Pokémon Hacking wiki's move " +
                "editing guide shows how to edit that table.\n\n" +
                "Guide\n" +
                "https://ds-pokemon-hacking.github.io/docs/generation-iv/guides/editing_moves/#sound-based-moves\n\n" +
                "Requirements\n" +
                "US HeartGold, Platinum (Rev 1) or Diamond, the ARM9 expansion and a ds-rom project. Not compatible with hg-engine.\n\n" +
                "Research\n" +
                "The list, its count check and its pointer were documented by MrHam88 and the DS Pokémon Hacking wiki's move editing guide.",
            ["pickupSlots"] =
                "What it does\n" +
                "In the game, each Pickup level range reads its nine items and two rare items from one shared sliding list. This gives every range its own items.\n\n" +
                "Where to edit\n" +
                "Items > Item tables (pickup, hidden, Rock Smash).\n\n" +
                "Requirements\n" +
                "Diamond, Pearl, Platinum, HeartGold or SoulSilver, with the ARM9 expansion. The toolbox lists which versions it works on. Not compatible with hg-engine.",
            ["bugContestPrizes"] =
                "What it does\n" +
                "Gives first place in the Bug Contest a list of up to 64 prizes, any items, and lets second and third place win any item, not only items up to #255.\n\n" +
                "Where to edit\n" +
                "Pokémon > Bug Contest editor, Prizes tab.\n\n" +
                "Requirements\n" +
                "HeartGold or SoulSilver, with the ARM9 expansion. Not compatible with hg-engine.",
            ["shinyOdds"] =
                "What it does\n" +
                "Wild Pokémon, gifts and roaming Pokémon get extra chances at a shiny, and eggs get one more. Every shiny is legal: its PID, IVs and nature match a normal shiny.\n\n" +
                "Where to edit\n" +
                "Pokémon > Shiny odds.\n\n" +
                "Requirements\n" +
                "English HeartGold or SoulSilver, with the ARM9 expansion and an unchanged shiny check. Not compatible with hg-engine.",
            ["martsExpanded"] =
                "What it does\n" +
                "Moves every mart into the expanded ARM9 area with room for 64 marts of 64 items. Every mart keeps its items.\n\n" +
                "Where to edit\n" +
                "Items > Mart editor, which can then add items and custom marts.\n\n" +
                "Requirements\n" +
                "Diamond, Pearl, Platinum, HeartGold or SoulSilver, with the ARM9 expansion. English dumps and the other versions DSPRE knows are supported. Not compatible with hg-engine.",
            ["bpShopExpanded"] =
                "What it does\n" +
                "Moves the Battle Point exchange counters and their prices into the expanded ARM9 area with room for 255 items on each counter.\n\n" +
                "Where to edit\n" +
                "Items > Battle Point shop.\n\n" +
                "Requirements\n" +
                "Platinum, with the ARM9 expansion. Not compatible with hg-engine.",
            ["swarmTableExpanded"] =
                "What it does\n" +
                "Moves the table of places a swarm can happen into the expanded ARM9 area with room for 255 rows.\n\n" +
                "Where to edit\n" +
                "Pokémon > Special encounters editor, Swarms tab.\n\n" +
                "Requirements\n" +
                "US HeartGold, SoulSilver, Platinum (Rev 1) or Diamond and the other versions DSPRE knows, with the ARM9 expansion. Not compatible with hg-engine.",
            ["typeChartExpanded"] =
                "What it does\n" +
                "Moves the type chart into the expanded ARM9 area with room for 253 matchups. The existing matchups are kept.\n\n" +
                "Where to edit\n" +
                "Pokémon > Type chart.\n\n" +
                "Requirements\n" +
                "Diamond, Pearl, Platinum, HeartGold or SoulSilver on the versions DSPRE knows, with the ARM9 expansion. Not compatible with hg-engine.",
            ["vsIntroTimings"] =
                "What it does\n" +
                "Lets each trainer class set its own VS intro timings: flashes, slides and holds. A timing left at 0 keeps the game's value.\n\n" +
                "Where to edit\n" +
                "Trainers > VS intro editor, Timings for the selected class.\n\n" +
                "Requirements\n" +
                "US HeartGold or SoulSilver, with the ARM9 expansion and the trainer class metadata patch. Not compatible with hg-engine.",
            ["trainerClassTablesExpanded"] =
                "What it does\n" +
                "Moves the trainer class gender and prize money tables into the synthetic overlay with room for 256 classes, so new classes can be added.\n\n" +
                "Where to edit\n" +
                "Trainers > Trainer editor, Classes tab.\n\n" +
                "Requirements\n" +
                "Platinum, with the ARM9 expansion. Not compatible with hg-engine.",
            ["trainerEncounterBgmRepointed"] =
                "What it does\n" +
                "Moves the eye-contact music table into the synthetic overlay with room for an entry per class, so more classes can have their own encounter music.\n\n" +
                "Where to edit\n" +
                "Trainers > Trainer editor, Classes tab.\n\n" +
                "Requirements\n" +
                "Platinum, with the ARM9 expansion. Not compatible with hg-engine.",
            ["vsClassTableExpanded"] =
                "What it does\n" +
                "HeartGold and SoulSilver pick a trainer class's VS intro and battle music from a table with a fixed number of rows. " +
                "This moves the table into the expanded ARM9 area with room for 255 classes. Every class keeps the intro it has now.\n\n" +
                "Where to edit\n" +
                "Trainers > VS intro editor.\n\n" +
                "Requirements\n" +
                "HeartGold or SoulSilver, with the ARM9 expansion. Not compatible with hg-engine.",
            ["bannerMotion"] =
                "What it does\n" +
                "The place-name banner can slide in from the top or bottom, or appear without sliding. It can move straight, ease, overshoot " +
                "or bounce, and fade or pixelate as it comes and goes.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Place-name banner layout. Press Play to watch it. The slide speeds set how long the slide takes.\n\n" +
                "Good to know\n" +
                "While a fading banner moves, a weather effect that also uses blending can flicker.\n\n" +
                "Requirements\n" +
                "Platinum, HeartGold or SoulSilver, any language, with the ARM9 expansion. Not compatible with hg-engine.",
            ["bannerPosition"] =
                "What it does\n" +
                "The place-name banner can sit anywhere on the screen instead of the top left corner.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Place-name banner layout. Its size, time on screen and slide speed need no patch.\n\n" +
                "Requirements\n" +
                "Platinum, HeartGold or SoulSilver, any language. No ARM9 expansion or synthetic overlay required.",
            ["partyPanelSize"] =
                "What it does\n" +
                "The Pokémon panels in the party menu can be any size up to 96 tiles, like 9 by 9 or 12 by 8, with the HP bar " +
                "anywhere inside them.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Party layout: the panel size, the HP bar strip and where each panel sits. Rebuild panel art, " +
                "Clear background and Rebuild cursor frame redraw the art for the new size.\n\n" +
                "Good to know\n" +
                "The old panel art doesn't fit a new size, so rebuild it or draw new art.\n\n" +
                "Requirements\n" +
                "Platinum, HeartGold or SoulSilver, any language. No ARM9 expansion or synthetic overlay. Not compatible with hg-engine.",
            ["bottomPalettes"] =
                "What it does\n" +
                "The bottom backgrounds of the summary screen, the bag and, on Platinum, the Pokédex, the party screen, the PC boxes and the naming screen get 256-colour " +
                "tiles and 16 palettes of 255 colours, so pictures imported there keep far more colours.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Summary, Pokédex, Party, Bag, PC boxes and Naming screen: import a picture onto the bottom background.\n\n" +
                "Requirements\n" +
                "Platinum, HeartGold or SoulSilver, any language. Needs the ARM9 expansion. Not compatible with hg-engine.",
            ["screenPositions"] =
                "What it does\n" +
                "The Screens editor can move these windows. Platinum: the Start menu's " +
                "Safari and Park ball count, the bag's Berries menu, the PC's markings and the Options title and entries. " +
                "HeartGold and SoulSilver: the trainer card's Hall of Fame mark and the bag's item action window.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Layout tabs for the Start menu, Bag, PC boxes, Options and Trainer card.\n\n" +
                "Requirements\n" +
                "Platinum, HeartGold or SoulSilver, except Japanese. Needs the ARM9 expansion. Not compatible with hg-engine.",
            ["optionsMenu"] =
                "What it does\n" +
                "The Options screen gets up to eight text speeds, including ones faster than Fast. Each speed gets a name in the editor. Any row can " +
                "be locked to one choice, and a locked row can be removed from the screen. New saves start with the values set in the editor.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Extra tab for Options.\n\n" +
                "Requirements\n" +
                "Platinum, HeartGold or SoulSilver, except Japanese. Needs the ARM9 expansion. Not compatible with hg-engine.",
            ["bagButtons"] =
                "What it does\n" +
                "Each of the six item buttons on the bag's bottom screen can move separately. Its art, item icon, cursor spot and " +
                "touch areas go with it, and pages with fewer items clear the unused buttons wherever they are.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Bag layout. Moving an item's text box moves its button.\n\n" +
                "Requirements\n" +
                "HeartGold or SoulSilver, any language. Needs the ARM9 expansion. Not compatible with hg-engine.",
            ["summaryFonts"] =
                "What it does\n" +
                "Each text box on the summary screen can use any of the game's fonts. The narrow Pokéwalker font fits long " +
                "names.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Summary layout, under each text box. The Font editor changes the letters themselves.\n\n" +
                "Good to know\n" +
                "The rest of the game uses the same fonts, so changing the Pokéwalker font also changes the Pokéwalker screens.\n\n" +
                "Requirements\n" +
                "English HeartGold or SoulSilver, with the ARM9 expansion. Not compatible with hg-engine.",
            ["hpBarFonts"] =
                "What it does\n" +
                "The Pokémon names on the HP bars in battle, and the Safari and Park ball counts, can use any of the game's fonts. " +
                "The narrow Pokéwalker font fits long names.\n\n" +
                "Where to edit\n" +
                "The Screens editor's HP bars, on the Name row. The Font editor changes the letters themselves.\n\n" +
                "Good to know\n" +
                "All the bars share one font. Other screens use these fonts too, so changing the Pokéwalker font also " +
                "changes the Pokéwalker screens.\n\n" +
                "Requirements\n" +
                "HeartGold or SoulSilver in English, French, German or Italian, or Spanish SoulSilver, with the ARM9 expansion. " +
                "Not compatible with hg-engine.",
            ["extraFonts"] =
                "What it does\n" +
                "The game gets room for 15 fonts instead of 6, and added fonts show in every font picker.\n\n" +
                "Where to edit\n" +
                "The Font editor's Add font copies the open font. Then draw its letters.\n\n" +
                "Good to know\n" +
                "Added fonts load when the game starts and stay loaded, so each one uses under 1 KB of memory all game.\n\n" +
                "Requirements\n" +
                "HeartGold or SoulSilver in any language but Japanese, with the ARM9 expansion. Not compatible with hg-engine.",
            ["partyFonts"] =
                "What it does\n" +
                "The Pokémon names in the party menu, and the line under them that says whether a TM can be learned, can use any of " +
                "the game's fonts. The narrow Pokéwalker font fits long names.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Party layout, on the name rows. The line under the names uses the same font. The Font editor changes the letters themselves.\n\n" +
                "Good to know\n" +
                "The rest of the game uses the same fonts, so changing the Pokéwalker font also changes the Pokéwalker screens.\n\n" +
                "Requirements\n" +
                "HeartGold or SoulSilver in English, French, German or Italian, or Spanish SoulSilver, with the ARM9 expansion. " +
                "Not compatible with hg-engine.",
            ["fightIcon"] =
                "What it does\n" +
                "The Pokémon icon beside FIGHT can be moved, resized, rotated and flipped. The icon no longer follows the FIGHT text, and the second Pokémon's icon in a double battle has a separate spot.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Battle screen, on the Command page of the Layout tab.\n\n" +
                "Good to know\n" +
                "Size goes up to 200%. A rotated icon can lose its corners past 140%.\n\n" +
                "Requirements\n" +
                "Platinum, HeartGold or SoulSilver, except Japanese. Not compatible with hg-engine.",
            ["buttonFrames"] =
                "What it does\n" +
                "Art can be imported onto the battle Command buttons. Each button press gets its own frames, so the tiles the game kept for pressed buttons are free for the art. " +
                "A pressed button shows the imported art plus what the game draws for the press.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Battle screen: Command buttons for the art and the Press tab for each press frame.\n\n" +
                "Requirements\n" +
                "Platinum, HeartGold or SoulSilver, except Japanese. Not compatible with hg-engine.",
            ["speechBoxColours"] =
                "What it does\n" +
                "Fills colours 3 and 4 of the speech and battle box text palette with green and pink. " +
                "The game leaves them empty, so {COLOR, 0, 3} and {COLOR, 0, 4} print black there.\n\n" +
                "Where to edit\n" +
                "Graphics, under Fonts: Speech and battle box colours, entries 7 to 10.\n\n" +
                "Requirements\n" +
                "Any game whose entries 7 to 10 are still empty. Korean games already use them.",
            ["fieldMenuColours"] =
                "What it does\n" +
                "Gives each button on the field menu its own normal and selected colours. " +
                "The girl's BAG shares its colours with the BAG.\n\n" +
                "Where to edit\n" +
                "The Screens editor's Bottom screen, on the Menu tab.\n\n" +
                "Requirements\n" +
                "HeartGold or SoulSilver, except Japanese. Not compatible with hg-engine.",
            ["hpBarText"] =
                "What it does\n" +
                "Removes the white box behind the name, level, HP, gender symbol and \"Lv\" in battle, so the HP bar art shows behind them.\n\n" +
                "Where to edit\n" +
                "Graphics > HP bar layout and Graphics > Battle screen. Their previews drop the box once the patch is in.\n\n" +
                "Requirements\n" +
                "US HeartGold, SoulSilver, Platinum (Rev 1) or Diamond, with the ARM9 expansion. Not compatible with hg-engine.",
        };

        // What every code patch changes, the room it takes and what it backs up. None can be removed by DSPRE.
        private static readonly Dictionary<string, (string Changes, string Storage, string Backups)> CodeChanges = new()
        {
            ["arm9"] = ("Two short code changes in the ARM9, a branch and a start-up routine, make the game load the synthetic overlay.",
                "Creates the synthetic overlay: 88 KB that the other code patches and DSPRE's moved tables live in.",
                "the ARM9 (the new synthetic overlay isn't backed up)"),
            ["bdhcam"] = ("A branch in the ARM9 and two code changes in overlay 5 (Platinum) or overlay 1 (HeartGold and SoulSilver) call the camera routine.",
                "The camera routine in the synthetic overlay at offset 0x115B0.",
                "the ARM9 and that overlay"),
            ["buildingRotation"] = ("Four bytes in overlay 5 (Diamond, Pearl and Platinum) or overlay 1 (HeartGold and SoulSilver) branch to the rotation routine.",
                "The rotation routine in the synthetic overlay, at the offset chosen when applying.",
                "that overlay"),
            ["trainerShiny"] = ("The ARM9's trainer party setup is pointed at the routine, and flag 0x40 is left out of the party member's ability.",
                "156 bytes in the synthetic overlay, at the offset chosen when applying.",
                "the ARM9"),
            ["trainerCustomPokeballs"] = ("Replaces the 84-byte ARM9 trainer capsule routine in place (0x72A44 in most versions).",
                "No additional space or synthetic overlay.", "the ARM9"),
            ["trainerClassMetadata"] = ("Hooks in the ARM9 and overlays 1, 12, 80, 115, 117, 118, 119 and 120 read each class's record, and a/1/5/5 holds a record per class.",
                "About 8 KB in the synthetic overlay, plus a/1/5/5.",
                "the ARM9, overlays 1, 12, 80, 115, 117, 118, 119 and 120 and the synthetic overlay, and of a/1/5/5 as unpacked/a155.narc"),
            ["classIntros"] = ("The ARM9's class intro switch jumps to the patch's routine, and overlay 5's pointers to one gym leader's intro record (Volkner's in Platinum, Roark's in Diamond and Pearl) and Aaron's point at the class's record instead.",
                "About 8.3 KB in the synthetic overlay: the routine and a 32-byte row for each of 256 classes.",
                "the ARM9, overlay 5 and the synthetic overlay"),
            ["vsIntroTimings"] = ("22 places in overlays 115, 117, 118 and 119 call a helper that looks up the battle's class.",
                "About 2.4 KB in the synthetic overlay: the helper and eight timings for each of 256 classes.",
                "overlays 115, 117, 118 and 119 and the synthetic overlay"),
            ["trainerClassTablesExpanded"] = ("The ARM9's gender table pointer and overlay 16's prize money table pointer are moved to the new tables.",
                "Two blocks of 288 bytes in the synthetic overlay, room for 256 classes each.",
                "the ARM9, overlay 16 and the synthetic overlay"),
            ["trainerEncounterBgmRepointed"] = ("The ARM9's two pointers to the eye-contact music table are moved to the new table. Giving a class music raises the entry count byte.",
                "About 1 KB in the synthetic overlay, room for an entry per class.",
                "the ARM9 and the synthetic overlay"),
            ["dynamicHeaders"] = ("The ARM9 stops reading its built-in header table: its references are rewritten so headers are loaded one at a time from a NARC (a/0/5/0 in HeartGold and SoulSilver, debug/cb_edit/d_test.narc in Platinum).",
                "No synthetic overlay space. The headers move into that NARC.",
                "the ARM9"),
            ["matrix"] = ("A few ARM9 instructions are changed so matrix 0 can be up to twice its size.",
                "None.",
                "the ARM9"),
            ["scrcmdRepoint"] = ("The ARM9's pointers to the script command table and its count are moved to the copy. No command is added.",
                "About 3.4 KB in the synthetic overlay, at the offset chosen when applying.",
                "the ARM9"),
            ["trainerNames"] = ("One ARM9 byte, the trainer name length, is raised.",
                "None.",
                "the ARM9"),
            ["sameHeldItemOdds"] = ("Two ARM9 bytes turn the same-item branch into one that always goes on to the odds.",
                "None.",
                "the ARM9"),
            ["punchingMovesExpanded"] = ("The battle overlay's pointer to the list and its count check (overlay 12 in HeartGold, 16 in Platinum, 11 in Diamond) are moved to the new list.",
                "160 bytes in the synthetic overlay.",
                "the battle overlay and the synthetic overlay"),
            ["soundMovesExpanded"] = ("The battle overlay's pointer to the list and its count check (overlay 12 in HeartGold, 16 in Platinum, 11 in Diamond) are moved to the new list.",
                "160 bytes in the synthetic overlay.",
                "the battle overlay and the synthetic overlay"),
            ["regionalDexCount"] = ("Two or three single-byte numbers in the ARM9's Pokédex code.",
                "None.",
                "the ARM9"),
            ["evolutionSlots"] = ("Four single-byte numbers in the ARM9's evolution check: its buffer size and the three slot loops. Every evolution file is padded with empty slots.",
                "None. Each evolution file grows from 44 to 252 bytes.",
                "the ARM9; the evolution files are copied to backups/evolutions in the project"),
            ["typeChartExpanded"] = ("The battle overlay's pointers to the chart and Conversion 2's count are moved to the new chart. In Diamond, Pearl and Platinum the Pokétch's copy is rewritten.",
                "About 800 bytes in the synthetic overlay, room for 253 matchups.",
                "the battle overlay and the synthetic overlay"),
            ["swarmTableExpanded"] = ("The swarm code's table pointers and row count are moved to the new table. Saving with more or fewer rows changes the count byte.",
                "About 1 KB in the synthetic overlay, room for 255 rows.",
                "the code file holding the swarm code and the synthetic overlay"),
            ["bpShopExpanded"] = ("The ARM9's two counter list pointers and overlay 7's price lookup are moved to the new lists. Saving changes the price count byte.",
                "About 2 KB in the synthetic overlay, room for 255 items on each counter.",
                "the ARM9, overlay 7 and the synthetic overlay"),
            ["pickupSlots"] = ("The Pickup code's range clamp becomes a multiply, and its two item list pointers are moved to the new tables.",
                "About 400 bytes in the synthetic overlay: a common and a rare item table, nine items for each of the ten level ranges.",
                "the Pickup overlay and the synthetic overlay"),
            ["bugContestPrizes"] = ("The prize code in overlay 24 reads every place's prize from the new table instead of setting it in the code.",
                "About 170 bytes in the synthetic overlay: second, third, everyone else and 64 slots for first place.",
                "overlay 24 and the synthetic overlay"),
            ["shinyOdds"] = ("21 calls in the ARM9 and overlay 2 that make wild, gift, roaming and egg Pokémon go through the patch first.",
                "About 1.2 KB in the synthetic overlay: the patch's code and the odds.",
                "the ARM9, overlay 2 and the synthetic overlay"),
            ["vsClassTableExpanded"] = ("The ARM9's pointer to the class table and the count its search stops at are changed to the new table.",
                "About 0.5 KB in the synthetic overlay.",
                "the ARM9 and the synthetic overlay"),
            ["bannerMotion"] = ("Both slide steps call the patch's routine. It looks up the banner's scroll and its fade or pixelation for each step.",
                "About 0.9 KB in the synthetic overlay.",
                "the banner's overlay and the synthetic overlay"),
            ["screenPositions"] = ("Where the game uses one register for two values, the two instructions become a call to a short routine that sets each value separately. Platinum's Options title and entries get their own x in place of a copy of the layer number.",
                "A few bytes in the synthetic overlay for each window.",
                "the ARM9 (Platinum), the overlays with each window's code and the synthetic overlay"),
            ["bannerPosition"] = ("Rewrites 14 instructions in the banner's window function to use the column and row set in the editor instead of 0.",
                "No additional space or synthetic overlay.",
                "the banner's overlay"),
            ["partyPanelSize"] = ("Changes the 16 by 6 panel size in place in seven of the ARM9's party menu functions: 76 instructions on HeartGold and SoulSilver, 83 on Platinum.",
                "No additional space or synthetic overlay.",
                "the ARM9"),
            ["optionsMenu"] = ("The text printer reads its delay from a table of paces, one per saved speed. The getters for sound, battle style, battle scene and button mode return a locked row's value. The Options screen places its rows from tables in the patch's block, and new saves take their values from it.",
                $"{DSPRE.ROMFiles.OptionsMenuPatch.BlockLength} bytes in the synthetic overlay.",
                "the ARM9, the Options screen's overlay, the Options text and the synthetic overlay"),
            ["bagButtons"] = ("The four calls that draw the bag's item buttons go to the patch's routines. They clear the slots a page doesn't fill, from lists DSPRE writes for the current button spots. The button maps keep their edge and frame art in rows below the screen.",
                $"{DSPRE.ROMFiles.BagButtonsPatch.BlockLength} bytes in the synthetic overlay.",
                "overlay 15, the synthetic overlay and the bag's button screens"),
            ["bottomPalettes"] = ("Each screen's bottom palette loads go through the patch's routines, which also load the extended palettes. Each screen's VRAM bank table and bottom background template turn them on. In HeartGold and SoulSilver, the bag's pocket colours are copied into the extended palettes too.",
                "56 bytes in the synthetic overlay for each of the summary screen, the party screen and Platinum's bag, 204 for the HeartGold and SoulSilver bag, 336 for the PC boxes, 148 for the Pokédex, and new drawing and palette members in their graphics.",
                "the ARM9, the Pokédex, bag and PC overlays, the synthetic overlay and the screens' graphics"),
            ["summaryFonts"] = ("The ARM9 prints the summary screen's text through the patch's routine.",
                "About 1.2 KB in the synthetic overlay, with a font table that has room for every summary screen window.",
                "the ARM9 and the synthetic overlay"),
            ["hpBarFonts"] = ("Battle loads two more fonts through the patch's routine, and the HP bar prints go through a short stub that picks their font.",
                "About 400 bytes in the synthetic overlay.",
                "overlay 12 and the synthetic overlay"),
            ["extraFonts"] = ("The ARM9's font code uses tables in the patch's block, with room for 15 fonts, and loads the added fonts at boot.",
                "About 540 bytes in the synthetic overlay.",
                "the ARM9 and the synthetic overlay"),
            ["partyFonts"] = ("The party menu prints its names, and the line under them, through the patch's routine.",
                "About 1.1 KB in the synthetic overlay, with a font table that has room for every party menu window.",
                "the ARM9 and the synthetic overlay"),
            ["hpBarText"] = ("Six calls and twelve copies in the battle overlay go through the patch's routine: overlay 12 in HeartGold and SoulSilver, 16 in Platinum. Diamond has five calls and eleven copies in overlay 11.",
                "140 bytes in the synthetic overlay.",
                "the battle overlay and the synthetic overlay"),
            ["fieldMenuColours"] = ("Overlay 27's colour routines and the menu's exit check change, and the button palette file grows.",
                "No additional space or synthetic overlay.",
                "overlay 27"),
            ["fightIcon"] = ("Changes the code in the battle overlay that places the icon beside FIGHT.",
                "No additional space or synthetic overlay.",
                "the battle overlay"),
            ["buttonFrames"] = ("The battle overlay's press loop, buffer sizes and press tables change, and the touch screen files grow.",
                "No additional space or synthetic overlay.",
                "the battle overlay"),
            ["martsExpanded"] = ("The ARM9's common mart pointer and specialty mart pointer table are moved to the new layout. Saving changes the common mart's count byte.",
                "About 8.7 KB in the synthetic overlay, room for 64 marts of 64 items.",
                "the ARM9 and the synthetic overlay"),
        };

        /// <summary>The notes for a patch, with where an installed copy sits when that can be read back.</summary>
        public static string For(PatchToolboxLogic.PatchInfo patch)
        {
            if (patch == null) return "";
            StringBuilder text = new StringBuilder();
            // A patch with its own notes says what it does there; the rest show their summary.
            text.Append(Detail.TryGetValue(patch.Key, out string detail) ? detail : patch.Description).Append("\n\n");
            if (CodeChanges.TryGetValue(patch.Key, out (string Changes, string Storage, string Backups) code))
                text.Append("Changes\n").Append(code.Changes).Append("\n\n")
                    .Append("Storage\n").Append(code.Storage).Append("\n\n")
                    .Append("Backups\n").Append("Applying keeps .backup copies of ").Append(code.Backups).Append(".\n\n")
                    .Append("Removal\n").Append("DSPRE can't remove it. Restore the backups to undo it, before anything else changes those files.\n\n");
            if (patch.Key == "trainerClassMetadata" && patch.State == PatchToolboxLogic.PatchState.Applied &&
                TrainerClassMetadataPatch.InstalledOffset() is uint offset)
                text.Append("Installed at\nSynthetic overlay offset 0x").Append(offset.ToString("X"))
                    .Append(" (runtime address 0x").Append((RomInfo.SynthOverlayLoadAddress + offset).ToString("X8")).Append(").\n\n");
            string credit = PatchToolboxLogic.CreditLine(patch.Key);
            if (credit != null) text.Append("Credits\n").Append(credit).Append('.');
            return text.ToString().TrimEnd();
        }
    }
}
