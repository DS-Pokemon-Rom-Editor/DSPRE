namespace DSPRE.Avalonia
{
    public static partial class EditorTours
    {
        static partial void RegisterText()
        {
            Add("TextEditorView", "Text editor",
                S(null, "Game text", "Every line of text, in numbered archives."),
                S("toolbar", "Archives", "Pick, add or remove an archive, or import and export one."),
                S("name:LinesGrid", "Lines", "Double-click a line or start typing to edit it. Scripts use its number."),
                S("name:LineButtons", "Adding lines", "Add, remove or move lines."),
                S("toolbar", "Message box", "Shows how the line looks in the game's text box."),
                S("name:ReplacePanel", "Search and replace", "Search this archive or all of them. Double-click a result to go there."),
                S(null, "Shortcuts", "Enter searches. Ctrl+S saves, Ctrl+Z undoes, Ctrl+Y redoes."));

            Add("ScriptEditorView", "Script editor",
                S(null, "Scripts", "Write and edit the scripts a map runs."),
                S("toolbar", "Script files", "Pick a script file, or add, import or export one."),
                S("name:RotomEditor", "Code", "Point at a command to see what it does. Ctrl+click a label to jump there."),
                S("tab:Search", "Search", "Searches every script file. Ctrl+F searches only the open one."),
                S("tab:Diagnostics", "Diagnostics", "Unknown commands, wrong arguments and build errors."),
                S("name:NewToRotom", "New to Rotom?", "Kalaay's guide to what changed since DSPRE 1 and 2."),
                S(null, "Shortcuts", "Ctrl+S saves and builds the file. Build errors show under Diagnostics."));

            Add("LevelScriptEditorView", "Level script editor",
                S(null, "Level scripts", "Scripts that run when a map loads, the game resumes, or a variable is set."),
                S("toolbar", "Files", "Pick, import or export a level script file."),
                S("list", "Triggers", "What this file runs and when."),
                S("name:AddTriggerPanel", "Adding a trigger", "Pick when the trigger fires and which script it runs."),
                S(null, "Shortcuts", "Ctrl+S saves, Ctrl+Z undoes, Ctrl+Y redoes."));

            Add("ScriptCommandGuideView", "Script command database",
                S(null, "Script commands", "Look up any command, movement, flag, variable or sound."),
                S("list", "List", "Search by name, old name, number or description."),
                S("name:DatabaseActions", "Import and export", "Import replaces the project's list after a backup. Export saves a copy."));

            Add("FontEditorView", "Font editor",
                S(null, "Fonts", "The letters the game writes with."),
                S("toolbar", "Font and pictures", "Pick or add a font, or export and import letters as PNG."),
                S("list", "Letters", "Every letter. Search, or show only drawn, empty or unassigned ones."),
                S("type:GlyphPainter", "Drawing", "Left paints, right rubs out. Width sets the letter's spacing."),
                S("name:ShadePicker", "Shades", "The four shades a letter can use."),
                S("type:FontSampleLine", "Sample", "Type a sentence to see it at game size."),
                S(null, "Shortcuts", "Ctrl+S saves, Ctrl+Z undoes, Ctrl+Y redoes."));

            Add("CharMapManagerView", "Character map manager",
                S(null, "Character map", "The text each character code stands for."),
                S("list", "Characters", "Every code. Double-click one to copy it."),
                S("name:CharSearch", "Search", "Find a character, or a code as 0x and a number."),
                S("name:AliasPanel", "Aliases", "Another name to type for a code."),
                S("name:MapActions", "Your own map", "Make your own character map, then update or delete it later."),
                S(null, "Shortcuts", "Enter searches. Ctrl+S saves."));
        }
    }
}
