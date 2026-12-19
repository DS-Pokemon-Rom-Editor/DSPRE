using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        private readonly HashSet<int> _shareSettled = new HashSet<int>();
        private readonly List<(int header, int cellX, int cellY, int map)> _copies = new List<(int header, int cellX, int cellY, int map)>();
        private bool _strokeHeld;
        private int _declinedMap = -1;

        private (int map, HeaderMapCell cell, List<(ushort Header, string Name)> others)? SharingQuestion(int cellIndex)
        {
            HeaderMapCell cell = IsHeaderView && cellIndex >= 0 && cellIndex < _headerCells.Count ? _headerCells[cellIndex] : null;
            int map = cell?.MapIndex ?? _selectedMapIndex;
            if (map < 0 || _shareSettled.Contains(map) || (IsHeaderView && cell == null)) return null;
            List<(ushort Header, string Name)> others = HeaderLinks.HeadersLinking(HeaderLinks.Kind.Map, map)
                .Where(u => !IsHeaderView || u.Header != cell.HeaderId).ToList();
            bool filler = others.Any(u => u.Header == MapHeader.Everywhere);
            if (!filler && others.Count <= (IsHeaderView ? 0 : 1)) { _shareSettled.Add(map); return null; }
            return (map, cell, others);
        }

        // Strokes pause on the question; after Cancel the rest of the stroke is skipped
        private bool HoldForSharing(int cellIndex)
        {
            if (_strokeHeld) return true;
            // Not a positional pattern: the single map view has no cell, and a null never matches one.
            if (SharingQuestion(cellIndex) is not { } question) return false;
            (int map, HeaderMapCell cell, List<(ushort Header, string Name)> others) = question;
            if (map == _declinedMap) return true;
            if (SettledBySetting(map, cell, others)) return false;
            _strokeHeld = true;
            Run(() => AskSharingAsync(map, cell, others), "Asking about the shared map failed.");
            return true;
        }

        public Task<bool> MayChangeShownMapAsync() { _declinedMap = -1; return MayChangeAsync(IsHeaderView ? _selectedHeaderMap : -1); }

        private async Task<bool> MayChangeAsync(int cellIndex)
            => SharingQuestion(cellIndex) is not { } question || await AskSharingAsync(question.map, question.cell, question.others);

        private async Task<bool> AskSharingAsync(int map, HeaderMapCell cell, List<(ushort Header, string Name)> others)
        {
            string question = cell == null ? "Change it for all of them?" : "Change it for all of them, or make a copy for this header?";
            string message = others.Any(u => u.Header == MapHeader.Everywhere)
                ? $"Map {map} is header 0's filler, shown in many places around the world.\n\nChange it everywhere it shows?"
                : $"These headers also use map {map}:\n{HeaderLinks.Describe(others, 8)}\n\n{question}";
            Window owner = _owner as Window;
            try
            {
                if (SettledBySetting(map, cell, others)) return true;
                if (cell == null)
                {
                    if (!await DialogHelper.AskTwoWayAsync(message, "Shared map", "Change it everywhere", "Cancel", owner)) { _declinedMap = map; return false; }
                    _shareSettled.Add(map);
                    return true;
                }
                DialogHelper.MsgResult answer = await DialogHelper.AskThreeWayAsync(message, "Shared map", "Change it everywhere", "Make a copy for this header",
                                                                                    owner: owner);
                if (answer == DialogHelper.MsgResult.Yes) _shareSettled.Add(map);
                else if (answer == DialogHelper.MsgResult.No) CopyForHeader(cell);
                else { _declinedMap = map; return false; }
                return true;
            }
            finally { _strokeHeld = false; }
        }

        // A setting can answer for good; a copy needs a header, so the single map view still asks.
        private bool SettledBySetting(int map, HeaderMapCell cell, List<(ushort Header, string Name)> others)
        {
            Answer choice = SettingsManager.Settings.SharedMapChoice;
            if (others.Any(u => u.Header == MapHeader.Everywhere)) return false;
            if (choice == Answer.Yes) { _shareSettled.Add(map); return true; }
            if (choice == Answer.No && cell != null) { CopyForHeader(cell); return true; }
            return false;
        }

        private readonly List<MapHeader> _headersToSave = new List<MapHeader>();

        private void SaveHeaders()
        {
            foreach (MapHeader header in _headersToSave)
            {
                MapHeader.Save(header);
                AppEvents.RaiseHeaderSaved(this, header.ID);
            }
            _headersToSave.Clear();
        }

        private void CopyForHeader(HeaderMapCell cell)
        {
            int was = cell.MapIndex;
            byte[] bytes = cell.Map.ToByteArray();
            int made = _archive.Add(bytes);
            bool split = _headerCells.Any(c => c != cell && ReferenceEquals(c.Map, cell.Map));
            if (split)
            {
                MapFile shared = cell.Map;
                cell.Map = new MapFile(new MemoryStream(bytes), GameFamily, discardMoveperms: false) { KeptPlates = shared.KeptPlates.ToList() };
                CarryOriginals(shared, cell.Map);
            }
            MapNames.Add("Map " + made);
            cell.MapIndex = made;
            cell.Dirty = true;
            int at = _headerCells.IndexOf(cell);
            if (at >= 0 && at < HeaderMapNames.Count) HeaderMapNames[at] = CellName(cell);
            _copies.Add((cell.HeaderId, cell.CellX, cell.CellY, made));
            _shareSettled.Add(made);
            // A split map changes the set of maps undo tracks: keep the edits unsaved, drop the steps before.
            if (split) DropUndoPast(unsavedAnyway: true);
            MarkDirty();
            RefreshPermissionMap();
            GroundNote = $"Copied map {was} to map {made} for this header.";
        }

        // A matrix only this header uses is changed in place; a shared one is copied for it.
        private void StageCopies()
        {
            foreach (IGrouping<int, (int header, int cellX, int cellY, int map)> made in _copies.GroupBy(c => c.header))
            {
                MapHeader header = MapHeader.GetMapHeader((ushort)made.Key);
                StagedArchive matrices = new StagedArchive(DirNames.Matrices, _staged);
                GameMatrix matrix = new GameMatrix(new MemoryStream(matrices.Read(header.MatrixID)));
                foreach ((int _, int cellX, int cellY, int map) in made) matrix.Maps[cellY, cellX] = (ushort)map;
                bool own = matrix.HasHeadersSection || HeaderLinks.HeadersLinking(HeaderLinks.Kind.Matrix, header.MatrixID).All(u => u.Header == made.Key);
                if (own) matrices.Put(header.MatrixID, matrix.ToByteArray());
                else
                {
                    header.MatrixID = (ushort)matrices.Add(matrix.ToByteArray());
                    _headersToSave.Add(header);
                }
            }
            _copies.Clear();
        }
    }
}
