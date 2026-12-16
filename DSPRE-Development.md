# DSPRE development guide

- [House style](#house-style)
- [Projects](#projects)
- [Build and run](#build-and-run) (publishing: [BUILDING.md](BUILDING.md))
- [Editors](#editors)
- [Agreed rules](#agreed-rules)
- [Code patches](#code-patches)
- [Hidden editors and features](#hidden-editors-and-features)
- [Tests](#tests)
- [ROM projects](#rom-projects)
- [Graphics](#graphics)
- [Scripts](#scripts)
- [Events](#events)
- [Known traps](#known-traps)
- [hg-engine projects](#hg-engine-projects)
- [Reference](#reference)

## House style

### Naming

Types, methods, properties and events are PascalCase. Private fields start with an underscore, like `_saved` or
`_undo`. Locals and parameters are camelCase, and so are constants declared inside a method.

DSPRE's own constants and `static readonly` fields are PascalCase, like `SafeMax`. A private `static readonly`
field behind a property or method of the same name keeps the underscore, like `_all` behind `All`. Constants that copy a name from
the decomp, a C header or OpenGL keep that name exactly, usually in UPPER_CASE, so one search finds them in both
places: `GL_TEXTURE_2D`, `WET02_START_Y_OFS`.

Methods that return a `Task` end in `Async`. A view is `<Thing>View` and its view model is `<Thing>ViewModel`. A
class split over several files uses `<Class>.<Part>.cs`, like `RomLocator.Tables.cs`.

Names use the game's words, or a player's, like `FriendshipChanges`. Enum members whose names are shown in
editors or written to exports, like `MoveFlags.MAGIC_COAT`, keep their spelling.

The two battle sides are Player and Opponent (or Enemy) in names, comments and text: `Kind.PlayerSingle`, "Opponent HP bar".

### Layout

Braces go on their own line, namespaces included, and indentation is four spaces. A file is named after its main
type, and small types that only serve it, like its enums, records and grid row classes, sit in the same file. A
family of small types with no main one, like the CSV import types, shares a file named after the topic. One-line members are written with `=>`.

### Reading and writing ROM data

A ROM file class is built from a byte array and turns itself back into bytes with `ToBytes()`. It checks the
length before reading. Fields DSPRE doesn't edit are kept, so opening a file and saving it without changes gives
back the same bytes.

```csharp
public sealed class FriendshipTable
{
    public const int Events = 10, Bands = 3, Size = Events * Bands;
    public sbyte[,] Values { get; } = new sbyte[Events, Bands];

    public FriendshipTable(byte[] data) { /* fill Values from data */ }
    public byte[] ToBytes() { /* the same layout back */ }

    public static string WhyNot() => RomLocator.WhyNot(RomLocator.Thing.FriendshipChanges, Size);
    public static FriendshipTable Load() => new FriendshipTable(RomLocator.Read(RomLocator.Thing.FriendshipChanges, Size));
    public void Save() => RomLocator.Write(RomLocator.Thing.FriendshipChanges, ToBytes());
}
```

Sizes and counts come from the ROM's own tables, counts and pointers.

Each format has one reader, and every editor uses it. A bug in reading a format is fixed in the reader, not in the
editors that show it.

Offsets and anything else that differs between games or languages live in `RomLocator` or `RomInfo`, as a switch
that names every game.

A cache of ROM data is keyed by `ProjectSession.LoadId`, not the project folder: the id changes on every load.
Static state with no key registers a clear with `ProjectSession.ClearOnLoad`.

### Methods

Checks that end a method come first, each with its own `return`. The main work follows at the top indentation
level.

When something can be refused, a `WhyNot` method returns the reason as a string, or null when it's allowed.
Callers read it like this:

```csharp
if (ClassIntroPatch.WhyNotApplicable() is string why) { ShowError(why, "Patch not applied"); return false; }
```

A method that can fail in normal use is `bool TryX(..., out T result)` rather than one that throws.

### Errors

An error should never close DSPRE. When something fails, the user is told what didn't work, the details go to the
log, and the editor stays usable.

Code catches the exceptions it expects, such as a missing file, a file in use, or data too short to read, at the
point where it knows what was being attempted. That's what lets the message say "Trainer 12 wasn't saved" instead
of "Object reference not set".

Anything the user starts, like Save, Import, Open or Apply patch, also catches `Exception` around the whole
action. It logs the details with `CrashReporter.LogHandled`, shows `DialogHelper.ShowError`, and leaves the editor
open:

```csharp
private async void Save_Click(object sender, RoutedEventArgs e)
{
    try { await _vm.SaveChangesAsync(); }
    catch (Exception ex)
    {
        CrashReporter.LogHandled(ex);
        await DialogHelper.ShowErrorAsync("The trainer wasn't saved:\n" + ex.Message, "Save failed");
    }
}
```

`AvaloniaErrorHandler` catches anything that still reaches the UI thread and keeps DSPRE running, but it can only
say "An unexpected error occurred", so code shouldn't count on it.

Work started with `Task.Run` is awaited or catches its own errors. If it isn't, a failure is only logged and the
user never hears about it.

Code that has a fallback, like a name list that can come back empty or a preview that can draw nothing, may
catch everything, but logs it with `AppLogger.WarnOnce("Class.Method", ex)`. That logs the first failure at that
spot only, so a fallback that runs every frame doesn't flood the log.

A catch for every exception logs in its filter: `catch (Exception ex) when (AppLogger.Noted("Class.Method", ex))`.
The catch still runs, and the first failure at that spot is in the log with its stack trace.

An empty `catch { }` hides bugs. When an error really can be ignored, a comment says why.

### UX

An editor should be easy to follow for someone opening it for the first time, and still give power users
everything. Its main view holds what most people come to change. Settings few people touch are folded into an
Advanced section or a separate tool, and they stay complete there.

The user decides when their files change. Edits are a draft until Save, any of them can be undone or discarded,
and DSPRE asks before doing anything that would lose work. Warnings and guards cover what the user can't see
coming: losing unsaved work, a value that breaks in game, a patch that changes code, or a file that would be
written wrong. An edit whose result shows right away on screen applies without asking.

When an edit changes something the player sees, the editor shows it the way the game draws it, and the preview
follows every change, so a user can judge an edit without leaving DSPRE.

When a picture can't go in exactly as it is, the import makes the closest fit it can and shows every change before
anything is written. The user chooses which colours stay as they were. Only a picture that can't fit at all is refused.

Editors are connected. A value that refers to another record leads to the editor for that record, any editor can
be opened by name, and when one editor changes data, the others showing it update. They also feel the same:
toolbars, saving, undo, notices and wording work alike everywhere, so knowing one editor means knowing the rest.

An editor shows what the open game has, under the names that game uses, and nothing it doesn't have.

### UI

Labels are short nouns, in the words players already use for the thing, never questions. A tooltip is a few words
and only says what the label can't, and a tour step is one sentence. Titles use sentence case. Buttons say what
they do, and one that takes you to another editor says "Open in <editor>", except a patch offer, which is
`EnableInToolbox` (see Code patches). "…" appears only when the action asks
for more input. Busy card text ends in "…".

Controls for something this game doesn't have are hidden. Controls that can't be used right now are disabled, with
a tooltip saying why.

Saving, exporting and importing confirm with a `SaveNotice` instead of a dialog. Messages don't use exclamation
marks, and Enter never answers a question. An editor that's slow to open shows the busy card while it loads.

`SaveNotice` draws the open game's message frame. Its notices and the `DialogHelper` boxes show a follower or player
beside the text, as chosen for the project in Settings. With no ROM open they keep the plain look. Each method picks a
speech bubble, and the `SpeechBubble` parameter overrides it. Warnings go through `ShowWarningAsync`.

```csharp
SaveNotice.Saved(UnsavedChangesDescription, SpeechBubble.Note);
await DialogHelper.ShowWarningAsync("hg-engine now patches these addresses.", title, this);
```

Icons come from `Icon.Key`, not text symbols. Numbers are whole where the game's are.

### Comments and text

Comments explain why something is done, in a line, and only when the code doesn't already say it.

Code doesn't use `var`, and no text uses em dashes. The build rejects `var` and the calls listed in
`BannedSymbols.txt`.

Commit subjects follow `type(Scope): what changed`, without a body. Leaked source files are never named in the
repo; the pret decomps can be cited.

## Projects

| Project | Holds |
|---|---|
| `DSPRE.Core` | ROM formats, `ROMFiles`, `DSUtils`, `RomInfo`, scripts, text, hg-engine. No UI. |
| `DSPRE.Avalonia` | The app: views, view models, the GL renderer, readers only the UI uses. |
| `DSPRE.Tests` | xunit tests. |

All target net8.0. Classes that write back to the ROM live in `DSPRE.Core/ROMFiles`. Other game data types live in
Core by subject (`Sound`, `Graphics`, `Screens`). `DSPRE.Avalonia/Avalonia/Data` keeps the ones that need the app's
UI or renderer. Core shows messages through `AppMessages`; a finished save or export there calls `AppMessages.Notice`,
which shows as a `SaveNotice`.

### Folders

Views and view models share eleven folders, one namespace each, named after the menu:

```
Shell  Pokemon  Trainers  Items  Text  World  Graphics  Battle  Audio  Tools  Controls
```

`Controls` holds shared controls with no menu entry. C# gets each folder through a global using; XAML names it
with `xmlns:vm`.

## Build and run

```powershell
dotnet build DSPRE.sln
dotnet test DSPRE.Tests/DSPRE.Tests.csproj
```

Visual Studio has launch profiles for Windows and WSL, each with a `--beta` variant. Close `DSPRE.Avalonia.exe`
and `rotom-lsp.exe` before building. When a XAML change fails with no clear error, this shows it:

```powershell
dotnet build DSPRE.sln -v m --nologo 2>&1 | Select-String ": error |AVLN"
```

## Editors

The easiest start is copying an editor from the same folder. `CameraEditorViewModel` is a small one,
`MapEditorViewModel` a large one.

### How an editor fits together

Editors are MVVM: the view binds to its view model, and the view model holds the state and reads and writes ROM
types from `DSPRE.Core`.

```mermaid
flowchart LR
    Open["Menu, Ctrl+P or another editor"] --> Launcher["AvaloniaEditorLauncher<br/>EditorAvailability, Gates"]
    Launcher --> Host["EditorHostWindow<br/>ShowManaged()"]
    Host --> View["View (.axaml)"]
    View <-->|bindings| VM["View model"]
    VM --> Core["DSPRE.Core ROMFiles"]
    VM --> Pending["PendingArchiveWrites<br/>StagedArchive"]
    Pending -->|Save| Members["ArchiveMembers"]
    VM -->|arm9, overlays| DSUtils["DSUtils.WriteToFile"]
    VM <-->|AppEvents| Others["Other view models"]
    Members --> Folders[("Project folder")]
    DSUtils --> Folders
    Folders -->|Save ROM| Nds[".nds"]
```

`ShowManaged` tracks the window for the unsaved-changes check (`OpenEditors`) and calls `IDetachable.Detach` when
it closes.

### View model

Each view model implements `INotifyPropertyChanged` itself, with no ReactiveUI or CommunityToolkit. Editors that do
the same job for different games or formats may share an abstract base for that job, like `WildEditorViewModel<TFile>`
for the DPPt and HGSS Wild Pokémon editors. The base keeps its fields private. An editor that loads when it opens
has a static `Open` that builds and loads it. The parameterless constructor is for the XAML designer and returns straight away outside it, since there is no ROM to
read there. Grid rows get a small `...Row` or `...VM` class in the same file, which keeps the fields the UI doesn't
show.

```csharp
public class MyEditorViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;
    private void Raise([CallerMemberName] string n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

    public MyEditorViewModel() { if (!Design.IsDesignMode) return; }
    public MyEditorViewModel(string[] names) { ... }

    private int _index;
    public int Index { get => _index; set { if (_index == value) return; _index = value; Raise(); } }
}
```

A view model doesn't parse bytes. A Core class reads the format and the view model takes its fields. Members come
through `ArchiveMembers`, `ArchiveFiles`, `ScriptNarc`, `ModelAssets` or `PendingArchiveWrites.ReadMember`, other
files through `PlainFiles`.

A static in `DSPRE.Avalonia` that holds ROM data keeps the last ROM's when another opens. Keep it on the instance,
hold it in a `PerLoad<T>`, which rebuilds it after each load, or clear it with `ProjectSession.ClearOnLoad` when
something else sets it.

### Unsaved changes

An editor that changes data implements `IEditorWithUnsavedChanges`; that is how closing the ROM knows to ask about
it. It compares the current bytes with the saved ones, returns false from `SaveChangesAsync` when the save fails,
ends a save with `SaveNotice.Saved(...)`, and asks through `RecordSwitchGuard.ConfirmLeaveAsync` before leaving an
edited record. From `FriendshipChangesViewModel`:

```csharp
public bool HasUnsavedChanges => _table != null && !_table.ToBytes().AsSpan().SequenceEqual(_saved);
public string UnsavedChangesDescription => "Friendship changes";

public void SaveChanges() => _ = SaveChangesAsync();

public async Task<bool> SaveChangesAsync()
{
    if (_table == null) return true;
    try { _table.Save(); }
    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
    {
        await DialogHelper.ShowErrorAsync("The friendship changes were not saved:\n" + e.Message, "Friendship changes error");
        return false;
    }
    _saved = _table.ToBytes();
    Changed();
    SaveNotice.Saved(UnsavedChangesDescription);
    return true;
}

public void DiscardChanges() { CopyValues(_saved); StartUndo(); Changed(); }
```

### Undo

Undo comes from `ByteStateUndo`, or `UndoHistory<T>` for state that isn't bytes. The view model implements
`ISupportsUndo` and the view adds `<controls:UndoRedoButtons/>`. Changes recorded with the same group
(`ByteStateUndo.Record(group)`, `PendingArchiveWrites.Change(make, group)`) undo as one step; the colour popup
passes itself as the group.

```csharp
private ByteStateUndo _undo;
private void StartUndo() => _undo = new ByteStateUndo(() => _table.ToBytes(), b => { CopyValues(b); Changed(); },
    () => { Raise(nameof(CanUndo)); Raise(nameof(CanRedo)); });
public bool CanUndo => _undo?.CanUndo == true;
public bool CanRedo => _undo?.CanRedo == true;
public void Undo() => _undo?.Undo();
public void Redo() => _undo?.Redo();

private void Changed() { Raise(nameof(HasUnsavedChanges)); _undo?.Record(); }   // after every edit
```

### View

A view lives in `Views/<Folder>/MyEditorView.axaml`, with `x:Class` in that folder's namespace and `x:DataType`
set. Without `x:DataType` the build fails with an error that points somewhere else. Views are `UserControl`s so
they can also sit in the Maps workspace, and their code-behind holds event handlers only.

```xml
<UserControl xmlns="https://github.com/avaloniaui"
             xmlns:controls="clr-namespace:DSPRE.Avalonia.Controls"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:vm="clr-namespace:DSPRE.Avalonia.ViewModels.Pokemon"
             x:Class="DSPRE.Avalonia.Views.Pokemon.FriendshipChangesView"
             x:DataType="vm:FriendshipChangesViewModel">
  <Design.DataContext>
    <vm:FriendshipChangesViewModel/>
  </Design.DataContext>
```

### Maps workspace

The main window is `MapsWorkspaceView`: the header list on the left, and tabs that hold the editors' own views for
the selected header (Header, Map, Events, Matrix, Area Data, Encounters, Scripts, Level Scripts, Text). An editor
added as a tab is listed in `MapsWorkspaceView.GetEmbeddedEditors`, so its unsaved changes are checked.

### Opening it

Each editor has an open method in `AvaloniaEditorLauncher.cs` and a rule in `EditorAvailability.cs`:

```csharp
public static void OpenMyEditor()
{
    if (Refused(nameof(MyEditorView))) return;
    new EditorHostWindow("My editor", new MyEditorView(new MyEditorViewModel(names)), 900, 600).ShowManaged();
}
```

Windows open with `ShowManaged()`, which places them, registers them with `OpenEditors` and asks `Gates`; a
plain `Show()` skips all three. One-table editors use `OpenTableEditor(...)`. A `Window` editor calls
`EditorWindowChrome.Attach(window, vm)`. An editor that only ever has one window uses
`BringForward<TView, TModel>(goTo)`. A slow first open goes through `OpenBehindCardAsync`, with only the file work
off the UI thread.

```csharp
public static void OpenFriendshipChanges() => OpenTableEditor("Friendship Changes", FriendshipTable.WhyNot,
    () => new FriendshipChangesView(new FriendshipChangesViewModel(true)), 760, 480, 640, 440);

await OpenBehindCardAsync("Opening Audio Editor…", "Reading the cries, music and sound effects.",
    () => DSUtils.TryUnpackNarcs(new List<DirNames> { DirNames.PersonalPokeData }),   // off the UI thread
    () => new AudioEditorView(new AudioEditorViewModel(names)));                        // on it, card still up
```

### Menu

In `MainWindowView.axaml` the menu item sets `gating:Gate.Key="MyEditorView"`, binds `IsEnabled` to
`Usable[MyEditorView]` and `ToolTip.Tip` to `BlockedNote[MyEditorView]`. The editor also gets a command in
`AvaloniaEditorLauncher.BuildCommands`, for Ctrl+P, and a tour in `EditorTours.<Folder>.cs`.

### Shared helpers

| For | Use |
|---|---|
| Dialogs | `DialogHelper` |
| Popup sizing | `DialogSizing.Grow`, `DialogSizing.Body` |
| Good, warning, bad colours | `StatusBrushes`; `Editor.Good`, `Editor.Warn`, `Editor.Bad` in XAML |
| Telling other editors | `AppEvents` |
| Renamable names | `LabelStore` |
| Pixels to a bitmap | `ImageConverter.FromRgba` |
| Name lists | `NameRefresh.Bind`, `ListSync.Apply`, `FilteredNames` |
| One overworld sprite | `OverworldSpriteView`; `OverworldSprites.Get` and `Outlined` |
| Message and menu borders | `WindowFrames` |
| DSPRE's own folders, logging | `AppPaths`, `AppLogger` (Core) |
| Pixels in Core | `RawImage`, `TileOrder` |
| Number lists | `NumberListText` (Core) |
| Counts in text ("3 maps") | `Plural.Of` (Core) |
| A tab that loads when first shown | `TabSetup.OnFirstShow` in the tab view's constructor |
| Thumb `movs`/`cmp`/`adds`/`subs` immediates | `ThumbImm8` (Core) |
| Thumb `adds rd, rn, #n` and `lsls` | `ThumbImm3`, `ThumbLsls` (Core) |
| Thumb `bl` and `blx` calls | `ThumbBl` (Core) |
| Screen data kept in game code, for previews | `ScreenCodeData` (Core) |
| Screen spot tables | `ScreenSpots.Entry`, `ScreenSpots.ShiftEntry` (Core) |
| Undo when a `using` ends | `OnDispose`, `Scoped<T>` (Core) |
| Paths | `ProjectPaths` (Core) |
| File hashes | `FileHash` (Core) |
| Changed byte runs | `ByteRanges.Changed` (Core) |
| DSPRE's JSON files | `PlainFiles.ReadJson`, `WriteJson` (Core) |
| Project backups | `ProjectBackups` (Core) |
| Backup and temp files | `DSUtils.IsSideFile` (Core) |
| Unpacked archives | `ArchiveMembers.IsUnpacked`, `DirsOfArchive` (Core) |
| Species names | `RomInfo.GetPokemonNamesOrEmpty` (Core) |
| Per-project choices | `ProjectPrefs` |
| Members without unpacking | `ScriptNarc.IfUnpacked` |
| Frame names | `WindowFrames.Names` |
| Fixed-width text | `CodeFont` resource, `UiFonts.Code` |
| Code text boxes (scripts, JSON) | `CodeEditor` in `Views/Controls`, not `ae:TextEditor` |
| Completion, parameter hints and hover in a code box | `CodeEditorAssist` with an `ICodeAssistSource` |
| Figure beside content | `NoticeFigure.Beside` |
| Map textures drawn for a preview | `PackPictures` |
| Field camera angle for a 3D view | `FieldCameraFraming` |

An editor that only draws archive members redraws with `AppEvents.WhenSaved(redraw, dirs)`.

### Asking the user

Dialogs go through `DialogHelper` with the editor as owner, and Discard asks through
`DialogHelper.ConfirmDiscardAsync(this)`. A choice that needs a preview is a small class with `AskAsync`, like
`PngColourPrompt`. Popups should allow resizing. `DialogSizing.Grow` stops one shrinking below the size it opens
at, and `DialogSizing.Body` puts a list or preview between the text and the buttons so it grows with the window.

A question that comes back often is also a setting of type `Answer` (Ask, Yes, No), one per question.

```csharp
win.Content = DialogSizing.Body(list, buttons, intro);
DialogSizing.Grow(win, list);
```

### Toolbar and controls

`EditorToolbar` keeps the controls in the same order in every editor: the first row holds the picker, Save,
Discard, Undo and Redo. The second holds Add, Remove, Import, Export and the editor's own buttons. A control's place comes
from its label, or from `controls:EditorToolbar.Slot` when the label doesn't say.

```xml
<controls:EditorToolbar>
  <Button Content="Save" controls:Icon.Key="saveButton" Click="Save_Click"/>
  <controls:UndoRedoButtons/>
  <Button Content="Copy" Click="Copy_Click" controls:EditorToolbar.Slot="Extra"/>
</controls:EditorToolbar>
```

Name pickers are `FusionAutoCompleteBox`, number-and-name pickers `IdNameSelector`. `controls:EditorLink.To` links a
value to its editor, and `HelpTip` adds a one-line hint.

### Tours

Each editor has one `Add("XView", "Name", S(target, title, body), ...)` in `EditorTours.<Folder>.cs`. A target is
null, `"toolbar"`, `"tabs"`, `"list"`, `"name:X"`, `"type:X"` or `"tab:Name"`, optionally prefixed with
`"pick:List>"`. A mode with its own tour implements `ITourMode`, and its `TourKey` names a second `Add`.

```csharp
Add("CameraEditorView", "Camera Editor",
    S("list", "Camera angles", "Each row is a camera a header can use. Headers pick one by its number."),
    S("list", "Changing a camera", "Double-click a cell to change its distance, rotation, field of view or clipping."));
```

## Agreed rules

New code follows these, and older code is being moved over.

### Writing game files

Archive members are written through `ArchiveMembers.Put` and `ArchiveMembers.Delete`, or `Write(path, bytes)` when
only the path is known. arm9 and overlays are written through `DSUtils.WriteToFile` or `DSUtils.WriteWholeFile`,
which check the hg-engine write guard. Everything else, such as exports, DSPRE's own data, project sources,
backups and temp files, goes through `PlainFiles`, which refuses members and code. Source text in an hg-engine
checkout goes through `HgEngineVerifiedWrite`. A patch prepares every file it changes before it writes any, so a file it
can't use stops it with nothing written.

```csharp
ArchiveMembers.Put(DirNames.PersonalPokeData, species, bytes);
DSUtils.WriteToFile(OverlayUtils.GetPath(overlay), patch, writeAt: (uint)offset);
PlainFiles.WriteBytes(exportPath, bytes);
```

### Tracked editors

Editors save through the writers above, so every change shows up in Track changes. Only the tracker writes to the
changes folder. A new format also gets a `ChangeKind` and a case in `ChangelogSubjects`, as shown in Record format
and Tracking a new editor.

### Unsaved archive edits

Editors keep archive changes in `PendingArchiveWrites` until Save. Editors that work on one member at a time use
`StagedArchive`. An editor with its own undo stores `PendingArchiveWrites.Take()` in each state. Scripts, trainers,
new map headers and new overworld entries still apply straight away, after asking.

A preview that reads project files on a worker thread runs through `PreviewFileGate.RunAsync`, so it takes turns with
`PendingArchiveWrites.Save`. Work already on a worker thread holds `PreviewFileGate.Reading()` instead. The gate can't be
taken twice, so work inside it never takes it again.

Text lines an editor changes besides its own data are a `PendingArchiveWrites.Text` target, staged with the rest in one
`Import`, so they save through the Text editor's writer and undo together. A patch never writes text after it is applied.

A Screens view whose unsaved edits change the Preview implements `IScreenPreviewSource`. Its `DrawScope` returns a
thread-local `Use…` scope, and `DrawScopes` combines several. Code that reads the synthetic overlay many times uses
`SyntheticOverlaySpace.Bytes()`, which reads the file again only after it changes.

```csharp
_pending.Change(step => step.Put(DirNames.DungeonCutinGraphics, p, nclrBytes)
                            .Put(DirNames.DungeonCutinGraphics, t, ncgrBytes));   // one undo step
byte[] shown = _pending.Read(DirNames.DungeonCutinGraphics, p);                    // sees unsaved changes
_pending.Save();                                                                   // or Discard()
```

### Touch buttons and cursors

A screen's touch areas and arrow-key tables are read in Core behind `IScreenButtons`, and `ScreenCatalog.ButtonTabs` turns a
reader into the Layout and Cursor tabs in the Screens editor. Each reader gathers its tables into a `ScreenTables`, which writes
every file back whole and reports only problems the files didn't already have. Table offsets live in RomLocator: the located
anchors per game and language, and the distances from them in `RomLocator.ScreenTables.cs`. `TouchRects` moves and sizes the
games' touch rectangles; a touch on the right or bottom edge misses.

`GridMenuButtons` reads screens on the shared grid input handler, and `HgssMenuButtons` builds the PC and Pokédex pages on it.
`TouchListButtons` reads touch lists with no cursor table, and `PlatinumTouchLists` and `HgssTouchLists` build on it with
`ButtonNames`. The battle, bag, touch menu, Pokégear, summary and party menu screens each have a separate reader. Picture spots that
move with a button are `TouchListButtons.Spots` entries. Background art that moves is a page's `ScreenTiles`, which
`ScreenTileArt` reads and writes. Spots the code loads with Thumb instructions are `GridMenuButtons.CodeSpot`s. A button whose
art the game places itself is locked with `TouchRects.FixedArt`. `IScreenParts` gives a reader rows for text and icons that move
apart from their buttons, and `IScreenIconLook` adds an icon's size, rotation and flip. Give a spot `Text` and `ScreenTextSpots`
turns it into a row. Text the code places goes in a Layout tab as a `ScreenCodeWindow`, like the bag's.

The picture function runs on the UI thread and reads what the page needs; the function it returns draws off the UI thread.

```csharp
ButtonTabs(PlatinumTouchLists.Bag, "Bag", (bag, page) =>
{
    IReadOnlyList<(int X, int Y)> spots = bag.SpotsOf(page);   // read now
    return () => GameTextScreens.BagBottomPt(spots);            // drawn off the UI thread
}, cursor: false);
```

### Events

View models subscribe to events themselves and implement `IDetachable`, and `ShowManaged` detaches them when the
window closes. Views listen only to their own view model.

```csharp
public class BattleScreenEditorViewModel : INotifyPropertyChanged, IDetachable
{
    public BattleScreenEditorViewModel() { ... AppEvents.RomPatchStateChanged += OnPatchStateChanged; }
    public void Detach() => AppEvents.RomPatchStateChanged -= OnPatchStateChanged;
}
```

### Where things are in the ROM

Code offsets live in `RomLocator`, as a switch on game then language with every case written out. Single offsets
are `RomLocator.Thing` values read through `Where`, `Read`, `Write`, `WhyNot` and `WorksOn`. Groups of sites are
records in `RomLocator.Sites.cs`, and per-dump values are in `RomLocator.Offsets.cs`, `.Tables.cs`,
`.FixedTables.cs` and `.Measured.cs`. Text bank numbers and offsets inside script files stay in `RomInfo`.
`RomLocator.WorksOn` and `RomInfo.DescribeDumps` say which dumps a feature works on.

```csharp
// RomLocator.Tables.cs; the Thing is added to the enum and the map in RomLocator.cs
private static Spot? FriendshipChanges(GameVersions game, GameLanguages language, int revision) => game switch
{
    GameVersions.Platinum => language switch
    {
        GameLanguages.English when revision == 10 => Arm9(0xF05A0),   // Europe
        ...
        _ => null,
    },
    ...
};

byte[] bytes = RomLocator.Read(RomLocator.Thing.FriendshipChanges, Size);
```

### Graphics

Each format has one reader that works from bytes, members are read through `ScriptNarc`, and bitmaps are made by
`ImageConverter` and shown without smoothing.

`TileFit.RowColours` keeps the colours a picture uses most and swaps each of the rest for the closest colour that fits.
The import window lists each swap with Keep. Layers that share the drawing keep their tiles, and layers that share the
palette rows or the extended palettes keep their colours. The window shows every page and state the import changes.

## Code patches

`ApplyClassIntrosPatch` and `ROMFiles/ClassIntroPatch.cs` are the model to copy. A synthetic-overlay patch has:

- a `ROMFiles` class with a 12-byte `Marker` (listed in `SyntheticOverlaySpace.BlockMarkers`), `IsApplied`,
  `WhyNotApplicable()`, `Apply(int blockOffset)`, and its `.s` source under `Resources/ROMToolboxDB/`;
- in `PatchToolboxLogic`: an `Apply...Patch()`, a `Status` entry, its key in `ApplyByKey` and in the hg-engine
  refusal list, and a `Credits` entry;
- a `PatchNotes` entry and the key's tab in `PatchToolboxViewModel`.

```csharp
public static bool ApplyClassIntrosPatch()
{
    if (AlreadyApplied(Probe(() => ClassIntroPatch.IsApplied))) return false;
    if (ClassIntroPatch.WhyNotApplicable() is string why) { ShowError(why, "Patch not applied"); return false; }
    if (PlacementNote(new[] { ClassIntroPatch.BlockLength }, out int[] offsets) is not string placement) return false;
    if (!ConfirmYesNo("What the patch does." + placement + BackupNote("the ARM9 and the synthetic overlay") +
        "\n\nApply this patch?" + CreditNote("classIntros"), "Confirm to proceed"))
        return false;
    PlainFiles.Copy(Filesystem.ExpArmPath, Filesystem.ExpArmPath + BackupSuffix, overwrite: true);
    ClassIntroPatch.Apply(offsets[0]);
    ShowInfo("What changed and where to edit it.", "Patch applied");
    return true;
}
```

An outside author's armips patch is assembled once into a bin that `ROMFiles/PrebuiltPatch.cs` reads. The bin holds the payload,
its relocations and the original bytes of each hook. `TrainerClassMetadataPatch` and `ShinyOddsPatch` use it.
`Resources/ROMToolboxDB/ShinyOdds/build_shiny_odds_bin.py` builds a bin from armips output.

`ROMFiles/BattlePressFrames.cs` gives every battle button press its own pages in the screen files. `TouchButtonFit` builds each frame
from the art and the pixels the game changes in that frame, and the Battle screen's Press tab (`BattlePressViewModel`) edits the frames.
`ROMFiles/BattleFightIcon.cs` rewrites the code that places the Pokémon icon beside FIGHT. The new code fits in the same space.
`ROMFiles/FieldMenuColoursPatch.cs` gives each HGSS field menu button its own pair of colours from the button palette file.
`ROMFiles/ScreenPositionsPatch.cs` splits a register the game shares between two values.

`ROMFiles/BottomPalettesPatch.cs` gives bottom backgrounds 256-colour tiles and extended palettes. A screen is a `Screen`:
its palette loads, template bytes and palette slots, at `RomLocator` spots in the ARM9 or one overlay. A screen added later
is patched on the next Apply.

```csharp
private static readonly Screen PlatinumBag = One("bag", DirNames.BagGraphics,
    new Load(RomLocator.Thing.BagBottomPaletteCall, 15, 16, (0xE800 - 0x8000) / 64),
    RomLocator.Thing.BagBottomBanks, RomLocator.Thing.BagBottomColourMode);
```

Each patch applies only itself. One that needs the ARM9 expansion returns `Unsupported("Requires ARM9
expansion")`. Editors keep the option a patch unlocks in view, greyed out, with a `controls:EnableInToolbox`
beside it, and refresh on `AppEvents.RomPatchStateChanged`. An action that needs a patch asks through
`PatchHandover.OfferAsync`. An older version of a patch shows `UpdateOffered`, and an action that needs the newer one
asks through `PatchHandover.OfferUpdateAsync`.

```xml
<CheckBox Content="Eye-contact music" IsEnabled="{Binding CanAddMusic}"/>
<controls:EnableInToolbox Patch="trainerEncounterBgmRepointed" Need="Eye-contact music for a new class" IsVisible="{Binding MusicNeedsPatch}"/>
```

### Synthetic overlay space

Each block starts with a 32-byte header: marker, version, length. `Reserved`, `Plan`, `PlaceAt` and `Place` in
`SyntheticOverlaySpace` find room. A table that grows has one class with `MoveToExpansion()`, like
`SwarmTable.MoveToExpansion`.

## Hidden editors and features

`DSPRE.Avalonia/Avalonia/Gating` decides what is hidden. Each list holds keys and one condition:

| List | Hidden unless |
|---|---|
| `BetaEditors`, `BetaFeatures` | DSPRE starts with `--beta` (always on in Debug builds) |
| `HgEngineEditors`, `HgEngineFeatures` | an hg-engine folder is open |
| `VanillaFeatures` | no hg-engine folder is open |
| `HgEngineBuildEditors` | the ROM is an hg-engine build |
| `HgEngineDevEditors` | DSPRE starts with `--hge-dev` |

A key in several lists is hidden if any of them hides it. Menus and views set `gating:Gate.Key`, code asks
`Gates.Shows(key)`, and the launcher refuses a hidden editor. The UI doesn't mention the switches.

- Editor keys are the window class, like `TrainerEditorView`. Feature keys start with `Beta.`, `HgEngine.` or
  `Vanilla.`. Debug builds log a `Gate.Key` or Ctrl+P `Gate` that no list holds.
- A new list derives from `HiddenEditors` or `HiddenFeatures`, fills `Entries` with `Build(key, name, where)`,
  takes a `Condition` from `Condition.cs` (add one there if none fits) and goes in `Gates.All`.
- `Name` is used in the "isn't available" message; `Where` groups the counts on the beta welcome page.
- A hidden editor's Ctrl+P entry sets `Gate = "key"` in `BuildCommands`, or it shows in Ctrl+P.
- `Gates` hides; `EditorAvailability` greys out an editor the ROM can't use. `Gates.WhyNot` and `Gates.CanOpen`
  ask both.
- Never put `Gate.Key` and an `IsVisible` binding on the same control. To combine a key with something else, bind
  `Shown[key]` in a MultiBinding.
- Call `Gates.Refresh()` when a condition changes outside a ROM load.
- `Gates.AllowBecauseNeeded(key)` shows a beta editor a warning names as the fix, until the next ROM loads. Call
  `Gates.Refresh()` after.

## Tests

```powershell
dotnet test DSPRE.Tests/DSPRE.Tests.csproj --filter "FullyQualifiedName~BattleIcon"
```

Test projects are set per machine in `testroms.json` next to `DSPRE.sln` (ignored by git), or with
`DSPRE_TEST_HEARTGOLD`, `DSPRE_TEST_PLATINUM` and `DSPRE_TEST_DIAMOND`:

```json
{ "heartGold": "<path>", "platinum": "<path>", "diamond": "<path>" }
```

Tests read them through `TestRoms`. A test that opens a ROM has `[Collection("rom")]`, and only one test process
runs at a time, since they share the ROM fixtures.

## ROM projects

ds-rom projects (`config.yaml`, `files/`, `arm9/`, `arm9_overlays/`) and legacy ndstool projects (`header.bin`,
`data/`, `overlay/`) both work. Detection is in `DSUtils.GetFolderType`, and overlay paths come from
`OverlayUtils.GetPath`. ds-rom handles overlay compression, so overlays are read and written as they are in the
project. RAM addresses become file offsets with `RamAddress.Find`.

### Archives

Each archive is a `RomInfo.DirNames` value mapped in `RomInfo.GameDirs`. `DSUtils.TryUnpackNarcs` unpacks it
before the first read, and from then on DSPRE reads and writes the unpacked folder.

### Save ROM

Save ROM compiles changed Rotom scripts, settles archives changed outside DSPRE (`NarcSync`), rebuilds text and
script binaries, packs every archive except hg-engine's own, and builds the `.nds` with ds-rom. Any failure stops
it before anything is written.

### Rotom

Rotom owns the project's command database in `.rotom/command_database/`. DSPRE reads it through
`RotomTool.ProjectDatabaseFile()` and leaves changing it, and regenerating script sources, to Rotom.
`RotomScriptHeaders` reads script, function and action headers from the sources; `ScriptNames` maps numbers to names.

### Track changes

Track changes keeps a changes folder next to the project, with one JSON file for each record that differs from the
original ROM. The folder is a git repo, so a hack is shared through git instead of as whole ROMs. `ChangeTracker`
owns the folder. `ChangesViewModel`, `ChangesPanel` and `TrackingBar` show it, and `ChangesPanelWindow` holds the
panel beside the main window.

`ArchiveMembers`, `DSUtils.WriteToFile`/`WriteWholeFile` and `PlainFiles` raise `ProjectWrites.Written` after every
write, and code writes raise `ProjectWrites.CodeWritten`. The tracker finds the record each written file belongs to
and writes that record again. Code written to arm9 or an overlay is recorded with the name of the tool that wrote it:

```csharp
using (ProjectWrites.By("Patch toolbox: Expand trainer classes"))
    DSUtils.WriteToFile(Arm9Path, patch, writeAt: offset);
```

Each kind of record is a `ChangeKind`, listed in `KindCatalog`. A kind reads files through `RomTree`, where
`RomTree.Base` is the extracted original ROM and `RomTree.Project()` is the open project. A record is written as
fields only when its JSON rebuilds the exact bytes. Otherwise it is kept as whole files, so nothing is lost. Pictures
are indexed PNGs (`IndexedPng`). After an update, DSPRE rewrites its records once, so format changes reach old folders.

`dspre.json` holds the project id and the original ROM's SHA-1. A ROM built by Save ROM is remembered by its SHA-1
(`TrackingSetup.RecordBuild`), so opening that build links it to its changes folder.

### Record format

A record is measured against the original ROM, never against the last save. A record whose files match the original
again is deleted. Each kind has a folder (`Folder`) and a kebab-case name (`Name`), and each record is one file named
by its number and a slug (`Stem`):

```json
{
  "$schema": "../../.schema/personal.json",
  "kind": "personal",
  "id": 25,
  "name": "Pokémon 25 PIKACHU",
  "members": ["PersonalPokeData/0025"],
  "op": "edit",
  "changes": {
    "base_hp": { "was": 35, "now": 40 }
  }
}
```

`Envelope` writes everything above `changes`. `op` is `edit`, `add` or `delete`. In `changes`, only changed values
appear, each as `was` and `now`. Keys are snake_case. Rows and list items are keyed by their index. References use
`Fields.Ref`, which writes them as "33 Tackle", and fixed lists use `Fields.Named`. A whole file is written as its SHA-1s,
with the file beside the record. Text archives are written by line. `ChangeSchemas` writes `.schema/<kind>.json`
from `IDescribedKind`, so a JSON editor can check and complete a record. `ChangesJson` writes every record, so
the same content always gives the same bytes. Its `Ref`, `Colour` and `Slug` give the written form of references,
colours and file names.

Editors never write the changes folder. They write the project through the agreed writers, and the tracker exports
the record again. A kind's `Export` returns null when the record has no change.

### Tracking a new editor

An editor that writes through the agreed writers is tracked already, as whole files. Archive members without a kind
go through `GraphicKind`. Files outside the archives go through `TreeFileKind`, which records text files line by line.
To show its changes field by field, give its format a kind:

- A format class whose public fields describe it: a `RecordKind<T>`.
- Members that are rows of a fixed size: an `ArrayKind` in `DataArrays`.
- A table inside arm9 or an overlay: a row in `CodeTables.Located`.
- Anything else: a `FieldKind` whose `Decode` and `Encode` bind the fields through `Fields`.

```csharp
yield return new RecordKind<MoveData>("move", "moves", DirNames.MoveData, "Move",
    (b, _) => new MoveData(new MemoryStream(b)), r => r.ToByteArray(), (id, n) => n.Move(id));

yield return new ArrayKind("growth-curves", "pokemon/growth-curves", DirNames.Growth, "Growth curve",
    _ => new ArrayShape("experience", 4));

yield return (overlay, offset, "overworld-drawing", "Overworld drawing", 8, rows, new[]
{
    new ArrayField("id", 0, 4), new ArrayField("shadow", 4, 4, Values: Named("none", "on"), Shift: 4, Bits: 2),
}, i => "id " + ids[i]);

protected override JsonObject Decode(string id, Func<TrackedFile, byte[]> read, ChangeContext ctx) =>
    Fields.Write(f => Bind(f, Load(read(File(id))), ctx));

private static void Bind(Fields f, PartyPokemon mon, ChangeContext ctx)
{
    f.Ref("species", () => mon.PokeID ?? 0, v => mon.PokeID = (ushort)v, ctx.Names.Species);
    f.Int("level", () => mon.Level, v => mon.Level = (ushort)v);
}
```

`Encode` runs the same `Bind` through `Fields.Read`, so one list of fields reads and writes the record. Reference
names come from `TrackingNames`. Finally, give the kind a case in `ChangelogSubjects.Add`. The case names the
subject a change belongs to, such as a Pokémon, a trainer or a map. It also names the area and the field labels. A
kind without one counts as a Technical file in changelogs.

### Sharing changes with git

`GitCli` and `GitHubCli` run git and the GitHub CLI. `GitMessages` turns their errors into advice on what to do next.
`TrackingSetupWindow` changes or removes the remote. A fetch that finds no repo sets `ChangesViewModel.RemoteGone`.
Pull is `GitSync`: git fetches and merges, then `RecordMerge` merges each record both sides changed, field by
field. Fields both sides changed differently go to `MergeWindow`, where the user picks local or remote:

```csharp
JsonObject merged = RecordMerge.MergeRecord(common, local, remote, c => choices[c.Path]);
```

Nothing reaches the project until the user presses Apply. Every write goes through `ChangeTracker.WriteProject`, which
only writes inside the project. `ChangeTracker.UndoLastApply` puts back what the last apply replaced.
`RecordFolder` reads any folder of records: the changes folder, or an unpacked `DsPatch`.

### Patches and releases

A `DsPatch` is the changes folder packed into one file. It applies to any project of the same game. `PatchWindow`
shows what it would change, field by field. Where the project changed the same field, the user picks which value to
keep:

```csharp
DsPatch.Plan plan = DsPatch.PlanApply(path, _ => false);   // a dry run: Records, each with its Changes and Conflicts
DsPatch.Apply(plan, out string error);
```

Make a release (`ReleaseWindow`) writes a folder with the files the user ticks: the DSPRE patch, an xdelta for
players and a changelog with its pictures. It can also publish the folder on GitHub. It tags the commit, so a later
changelog can start there. The xdelta is `Vcdiff.Encode` from a vanilla ROM to a build of the project, and
`VanillaDumps` lists the known clean dumps. `Changelog` gathers records by subject through `ChangelogSubjects`, and
`ChangelogWriter` writes them as Markdown.

## Graphics

`GraphicAssets.All` lists every 2D archive, with its colour pairing and grouping; `ModelAssets.All` does the same
for 3D. Readers, all in `DSPRE.Core/ROMFiles`:

| Format | Reader |
|---|---|
| Colours (NCLR) | `NitroBgCodec.ReadColours`, `ReadPalette`, `PutColour` |
| Drawings (NCGR) | `NitroBgCodec.ReadCharacters`, `DrawingFile` |
| Screens (NSCR) | `NitroBgCodec.ReadMap`, `Composite` |
| Cells (NCER) | `NcerFile.Read`, `CellRenderer.Draw` |
| Cell animations (NANR) | `NanrFile.Read` |
| Textures (TEX0) | `Tex0Block`, `NsbmdTextureDecoder` |
| LZ77 | `Lz77.Decompress`, `Compress` |

A game screen is drawn by a renderer that returns its pieces with their source files (`BattleScreenRenderer`,
`ScreenPageComposer`). Pokédex and summary pages are `ScreenBook`s (`PokedexBook`, `SummaryBook`) shown by
`ScreenPagesView`. `MenuBackgroundBook` covers the other menu screens the same way. PNG export keeps colour numbers, and shared-palette imports refuse a PNG with the wrong colours and offer
`PngColourPrompt`. `OpenGraphicAt` and `OpenPainter` hand a graphic to the Graphics window or the
painter, with the colours file and row the screen shows it in. Changing a file other pieces also show asks first
("This piece is shared"), in the Battle screen editor and in `ScreenPagesView` alike. Battle text goes into the
message box through `BattleMessageText`. Pictures imported onto tiles go through `TileFit` (`TouchButtonFit`,
`ScreenLayerFit`), and their windows share `TileFitPanel`.

Move animation code lives in `Avalonia/BattleAnim/`. `SplManager` is the game's particle library, in fixed point.
`BattleParticles` places and moves its emitters the way a battle does, and `SplRenderer` draws them the way the DS
does. All three are in `Particles/`. Each sprite function that `AddSpriteWithFunc` can call has a file in
`SpriteEffects/`, listed by number in `SpriteEffectTable`. An effect sees the battle only through
`IBattleAnimSystem` and builds its moves from `BattleAnimHelpers`.
Particles shown outside a move go through `SplScene`: the Particle editor, send-out ball bursts and seals, and the
League VS intro.

## Scripts

`DSPRE.Core/ROMFiles/ScriptFile.cs` owns binary scripts and the text under `expanded/scripts/`: timestamps,
caching, the database hash and rebuilds. Everything that reads or writes scripts goes through it.

Script numbers from 2000 up are shared scripts. `CommonScriptId.Resolve` gives the range, script file and script
number, and `CommonScriptLabels` holds the names users give them.

## Events

Overworld sprites 101 to 116 are picked by a script while playing, from variable 0x4020 up. The editor draws
`RomInfo.VariableOverworldStandIn` with an outline for them (`RomInfo.IsVariableOverworld`).

`OverworldTableRows` finds an id's row in the overworld table and changes its texture file or properties.
`HgssOverworldDisplay` reads the effects presets, drawing setups, frame maps and animations behind the HGSS properties.

## Maps

The Map editor's Terrain mode paints map models. It is behind `Beta.MapPainting`.

- In Core, `MapMesh` reads and writes a map model, `MapPaint` paints it a tile at a time and rebuilds only the tiles
  it changed, and `TileBrush` holds what a tile or a stamp puts down. `FaceCut` cuts faces at tile edges,
  `NsbmdAdd` adds materials and `BdhcBuild` builds the walking heights.
- Paths, water, cliffs, stairs, ledges and flowers are `EdgeKit`s. `MapKits.For` names each game's kits by their
  texture names, and `MapKits.Learned` learns how they join from the loaded maps, once per load. A kit drawn over
  ground lists that ground in `Under`.
- Textures a map lacks are copied by `PictureCopy` into the area's map textures through an `ITextureStore`. The Map
  editor's store holds them until Save. `DiskTextureStore` writes at once, for windows with no Save.
- A map that several headers show asks through `HoldForSharing` or `MayChangeAsync` before it changes: change it
  everywhere or copy it for this header. Header 0's filler maps around a header can't be painted.
- A moved building takes its blocked tiles, door warps, signs, mailboxes and attached buildings
  (`BuildingFootprints`). One across a map seam takes nothing, and the status line gives the reason.
- An undo step (`MapStep`) holds every shown map's permissions, buildings, model, walking heights and sound, the
  staged files and the event moves. Saving a map copied for one header starts undo again.
- `KeptPlatesFile` keeps stair and slope plates beside the project, since BDHC has no room to mark them.
- Each stroke checks the model against `MapFile.ModelRoom` (0xF000), the walking heights against
  `MapFile.TerrainRoom` (0x9000, 16 less on DP), and textures against `MapFile.FieldTextureBytes` and
  `FieldPaletteBytes` (256 and 64 KB, shared with buildings and people). Model and heights refuse the stroke, and texture
  memory only warns.

## Known traps

- Layouts differ between games and languages, so `RomInfo.GameFamily` and `GameLanguage` decide every offset.
- `param0` is stored as `SightRange` but is the engine's general parameter.
- Tile sheets often store `0xFFFF` for width and height. That reads as -1, and the cell layout decides the shape.
- Backgrounds wider than 32 squares are stored in 32x32 blocks.
- Battle sprite palettes are per species, and their pixels are XOR-scrambled.
- A hidden `TabItem` still counts as tab zero. A `ComboBox` loses `SelectedIndex` when its items change.
- Editing an `ObservableCollection` inside its own `CollectionChanged` throws.

## hg-engine projects

An hg-engine ROM has "hg-engine rocks!" at the start of overlay 129 (`RomInfo.IsHGE`). An opened hg-engine folder
doesn't need that text, only overlay 129. `HgEngineProject.IsActive` means a checkout is linked. Each
`EditorAvailability` rule says `Open`, `NeedsLink`, `Source`, `Closed` or `LinkedOnly`. With a checkout linked, data
is read from its source text rather than by offset, and written through `HgEngineVerifiedWrite`. Synthetic-overlay
patches are refused.

An editor loads an entry with `TryLoadForEditing`. `HgEngineLoadedEntries` keeps that copy, so a save writes only the
fields the user changed, keeps changes made outside DSPRE and refuses a field changed on both sides.

C source is read through `CSourceFile` and `CLexer`, and values through `HgEngineSourceExpression`:

```csharp
CDeclaration table = CSourceFile.For(text).Find("sTutorMoves");
CEntry? species = CSourceFile.For(text).FindEntry("SPECIES_BULBASAUR");
CDirective count = CSourceFile.For(text).FindDefine("SWARM_MAP_COUNT");
```

Makefiles go through `HgEngineMakeFile`, and armips (`.s`, `.inc`) through `AsmSourceFile`, whose `Assemble`
turns them into `.word` bytes. The hooks,
bytereplacement and repoints lists go through `HgEngineHookList`, and an entry's `Heading` and `Conditions` identify
its block. JSON edited in place goes through `JsonText`, which gives character offsets. Its values are read with
`JsonDocument`.

```csharp
AsmDefinition flag = AsmSourceFile.For(text).Definitions.First(d => d.Name == "FLAG_HIDE_X");
HgEngineHookEntry count = HgEngineHookList.Read(HgEngineHookKind.ByteReplacement).Entries
    .First(e => e.Parsed && e.Heading == "PrizeMoney table range");
```

When a reader is missing something, extend that reader. `DSPRE.Core/HgEngine` has no regexes.

The hg-engine sources tab in Validation and where used lists what was read from each file (`HgEngineSourceReport`). `HgEngineMegaTables` reads and writes
the Mega tables for the Form editor, where a form's number is its place in the species' list.

`make` rebuilds archives on every run. For an archive with a build rule, `NarcSync` copies the build's members into the
unpacked folder without asking. A member DSPRE edited since the last sync still asks.

`make` deletes `base/` and extracts it again when `rom.nds` or hg-engine's tools change. Archive edits survive in
`.dspre/unpacked/`. `HgEngineBaseEdits` keeps a copy of DSPRE's other writes to `base/` and `base_dsrom/` in
`.dspre/base-edits/`. After a re-extract, `HgEngineBaseRestore` offers to write them back, skipping code hg-engine now
patches.

## Reference

`Research/` holds documented game knowledge, maintained by human contributors. Bundled tools are in `Tools/` and
are copied next to the exe.
