using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace DSPRE.ROMFiles
{
    /// <summary>Script, function and action headers in Rotom sources.</summary>
    public static class RotomScriptHeaders
    {
        public static readonly Regex Header = new Regex(
            @"^\s*(?:script|function|action)\s+(\S+?)\s*(?:#(\d+))?\s*:", RegexOptions.Compiled);

        private static readonly Regex Script = new Regex(@"^\s*script\s+(\S+?)\s*#(\d+)\s*:", RegexOptions.Compiled);

        public static string SourceDir() =>
            string.IsNullOrEmpty(RomInfo.WorkDir) ? null : Path.Combine(RomInfo.DspreDir, "expanded", "scripts");

        public static string PathFor(int fileId) => Path.Combine(SourceDir() ?? "", fileId.ToString("D4") + ".rotom");

        /// <summary>Script numbers to names in a file's source.</summary>
        public static Dictionary<int, string> ScriptNames(int fileId)
        {
            Dictionary<int, string> names = new Dictionary<int, string>();
            if (!RomInfo.HasRotomProject || fileId < 0) return names;
            string path = PathFor(fileId);
            if (!File.Exists(path)) return names;
            try
            {
                foreach (string line in RotomTool.ReadSource(path).Split('\n'))
                {
                    Match m = Script.Match(line);
                    if (m.Success && int.TryParse(m.Groups[2].Value, out int number)) names.TryAdd(number, m.Groups[1].Value);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                AppLogger.WarnOnce("RotomScriptHeaders.ScriptNames", ex);
            }
            return names;
        }
    }
}
