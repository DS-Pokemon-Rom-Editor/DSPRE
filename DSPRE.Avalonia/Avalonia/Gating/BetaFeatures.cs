using System.Collections.Generic;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>Unfinished parts of finished editors, hidden without --beta.</summary>
    public sealed class BetaFeatures : HiddenFeatures
    {
        public BetaFeatures() : base(Condition.NoBeta)
        {
        }

        public override IReadOnlyDictionary<string, Entry> Entries { get; } = Build(
            ("Beta.WalkTheMap", "Walking the map", "Event editor"),
            ("Beta.AnimatedPreview", "Animated preview", "Event editor and Map editor"),
            ("Beta.TileBoundaries", "Tile boundary overlay", "Event editor and Map editor"),
            ("Beta.MapPainting", "Map painting", "Map editor"),
            ("Beta.PokeathlonStats", "Pokéathlon stats", "Pokémon editor"),
            ("Beta.Swarms", "Swarms", "Special encounters editor"),
            ("Beta.Roamers", "Roamers", "Special encounters editor"));
    }
}
