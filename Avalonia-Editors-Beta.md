# Avalonia editors (Beta)

[Stable editors](Avalonia-Editors-Stable.md)

Feedback issues were matched by title and the Feedback type. Feature requests carry the `enhancement` label. Use `--beta` in Release builds to access beta editors.

| Group | Menu entry | Type | Availability | In v2.3.4.7? | Feedback | Feature requests | Review notes |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Pokémon | Pokéathlon stats (Pokémon editor feature) | Beta feature | Pokémon editor; HGSS-specific data | No |  | [CuddlesTheTiger - #263 Pokeathlon stats in Pokemon Editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/263) | Feature is nested in the Pokémon editor; included to show its separate beta gate. |
| Pokémon | Form editor (hg-engine) | Editor | Requires hg-engine folder/linkage | No |  |  |  |
| Pokémon | Ability flags (hg-engine) | Editor | Requires hg-engine folder/linkage | No |  |  |  |
| Pokémon | Battle tables (hg-engine) | Editor | Requires hg-engine folder/linkage | Partial |  |  | Do not treat the v2 Table Editor as equivalent. |
| Pokémon | Growth curves | Editor | General | No |  | [DevHam88 - #256 Edit EXP requirements for existing growth curves](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/256) |  |
| Pokémon | Breeding items | Editor | General | No |  | [DevHam88 - #265 Incense offspring/breeding logic](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/265) |  |
| Pokémon | Follower talk | Editor | HGSS feature/data | No |  |  |  |
| Pokémon | Friendship changes | Editor | General | No |  | [DevHam88 - #268 Friendship event modifiers](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/268) |  |
| Pokémon | Move animations & battle scripts | Editor | General; hg-engine linkage may affect availability | No | [Mixone-FinallyHere - #301 Move and Move animation Editing](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/301) |  |  |
| Pokémon | Move backgrounds | Editor | Game-dependent | No |  |  |  |
| Pokémon | Type chart | Editor | General | No |  | [DevHam88 - #267 Type Chart Editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/267) |  |
| Pokémon | Move tutors | Editor | Platinum/HGSS-specific | No |  | [DevHam88 - #259 Move Tutor - Tutorable Moves + Species Compatibility](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/259) |  |
| Pokémon | Encounter slot odds | Editor | General | No |  |  | Related issue [DevHam88 - #269 Global encounter-slot probabilities](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/269) is issue type Feature, but the current list did not show the `enhancement` label, so it is excluded from the requested label-based column. |
| Pokémon | Wild held items | Editor | General | No |  | [DevHam88 - #266 Wild held item probabilities (global)](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/266) |  |
| Pokémon | Shiny odds | Editor | General | No |  |  |  |
| Pokémon | Swarms (special encounters feature) | Beta feature | Special encounters editor; game-dependent | No | [pattyGH83 - #315 Encounter Editors](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/315) | [DevHam88 - #270 Swarm locations](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/270) |  |
| Pokémon | Roamers (special encounters feature) | Beta feature | Special encounters editor; game-dependent | Partial | [pattyGH83 - #315 Encounter Editors](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/315) |  |  |
| Pokémon | Bug Contest editor | Editor | HGSS-specific | Partial | [pattyGH83 - #315 Encounter Editors](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/315)<br>[DevHam88 - #293 Encounter Editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/293) | [DevHam88 - #264 Bug Catching Contestants](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/264) | Also see legacy Bug Contest encounter editor source. |
| Pokémon | Wild Pokémon intro editor | Editor | General/game-dependent | No |  |  |  |
| Trainers | Pokégear phone book | Editor | HeartGold/SoulSilver only | No |  |  |  |
| Trainers | VS intro editor | Editor | Game-dependent | No |  |  |  |
| Items | Mart editor | Editor | Game-dependent mart formats | No |  | [i0brendan0 - #252 Shop Editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/252) |  |
| Items | Berry data | Editor | General | No |  | [i0brendan0 - #254 Berry Data Editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/254) |  |
| Items | Battle Point shop | Editor | Game/facility-dependent | No |  | [i0brendan0 - #258 Battle Park/Battle Frontier Shop Editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/258) |  |
| Items | Underground mining | Editor | Diamond/Pearl/Platinum feature | No |  | [i0brendan0 - #253 Mining Chance Editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/253) |  |
| Text | Font editor | Editor | Game-dependent font archives | No |  |  |  |
| World | Walking the map (map/event feature) | Beta feature | Map editor / Event editor | No |  |  |  |
| World | Animated preview (map/event feature) | Beta feature | Map editor / Event editor | No |  |  |  |
| World | Tile boundary overlay (map/event feature) | Beta feature | Map editor / Event editor | No |  |  |  |
| World | Distortion World | Editor | Platinum-specific | No |  |  |  |
| Graphics / Screens submenu | Battle screen | Screen editor route | Game-dependent screen resources | Partial |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics | Battle screen editor | Editor | Game-dependent battle UI resources | Partial |  |  | Separate registered editor from the Screens submenu route. |
| Graphics / Screens submenu | HP bars | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics | HP bar layout editor | Editor | Game-dependent battle UI resources | No |  |  | Separate registered editor from the Screens submenu route. |
| Graphics / Screens submenu | Party | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics / Screens submenu | Bag | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics / Screens submenu | PC boxes | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics / Screens submenu | Options | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics / Screens submenu | Main menu | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics / Screens submenu | Start menu | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics / Screens submenu | Trainer card | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics | Trainer card editor | Editor | Game-dependent assets | No |  |  | Separate registered editor from the Screens submenu route. |
| Graphics / Screens submenu | Naming screen | Screen editor route | Game-dependent screen resources | No |  |  | Distinct from the standalone Naming Screen editor below. |
| Graphics / Screens submenu | Pokédex | Screen editor route | Game-dependent screen resources | No |  |  | All entries in this submenu use the beta-gated ScreensEditorView. |
| Graphics | Pokédex graphics editor | Editor | Game-dependent assets | No |  |  | Separate registered editor. |
| Graphics / Screens submenu | Summary | Screen editor route | Game-dependent screen resources | No |  |  |  |
| Graphics | Summary screen editor | Editor | Game-dependent assets | No |  |  | Separate registered editor from the Screens submenu route. |
| Graphics / Screens submenu | Place-name banner | Screen editor route | Game-dependent screen resources | No |  |  |  |
| Graphics / Screens submenu | Bottom screen | Screen editor route | Game-dependent screen resources | No |  |  |  |
| Graphics | Bottom screen editor | Editor | Game-dependent assets | No |  |  | Separate registered editor from the Screens submenu route. |
| Graphics / Screens submenu | Pokégear | Screen editor route | HGSS-specific | No |  |  |  |
| Graphics / Screens submenu | Title screen | Screen editor route | Game-dependent screen resources | No |  |  |  |
| Graphics | Title screen editor | Editor | Game-dependent assets | No |  |  | Separate registered editor from the Screens submenu route. |
| Graphics | Battle scenes | Browser/editor | Game-dependent | No |  |  |  |
| Graphics | Dungeon cut-in editor | Editor | Game-dependent | No |  |  |  |
| Graphics | Game icon & banner | Editor | ds-rom project/assets | No |  |  |  |
| Graphics | Cell animations | Editor | Game-dependent | No |  |  |  |
| Graphics | Particle library | Editor | Game-dependent | No |  |  | Menu opens the library; the particle editor is launched from it. |
| Graphics | Particle editor (opened from particle library) | Editor | Game-dependent | No |  |  | Explicitly registered as a separate beta view. |
| Graphics | Ball capsules | Editor | Game-dependent | No |  |  |  |
| Graphics | Picture to background | Editor | Game-dependent background format | No |  |  |  |
| Audio | Audio editor | Editor | Audio backend and game formats | No | [Mixone-FinallyHere - #302 Audio editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/302)<br>[pattyGH83 - #274 Audio Editor](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/issues/274) |  |  |
| Tools | Validation and where used | Editor/tool | Project-dependent | No |  |  |  |
| File (hg-engine) | hg-engine ROM review | Editor/tool | Requires hg-engine build/project | No |  |  | Also gated by hg-engine build availability. |
