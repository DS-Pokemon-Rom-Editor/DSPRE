using System;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>Keys hidden while a condition holds.</summary>
    public abstract class HiddenElement
    {
        public sealed record Entry(string Name, string Where);

        protected HiddenElement(Condition when)
        {
            When = when;
        }

        public Condition When { get; }

        public abstract IReadOnlyDictionary<string, Entry> Entries { get; }

        public bool Hides(string key) => When.Hiding && key != null && Entries.ContainsKey(key);

        public int Count => Entries.Count;

        public IEnumerable<KeyValuePair<string, int>> CountByWhere() =>
            Entries.Values.GroupBy(e => e.Where)
                   .Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
                   .OrderByDescending(p => p.Value)
                   .ThenBy(p => p.Key, StringComparer.Ordinal);

        protected static IReadOnlyDictionary<string, Entry> Build(params (string Key, string Name, string Where)[] items) =>
            items.ToDictionary(i => i.Key, i => new Entry(i.Name, i.Where), StringComparer.OrdinalIgnoreCase);
    }
}
