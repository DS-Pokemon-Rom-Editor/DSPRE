using DSPRE.Graphics;
using System;
using System.Collections.Generic;
using DSPRE.ROMFiles;

namespace DSPRE
{
    /// <summary>One entry in the move-script command guide: a command's single-word name, friendly title,
    /// parameter list and one-line description.</summary>
    public readonly struct GuideEntry
    {
        public string Command { get; }
        public string Title { get; }
        public string Params { get; }
        public string Description { get; }
        public string OldName { get; }

        public GuideEntry(string command, string title, string paramsText, string description, string oldName = "")
        {
            Command = command; Title = title; Params = paramsText; Description = description; OldName = oldName;
        }
    }

    /// <summary>Builds the reference list shown by the move-script command guide, covering every opcode known
    /// to either game version so the guide stays useful regardless of which ROM is loaded.</summary>
    public static class ScriptCommandGuide
    {
        public static IReadOnlyList<GuideEntry> ForWest()
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<GuideEntry> list = new List<GuideEntry>();
            foreach (BattleAnimCommand op in BattleAnimCommands.Table(WazaSeqVersion.Plat)) Add(list, seen, op.Name, false);
            foreach (BattleAnimCommand op in BattleAnimCommands.Table(WazaSeqVersion.HGSS)) Add(list, seen, op.Name, false);
            list.Sort((a, b) => string.CompareOrdinal(a.Command, b.Command));
            return list;
        }

        public static IReadOnlyList<GuideEntry> ForWazaSeq()
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<GuideEntry> list = new List<GuideEntry>();
            foreach (WazaSeqVersion v in new[] { WazaSeqVersion.DP, WazaSeqVersion.Plat, WazaSeqVersion.HGSS })
                foreach (WazaSeqOp op in WazaSeqOpcodes.Table(v)) Add(list, seen, op.Name, true);
            list.Sort((a, b) => string.CompareOrdinal(a.Command, b.Command));
            return list;
        }

        /// <summary>The loaded ROM's event-script commands, from the active script command database.</summary>
        public static IReadOnlyList<GuideEntry> ForEventScripts()
        {
            List<GuideEntry> list = new List<GuideEntry>();
            foreach (KeyValuePair<ushort, DSPRE.Resources.ScriptCommandInfo> kv in RomInfo.GetScriptCommandInfoDict())
            {
                DSPRE.Resources.ScriptCommandInfo info = kv.Value;
                List<string> ps = new List<string>();
                if (info.HasConditionalParameters) ps.Add("depends on the first value");
                else
                    for (int i = 0; i < info.ParameterCount; i++)
                    {
                        // Database names already carry their type; an unnamed one shows its size instead.
                        bool named = info.ParameterNames != null && i < info.ParameterNames.Count && !string.IsNullOrWhiteSpace(info.ParameterNames[i]);
                        ps.Add(named ? info.ParameterNames[i] : $"{info.ParameterSizes[i]} bytes");
                    }
                string oldName = info.LegacyName != null && info.LegacyName != info.Name ? info.LegacyName : "";
                list.Add(new GuideEntry(info.Name, $"0x{kv.Key:X4}", string.Join(", ", ps), info.Description ?? "", oldName));
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Title, b.Title));
            return list;
        }

        public static IReadOnlyList<GuideEntry> ForMovements()
        {
            List<GuideEntry> list = new List<GuideEntry>();
            foreach (KeyValuePair<ushort, DSPRE.Resources.MovementCommandInfo> kv in DSPRE.Resources.ScriptDatabase.MovementsDict)
                list.Add(new GuideEntry(kv.Value.Name, $"0x{kv.Key:X4}", "", kv.Value.Description ?? ""));
            list.Sort((a, b) => string.CompareOrdinal(a.Title, b.Title));
            return list;
        }

        /// <summary>Rotom database sounds, flags or vars by number.</summary>
        public static IReadOnlyList<GuideEntry> ForRotomList(string key)
        {
            List<(int Id, GuideEntry Entry)> rows = new List<(int, GuideEntry)>();
            string path = RomInfo.HasRotomProject ? RotomTool.ProjectDatabaseFile() : null;
            if (path == null || !System.IO.File.Exists(path)) return Array.Empty<GuideEntry>();
            try
            {
                using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(PlainFiles.ReadBytes(path));
                if (!doc.RootElement.TryGetProperty(key, out System.Text.Json.JsonElement list)) return Array.Empty<GuideEntry>();
                foreach (System.Text.Json.JsonProperty p in list.EnumerateObject())
                {
                    bool byNumber = int.TryParse(p.Name, out int id);
                    string name = byNumber ? Text(p.Value, "name") : p.Name;
                    if (!byNumber && !(p.Value.TryGetProperty("id", out System.Text.Json.JsonElement v) && v.TryGetInt32(out id))) continue;
                    rows.Add((id, new GuideEntry(name ?? "", id.ToString(), "", Text(p.Value, "description") ?? "")));
                }
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is System.Text.Json.JsonException || ex is InvalidOperationException)
            {
                AppLogger.WarnOnce("ScriptCommandGuide.ForRotomList", ex);
            }
            rows.Sort((a, b) => a.Id.CompareTo(b.Id));
            return rows.ConvertAll(r => r.Entry);
        }

        private static string Text(System.Text.Json.JsonElement e, string property) =>
            e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty(property, out System.Text.Json.JsonElement v)
            && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;

        public static IReadOnlyList<GuideEntry> ForComparisonOperators()
        {
            List<GuideEntry> list = new List<GuideEntry>();
            foreach (KeyValuePair<ushort, string> kv in DSPRE.Resources.ScriptDatabase.ComparisonOperatorsDict)
                list.Add(new GuideEntry(kv.Value, kv.Key.ToString(), "", ""));
            list.Sort((a, b) => string.CompareOrdinal(a.Title, b.Title));
            return list;
        }

        private static void Add(List<GuideEntry> list, HashSet<string> seen, string opName, bool script)
        {
            if (!seen.Add(opName)) return;
            string command = BattleAnimSchema.CommandName(opName, script);
            string title = BattleAnimSchema.OpcodeDisplay(opName, script);
            string desc = BattleAnimSchema.OpcodeDoc(opName, script);
            List<string> ps = new List<string>();
            for (int i = 0; i < 16; i++)
            {
                string label = BattleAnimSchema.ParamName(opName, i, script);
                if (label.StartsWith("Param ", StringComparison.Ordinal)) break;
                ps.Add(BattleAnimSchema.ArgToken(opName, i, script));
            }
            list.Add(new GuideEntry(command, title, string.Join(", ", ps), desc));
        }
    }
}
