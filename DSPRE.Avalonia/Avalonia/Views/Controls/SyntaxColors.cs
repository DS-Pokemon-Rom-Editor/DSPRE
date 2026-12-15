using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace DSPRE.Avalonia.Views.Controls
{
    /// <summary>Loads a dark XSHD and its light version for CodeEditor.</summary>
    public static class SyntaxColors
    {
        private static readonly Dictionary<string, string> Light = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Comment"] = "#008000", ["String"] = "#A31515", ["Directive"] = "#AF00DB", ["Number"] = "#098658",
            ["Constant"] = "#0070C1", ["Field"] = "#001080", ["Keyword"] = "#0000FF", ["Label"] = "#267F99",
            ["Command"] = "#795E26", ["Value"] = "#0070C1", ["Key"] = "#0451A5", ["Punctuation"] = "#3B3B3B",
            ["Header"] = "#0070C1", ["Ref"] = "#267F99",
        };

        private static readonly ConditionalWeakTable<IHighlightingDefinition, IHighlightingDefinition> LightTwins = new();

        public static IHighlightingDefinition Load(string xshd, string key)
        {
            try
            {
                IHighlightingDefinition dark = Parse(xshd);
                XDocument doc = XDocument.Parse(xshd);
                foreach (XElement color in doc.Descendants().Where(e => e.Name.LocalName == "Color"))
                    if (Light.TryGetValue((string)color.Attribute("name") ?? "", out string light) && color.Attribute("foreground") != null)
                        color.SetAttributeValue("foreground", light);
                LightTwins.AddOrUpdate(dark, Parse(doc.ToString()));
                return dark;
            }
            catch (Exception ex) { AppLogger.WarnOnce(key, ex); return null; }
        }

        private static IHighlightingDefinition Parse(string xshd)
        {
            using XmlReader reader = XmlReader.Create(new StringReader(xshd));
            return HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }

        /// <summary>A definition with no light version stays as is.</summary>
        internal static IHighlightingDefinition For(IHighlightingDefinition definition, bool light)
        {
            if (definition == null) return null;
            if (light) return LightTwins.TryGetValue(definition, out IHighlightingDefinition twin) ? twin : definition;
            foreach (KeyValuePair<IHighlightingDefinition, IHighlightingDefinition> pair in LightTwins)
                if (ReferenceEquals(pair.Value, definition)) return pair.Key;
            return definition;
        }
    }
}
