using System.Collections.Generic;
using System.Linq;

namespace DSPRE
{
    /// <summary>Counts in user text: "1 map", "3 maps".</summary>
    public static class Plural
    {
        public static string Of(int count, string one, string many = null) => $"{count} {(count == 1 ? one : many ?? one + "s")}";

        public static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>"a, b and c"</summary>
        public static string And(IReadOnlyList<string> items) =>
            items.Count < 2 ? string.Join("", items) : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
    }
}
