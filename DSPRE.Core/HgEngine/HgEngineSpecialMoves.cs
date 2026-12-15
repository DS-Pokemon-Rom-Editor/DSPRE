using System.Collections.Generic;

namespace DSPRE.HgEngine
{
    /// <summary>Z-moves and Max moves, which hg-engine and DSPRE don't fully support yet.</summary>
    public static class HgEngineSpecialMoves
    {
        public enum Group { None, ZMove, MaxMove }

        public static readonly string[] ZMoves =
        {
            "BREAKNECK_BLITZ_PHYSICAL", "BREAKNECK_BLITZ_SPECIAL", "ALL_OUT_PUMMELING_PHYSICAL", "ALL_OUT_PUMMELING_SPECIAL",
            "SUPERSONIC_SKYSTRIKE_PHYSICAL", "SUPERSONIC_SKYSTRIKE_SPECIAL", "ACID_DOWNPOUR_PHYSICAL", "ACID_DOWNPOUR_SPECIAL",
            "TECTONIC_RAGE_PHYSICAL", "TECTONIC_RAGE_SPECIAL", "CONTINENTAL_CRUSH_PHYSICAL", "CONTINENTAL_CRUSH_SPECIAL",
            "SAVAGE_SPIN_OUT_PHYSICAL", "SAVAGE_SPIN_OUT_SPECIAL", "NEVER_ENDING_NIGHTMARE_PHYSICAL", "NEVER_ENDING_NIGHTMARE_SPECIAL",
            "CORKSCREW_CRASH_PHYSICAL", "CORKSCREW_CRASH_SPECIAL", "INFERNO_OVERDRIVE_PHYSICAL", "INFERNO_OVERDRIVE_SPECIAL",
            "HYDRO_VORTEX_PHYSICAL", "HYDRO_VORTEX_SPECIAL", "BLOOM_DOOM_PHYSICAL", "BLOOM_DOOM_SPECIAL",
            "GIGAVOLT_HAVOC_PHYSICAL", "GIGAVOLT_HAVOC_SPECIAL", "SHATTERED_PSYCHE_PHYSICAL", "SHATTERED_PSYCHE_SPECIAL",
            "SUBZERO_SLAMMER_PHYSICAL", "SUBZERO_SLAMMER_SPECIAL", "DEVASTATING_DRAKE_PHYSICAL", "DEVASTATING_DRAKE_SPECIAL",
            "BLACK_HOLE_ECLIPSE_PHYSICAL", "BLACK_HOLE_ECLIPSE_SPECIAL", "TWINKLE_TACKLE_PHYSICAL", "TWINKLE_TACKLE_SPECIAL",
            "CATASTROPIKA", "SINISTER_ARROW_RAID", "MALICIOUS_MOONSAULT", "OCEANIC_OPERETTA", "GUARDIAN_OF_ALOLA",
            "SOUL_STEALING_7_STAR_STRIKE", "STOKED_SPARKSURFER", "PULVERIZING_PANCAKE", "EXTREME_EVOBOOST", "GENESIS_SUPERNOVA",
            "10_000_000_VOLT_THUNDERBOLT", "LIGHT_THAT_BURNS_THE_SKY", "SEARING_SUNRAZE_SMASH", "MENACING_MOONRAZE_MAELSTROM",
            "LETS_SNUGGLE_FOREVER", "SPLINTERED_STORMSHARDS", "CLANGOROUS_SOULBLAZE",
        };

        public static readonly string[] MaxMoves =
        {
            "MAX_GUARD", "MAX_FLARE", "MAX_FLUTTERBY", "MAX_LIGHTNING", "MAX_STRIKE", "MAX_KNUCKLE", "MAX_PHANTASM",
            "MAX_HAILSTORM", "MAX_OOZE", "MAX_GEYSER", "MAX_AIRSTREAM", "MAX_STARFALL", "MAX_WYRMWIND", "MAX_MINDSTORM",
            "MAX_ROCKFALL", "MAX_QUAKE", "MAX_DARKNESS", "MAX_OVERGROWTH", "MAX_STEELSPIKE",
            "G_MAX_WILDFIRE", "G_MAX_BEFUDDLE", "G_MAX_VOLT_CRASH", "G_MAX_GOLD_RUSH", "G_MAX_CHI_STRIKE", "G_MAX_TERROR",
            "G_MAX_RESONANCE", "G_MAX_CUDDLE", "G_MAX_REPLENISH", "G_MAX_MALODOR", "G_MAX_STONESURGE", "G_MAX_WIND_RAGE",
            "G_MAX_STUN_SHOCK", "G_MAX_FINALE", "G_MAX_DEPLETION", "G_MAX_GRAVITAS", "G_MAX_VOLCALITH", "G_MAX_SANDBLAST",
            "G_MAX_SNOOZE", "G_MAX_TARTNESS", "G_MAX_SWEETNESS", "G_MAX_SMITE", "G_MAX_STEELSURGE", "G_MAX_MELTDOWN",
            "G_MAX_FOAM_BURST", "G_MAX_CENTIFERNO", "G_MAX_VINE_LASH", "G_MAX_CANNONADE", "G_MAX_DRUM_SOLO", "G_MAX_FIREBALL",
            "G_MAX_HYDROSNIPE", "G_MAX_ONE_BLOW", "G_MAX_RAPID_FLOW",
        };

        private static HgEngineSymbolTable _readFrom;
        private static Dictionary<int, Group> _groups;

        /// <summary>None without a checkout, or for a move in neither table.</summary>
        public static Group GroupOf(int moveId)
        {
            if (!HgEngineProject.IsActive) return Group.None;
            HgEngineSymbolTable moves = HgEngineSymbolTable.Load("include/constants/moves.h");
            if (moves == null) return Group.None;
            if (!ReferenceEquals(moves, _readFrom))
            {
                Dictionary<int, Group> groups = new Dictionary<int, Group>();
                foreach (string name in ZMoves) if (moves.TryGetValue("MOVE_" + name, out int id)) groups[id] = Group.ZMove;
                foreach (string name in MaxMoves) if (moves.TryGetValue("MOVE_" + name, out int id)) groups[id] = Group.MaxMove;
                _groups = groups;
                _readFrom = moves;
            }
            return _groups.TryGetValue(moveId, out Group group) ? group : Group.None;
        }
    }
}
