using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static DSPRE.RomInfo;

namespace DSPRE.ROMFiles
{
    /// <summary>
    /// Which map headers link a given file, for the editors that remove the last file of an archive: a header
    /// still pointing at a removed file would load garbage, so removal is refused while one does.
    /// </summary>
    public static class HeaderLinks
    {
        public enum Kind { Script, LevelScript, Event, Text, Matrix, AreaData, Encounters, Map, Camera, Headbutt }

        public static List<(ushort Header, string Name)> HeadersLinking(Kind kind, int fileId)
        {
            if (kind == Kind.Map) return HeadersShowingMap(fileId);
            List<(ushort Header, string Name)> uses = new List<(ushort Header, string Name)>();
            int count;
            try { count = GetHeaderCount(); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { return uses; }
            // HGSS headbutt files go by header number, so file N belongs to header N.
            if (kind == Kind.Headbutt)
            {
                if (fileId >= 0 && fileId < count) uses.Add(((ushort)fileId, InternalName((ushort)fileId)));
                return uses;
            }
            for (ushort id = 0; id < count; id++)
            {
                MapHeader header;
                try { header = MapHeader.GetMapHeader(id); }
                catch (Exception e) when (e is System.IO.IOException || e is ArgumentException || e is IndexOutOfRangeException) { continue; }
                if (header == null) continue;
                int linked = kind switch
                {
                    Kind.Script => header.ScriptFileID,
                    Kind.LevelScript => header.LevelScriptID,
                    Kind.Event => header.EventFileID,
                    Kind.Text => header.TextArchiveID,
                    Kind.Matrix => header.MatrixID,
                    Kind.AreaData => header.AreaDataID,
                    Kind.Encounters => header.WildPokemon,
                    Kind.Camera => header.CameraAngleID,
                    _ => -1,
                };
                if (linked == fileId) uses.Add((id, InternalName(id)));
            }
            return uses;
        }

        /// <summary>Headers shown over a map: the matrix cell's header, else every header loading the matrix.</summary>
        private static List<(ushort Header, string Name)> HeadersShowingMap(int map)
            => MapCells().Where(c => c.Map == map).Select(c => c.Header).Distinct().OrderBy(h => h).Select(h => (h, InternalName(h))).ToList();

        /// <summary>Every matrix cell with a map, once per header shown there.</summary>
        public static List<(int Map, ushort Header, int X, int Y)> MapCells()
        {
            List<(int, ushort, int, int)> cells = new List<(int, ushort, int, int)>();
            Dictionary<int, List<ushort>> byMatrix = new Dictionary<int, List<ushort>>();
            int headers, matrices;
            try { (headers, matrices) = (GetHeaderCount(), Filesystem.GetMatrixCount()); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { return cells; }
            for (ushort h = 0; h < headers; h++)
            {
                MapHeader header;
                try { header = MapHeader.GetMapHeader(h); }
                catch (Exception e) when (e is System.IO.IOException || e is System.IO.EndOfStreamException || e is ArgumentException) { continue; }
                if (header == null) continue;
                if (!byMatrix.TryGetValue(header.MatrixID, out List<ushort> list)) byMatrix[header.MatrixID] = list = new List<ushort>();
                list.Add(h);
            }
            for (int m = 0; m < matrices; m++)
            {
                GameMatrix matrix;
                try { matrix = new GameMatrix(m); }
                catch (Exception e) when (e is System.IO.IOException || e is System.IO.EndOfStreamException || e is ArgumentException) { continue; }
                for (int y = 0; y < matrix.Height; y++)
                    for (int x = 0; x < matrix.Width; x++)
                    {
                        int map = matrix.Maps[y, x];
                        if (map == GameMatrix.EMPTY) continue;
                        if (matrix.HasHeadersSection) { if (matrix.Headers[y, x] != GameMatrix.EMPTY) cells.Add((map, matrix.Headers[y, x], x, y)); }
                        else if (byMatrix.TryGetValue(m, out List<ushort> users)) cells.AddRange(users.Select(h => (map, h, x, y)));
                    }
            }
            return cells;
        }

        /// <summary>The headers as a short list for a message, one per line.</summary>
        public static string Describe(IReadOnlyList<(ushort Header, string Name)> uses, int shown = 12)
        {
            string list = string.Join(Environment.NewLine, uses.Take(shown).Select(u => $"- header {u.Header} ({u.Name})"));
            return uses.Count > shown ? list + Environment.NewLine + $"- and {uses.Count - shown} more" : list;
        }

        private static string InternalName(ushort id)
        {
            try
            {
                byte[] raw = DSUtils.ReadFromFile(InternalNamesPath, (long)id * InternalNameLength, InternalNameLength);
                return Encoding.ASCII.GetString(raw).TrimEnd('\0', ' ');
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { return ""; }
        }
    }
}
