# DSPRE 2.3 User Changelog

*Changes since [2.2](https://github.com/DS-Pokemon-Rom-Editor/DSPRE/blob/main/Changelogs/CHANGELOG_2.2_User.md).*

---

## 2.3.5
- HeartGold and SoulSilver: the Map Editor's collision painter now lists all 16 footstep sounds
  (sand, twigs, metal, wooden planks and more), each as walkable or blocked.
- Blocked tiles that also have a footstep sound now show as blocked instead of walkable.
- Diamond, Pearl and Platinum: the collision painter now only offers Walkable and Blocked, since
  these games ignore the other values.

---

## 2.3.4.7
- Fixed the Trainer Message Editor leaving old data behind on save, which could make deleted
  messages linger or show up on the wrong trainer.

---

## 2.3.4.6
- Fixed wrong names (abilities, types, moves and more) on Japanese ROMs.

---

## 2.3.4.5
- Level script files (such as HeartGold 266–733 and Platinum 502–1050) no longer look like wiped
  scripts in the Script Editor. It now says they are level script files and points you to
  "View level script" to edit them.

---

## 2.3.4.4
- Fixed the 2.3.4.3 script repair emptying a few original game scripts (such as Platinum 101, 164
  and 365) on save, even on unmodified ROMs.
- If your project has scripts emptied this way, DSPRE now offers to restore them when you open it,
  from your project files or from an older ROM or clean ROM you pick.
- Original game scripts without a header end marker, such as the Sunyshore Market script, now show
  their commands in the Script Editor instead of appearing empty.
- Fixed saving a ROM crashing when the Script Editor hadn't been opened yet.
- Fixed the Trainer Editor saving held items after "Items" was unticked, which broke the trainer
  and crashed the editor. Trainers already saved this way open correctly again.

---

## 2.3.4.3
- Fixed the Level Script Editor saving new triggers into the wrong script file on some empty
  level scripts, which then crashed the Script Editor. Script files already damaged by this are
  repaired automatically when possible.
- The Level Script Editor now refuses triggers the game would never run.

---

## 2.3.4.2
- No, that was not a donation button to pay for model tokens, and DSPRE did not grow an AI. The
  notice now only says that an external tool launched this version.
- No, 2.3.4.1.1 will never exist.

---

## 2.3.4.1
- Added a donation notice when using external tools that wrap our tool and code and request donations
  for one week of work with their AI to do so.

---

## 2.3.4
- Fixed the Event Editor on Spanish SoulSilver. It looked for the overworld sprite table in the
  wrong place, showed a warning and then crashed, leaving the map and events empty. The table is
  now found and overworld sprites show as normal. If the table ever can't be found on some other
  version, you still get the warning but the editor no longer crashes.

---

## 2.3.3
- The Ground Item Scripts window, opened from the Event Editor, can now change an existing entry
  instead of only adding and removing them. Selecting an entry loads its item and quantity into the
  boxes below, and Update Selected writes your changes back. If Overworld Item events already use
  that entry you are asked to confirm first, since all of them will give the new item.

---

## 2.3.2
- Fixed the trainer class picture never appearing in Diamond and Pearl. Those two games keep only a
  drawing and its colours for each class, where Platinum and HeartGold keep five files and animate
  them, so the editor was reading another class's files. Their artwork is also stored scrambled, the
  same way Pokémon battle sprites are. The picture now appears in the Trainer Editor, in the battle
  message editor and beside the Table Editor's VS Trainer list. Diamond and Pearl classes have no
  animation, so the frame box and Animate stay switched off for them.

---

## 2.3.1
- Fixed the Starter Pokémon Editor breaking the script that gives you your starter in Diamond, Pearl
  and Platinum. Those games keep the held item in that script rather than in a table, so the Held
  Item box was writing somewhere it should not. The box is now only offered on HeartGold and
  SoulSilver, and the editor points you at the script instead: on Platinum that is script file 427.
- Fixed the Battle Display preview drawing the front (enemy) sprite one pixel too low, reverting an
  adjustment made in 2.2.3 that turned out to be wrong.
- Fixed the Table Editor's VS Pokémon panel never saving. Save This Entry did nothing at all, so the
  species and effect combo you picked were never written to the ROM. Closing the Table Editor with
  unsaved changes in that panel also asked you nothing; it now does.

---

## 2.3

### Sprite Editor

- The Sprite Editor now shows one animation frame at a time, with 1 and 2 buttons beside each pose
  and an Animate button that cycles them. Poses that only ever had one frame drawn hide the buttons
  instead of offering a blank second frame.
- Added palette swatches under the Normal and Shiny sprites. Clicking a colour opens an editor with
  RGB and hex boxes, the colours you used recently, and slots you can pin your own colours to.
- Added sprite sheet import and export, for one gender or for both genders in a single image.
- Added an Import Wizard and an Export Wizard for moving several poses in or out at once.
- Alternate forms are now a dropdown next to the species picker instead of a separate mode you had
  to switch into, and picking one keeps the rest of the Pokémon Editor on the matching entry.
- Fixed the editor reading the wrong data for the species whose default form is stored in the
  alternate forms archive rather than the main one: Deoxys, Unown, Castform, Burmy, Wormadam,
  Cherrim, Shellos, Gastrodon, Arceus, and depending on the game Shaymin, Rotom, Giratina and Pichu.
  Editing those species used to change bytes the game never reads, so nothing happened in game.
- The alternate form entries such as Deoxys Attack can now be picked by name from the species list.
- Fixed alternate forms showing the same artwork under both genders. A form of a genderless or
  single-gender Pokémon now leaves the absent gender blank, matching what can actually be saved.
- Fixed saving an alternate form writing into the main sprite archive's unpacked folder instead of
  its own, which left the wrong entries on disk.
- Fixed the Egg and Bad Egg entries never matching a species, so they showed no sprite at all.
- Importing artwork whose colours do not fit the saved palette now warns that this also changes how
  the shiny sprites look, and lets you cancel.
- Removed the Load Sprite Set button, which was never wired to anything, and Load Sprite Sheet,
  which the sheet buttons now cover.

### Evolutions Editor

- The Evolutions Editor now lists the alternate form entries, with a note that forms have no
  evolutions of their own and that they belong on the base Pokémon.

### Battle Display

- Removed the placeholder HP numbers from the gauge, which were never real values.

### ROM building

- Fixed building a ROM from a project that was extracted by a different DSPRE version. config.yaml
  now carries the padding fields every bundled ds-rom version expects, so the same project builds in
  both the current release and the Avalonia preview.
