namespace DSPRE.Avalonia.ViewModels.Tools
{
    public partial class ResearchHelperViewModel
    {
        /// <summary>Opens what a result row points at. False when it points at nothing to open.</summary>
        public bool OpenRow(object row)
        {
            switch (row)
            {
                case ScriptFileStats s: AvaloniaEditorLauncher.OpenScriptEditor(s.ID); return true;
                case LevelScriptFileStats l: AvaloniaEditorLauncher.OpenLevelScriptEditor(l.ID); return true;
                case VariableUsageResult v: return OpenFile(v.FileType, v.FileID, -1);
                case FlagUsageResult f: return OpenFile(f.FileType, f.FileID, f.EventIndex);
                case ScriptFileReferenceResult r: AvaloniaEditorLauncher.OpenHeaderEditor(r.ReferenceID); return true;
                case ScriptIdUsageResult e: OpenEvent(e); return true;
                case HeaderProperty p: return OpenHeaderProperty(p);
                case OwEntryUsageResult o: NavigateToOwResult(o); return true;
                case TrainerUsageResult trainer: NavigateToTrainerResult(trainer); return true;
                default: return false;
            }
        }

        private static bool OpenFile(string type, int id, int overworld)
        {
            switch (type)
            {
                case "Script": AvaloniaEditorLauncher.OpenScriptEditor(id); return true;
                case "Level script": AvaloniaEditorLauncher.OpenLevelScriptEditor(id); return true;
                case "Event" when overworld >= 0: AvaloniaEditorLauncher.OpenEventEditorWithOverworld(id, overworld); return true;
                case "Event": AvaloniaEditorLauncher.OpenEventEditor(id); return true;
                default: return false;
            }
        }

        private static void OpenEvent(ScriptIdUsageResult e)
        {
            if (e.EventType == "Overworld") AvaloniaEditorLauncher.OpenEventEditorWithOverworld(e.EventFileID, e.EventIndex);
            else if (e.EventType == "Spawnable") AvaloniaEditorLauncher.OpenEventEditorWithSpawnable(e.EventFileID, e.EventIndex);
            else AvaloniaEditorLauncher.OpenEventEditor(e.EventFileID);
        }

        private static bool OpenHeaderProperty(HeaderProperty p)
        {
            if (!int.TryParse(p.Value, out int id)) return false;
            switch (p.Name)
            {
                case "Header": AvaloniaEditorLauncher.OpenHeaderEditor(id); return true;
                case "Script file": AvaloniaEditorLauncher.OpenScriptEditor(id); return true;
                case "Level script": AvaloniaEditorLauncher.OpenLevelScriptEditor(id); return true;
                case "Event file": AvaloniaEditorLauncher.OpenEventEditor(id); return true;
                case "Text archive": AvaloniaEditorLauncher.OpenTextEditor(id); return true;
                case "Matrix": AvaloniaEditorLauncher.OpenMatrixEditor(id); return true;
                case "Area data": AvaloniaEditorLauncher.OpenAreaDataEditor(id); return true;
                default: return false;
            }
        }
    }
}
