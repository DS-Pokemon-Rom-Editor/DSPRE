using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DSPRE.HgEngine
{
    /// <summary>hg-engine's added backdrops, and the platform tables it repoints.</summary>
    public static class HgEngineBattleBackgrounds
    {
        public const string RelPath = "src/battle/battle_input.c";
        private static readonly string[] Headers = { "include/constants/battle_constants.h", "include/constants/file.h" };

        public sealed record Backdrop(int Drawing, bool DayNightPalettes, bool HasPlatforms);
        public sealed record Platforms(int PlayerDrawing, int OpponentDrawing, int[] Palettes);

        public sealed class Tables
        {
            public int VanillaBackdrops;
            /// <summary>By id minus VanillaBackdrops. A gap is null.</summary>
            public List<Backdrop> AddedBackdrops = new List<Backdrop>();
            public List<Platforms> Terrains = new List<Platforms>();
            public Dictionary<int, string> BackdropNames = new Dictionary<int, string>();
            public Dictionary<int, string> TerrainNames = new Dictionary<int, string>();
            public int BackdropCount => VanillaBackdrops + AddedBackdrops.Count;
            /// <summary>Drawn for a backdrop without platforms.</summary>
            public int NoPlatformsTerrain = -1;
        }

        private static string _readFrom;
        private static Tables _read;

        public static Tables Current
        {
            get
            {
                if (!HgEngineProject.IsActive) return null;
                string path = Path.Combine(HgEngineProject.RepoPathUnc, RelPath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path)) return null;
                string text = HgEngineFileCache.GetText(path);
                if (!ReferenceEquals(text, _readFrom)) { _read = Parse(text); _readFrom = text; }
                return _read;
            }
        }

        private static Tables Parse(string text)
        {
            HgEngineSymbolTable[] tables = Headers.Select(HgEngineSymbolTable.Load).Where(t => t != null).ToArray();
            int? Lookup(string name)
            {
                if (name == "TRUE") return 1;
                if (name == "FALSE") return 0;
                foreach (HgEngineSymbolTable t in tables) if (t.TryGetValue(name, out int v)) return v;
                return null;
            }
            int? Value(string expression) => HgEngineSourceExpression.TryEvaluate(expression, Lookup, out int v) ? v : null;

            CSourceFile file = CSourceFile.For(text);
            Tables result = new Tables
            {
                VanillaBackdrops = Lookup("NUM_VANILLA_BATTLE_BACKGROUNDS") ?? 23,
                NoPlatformsTerrain = Lookup("TERRAIN_ELECTRIC_TERRAIN") ?? -1,
            };
            foreach (HgEngineSymbolTable t in tables)
                foreach (KeyValuePair<string, int> p in t.ByName)
                {
                    if (p.Key.StartsWith("BATTLE_BG_", StringComparison.Ordinal)) result.BackdropNames.TryAdd(p.Value, Words(p.Key, "BATTLE_BG_"));
                    else if (p.Key.StartsWith("TERRAIN_", StringComparison.Ordinal)) result.TerrainNames.TryAdd(p.Value, Words(p.Key, "TERRAIN_"));
                }

            foreach ((int index, CInitItem item) in Indexed(file.Find("NewBattleBgTable"), Value))
            {
                if (item.List == null || Value(item.List.Field("baseEntry")?.ValueText(text)) is not int drawing) continue;
                while (result.AddedBackdrops.Count <= index) result.AddedBackdrops.Add(null);
                result.AddedBackdrops[index] = new Backdrop(drawing,
                    Value(item.List.Field("hasDayNightPals")?.ValueText(text) ?? "0") == 1,
                    Value(item.List.Field("hasPlatforms")?.ValueText(text) ?? "0") == 1);
            }

            Dictionary<int, int> player = Column(file.Find("TerrainPlatformPlayerNCGR"), text, Value);
            Dictionary<int, int> opponent = Column(file.Find("TerrainPlatformEnemyNCGR"), text, Value);
            Dictionary<int, int[]> palettes = new Dictionary<int, int[]>();
            foreach ((int index, CInitItem item) in Indexed(file.Find("TerrainPlatformPalettes"), Value))
            {
                int[] three = item.List?.Items.Select(i => Value(i.ValueText(text)) ?? -1).ToArray();
                if (three != null && three.Length == 3 && three.All(v => v >= 0)) palettes[index] = three;
            }
            int terrains = player.Count == 0 ? 0 : player.Keys.Max() + 1;
            for (int t = 0; t < terrains; t++)
                result.Terrains.Add(player.TryGetValue(t, out int p) && opponent.TryGetValue(t, out int o) && palettes.TryGetValue(t, out int[] pal)
                    ? new Platforms(p, o, pal) : null);
            return result;
        }

        private static IEnumerable<(int Index, CInitItem Item)> Indexed(CDeclaration table, Func<string, int?> value)
        {
            if (table?.Init == null) yield break;
            foreach (CInitItem item in table.Init.Items)
                if (!item.IsConditional && item.IndexText != null && value(item.IndexText) is int index && index >= 0) yield return (index, item);
        }

        private static Dictionary<int, int> Column(CDeclaration table, string text, Func<string, int?> value)
        {
            Dictionary<int, int> column = new Dictionary<int, int>();
            foreach ((int index, CInitItem item) in Indexed(table, value))
                if (value(item.ValueText(text)) is int v) column[index] = v;
            return column;
        }

        private static string Words(string constant, string prefix) =>
            System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(constant.Substring(prefix.Length).Replace('_', ' ').ToLowerInvariant());
    }
}
