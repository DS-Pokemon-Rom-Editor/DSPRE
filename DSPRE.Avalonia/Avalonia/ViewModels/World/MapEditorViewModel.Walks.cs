using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.Avalonia.Gl;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        private Dictionary<int, Dictionary<(int x, int z), (int script, int who)>> _walks;
        private Dictionary<int, List<ScriptedWalks.Tile>> _walkSteps;
        private string _walksFor;
        // People and doors per cell, to warn when a stroke walls them in.
        private Dictionary<int, Dictionary<(int x, int z), string>> _standing;
        private readonly HashSet<(int cell, int x, int z)> _strokePainted = new HashSet<(int cell, int x, int z)>();

        private Dictionary<int, Dictionary<(int x, int z), (int script, int who)>> Walks()
        {
            string key = IsHeaderView ? $"header {_headerId}" : $"map {_selectedMapIndex}";
            if (_walks != null && _walksFor == key) return _walks;
            _walksFor = key;
            _walks = new Dictionary<int, Dictionary<(int x, int z), (int script, int who)>>();
            _walkSteps = new Dictionary<int, List<ScriptedWalks.Tile>>();
            _standing = new Dictionary<int, Dictionary<(int x, int z), string>>();
            try
            {
                List<(int cell, ushort header, int cx, int cy)> cells = IsHeaderView
                    ? _headerCells.Select((c, i) => (i, c.HeaderId, c.CellX, c.CellY)).ToList()
                    : HeadersUsingMap(_selectedMapIndex).Select(h => (0, h.header, h.x, h.y)).ToList();
                foreach (IGrouping<ushort, (int cell, ushort header, int cx, int cy)> byHeader in cells.GroupBy(c => c.header))
                {
                    MapHeader header = MapHeader.GetMapHeader(byHeader.Key);
                    if (header == null) continue;
                    EventFile events = EventsOf(header.EventFileID);
                    List<ScriptedWalks.Tile> walked = ScriptedWalks.Of(new ScriptFile(header.ScriptFileID), events);
                    List<(int x, int z, string what)> stand = events.Overworlds.Select(o => (o.XMatrixPosition * MapFile.MapSize + o.XMapPosition, o.YMatrixPosition * MapFile.MapSize + o.YMapPosition, $"overworld {o.OwID}"))
                        .Concat(events.Warps.Select((w, i) => (w.XMatrixPosition * MapFile.MapSize + w.XMapPosition, w.YMatrixPosition * MapFile.MapSize + w.YMapPosition, $"warp {i}")))
                        .Concat(events.Triggers.SelectMany((t, i) => Enumerable.Range(0, Math.Max(1, (int)t.WidthX) * Math.Max(1, (int)t.HeightY)).Select(k =>
                            (t.XMatrixPosition * MapFile.MapSize + t.XMapPosition + k % Math.Max(1, (int)t.WidthX),
                             t.YMatrixPosition * MapFile.MapSize + t.YMapPosition + k / Math.Max(1, (int)t.WidthX), $"trigger {i}")))).ToList();
                    foreach ((int cell, ushort _, int cx, int cy) in byHeader)
                        foreach ((int gx, int gz, string what) in stand)
                        {
                            int x = gx - cx * MapFile.MapSize, z = gz - cy * MapFile.MapSize;
                            if (!MapFile.OnMap(x, z)) continue;
                            if (!_standing.TryGetValue(cell, out Dictionary<(int x, int z), string> on)) _standing[cell] = on = new Dictionary<(int x, int z), string>();
                            on.TryAdd((x, z), what);
                        }
                    foreach ((int cell, ushort _, int cx, int cy) in byHeader)
                        foreach (ScriptedWalks.Tile t in walked)
                        {
                            int x = t.X - cx * MapFile.MapSize, z = t.Z - cy * MapFile.MapSize;
                            if (MapFile.OnMap(x - t.Dx, z - t.Dz) || MapFile.OnMap(x, z))
                            {
                                if (!_walkSteps.TryGetValue(cell, out List<ScriptedWalks.Tile> steps)) _walkSteps[cell] = steps = new List<ScriptedWalks.Tile>();
                                steps.Add(t with { X = x, Z = z });
                            }
                            if (!MapFile.OnMap(x, z)) continue;
                            if (!_walks.TryGetValue(cell, out Dictionary<(int x, int z), (int script, int who)> here)) _walks[cell] = here = new Dictionary<(int x, int z), (int script, int who)>();
                            here.TryAdd((x, z), (t.Script, t.Who));
                        }
                }
            }
            catch (Exception ex) when (AppLogger.Noted("MapEditorViewModel.Walks", ex)) { }
            return _walks;
        }

        // Orange for walked tiles, blue under people, yellow on doors
        private void AddWalkMarks(List<float> v)
        {
            if (Model3D == null) return;
            NsbmdRenderModel m = Model3D;
            foreach ((int ci, int cx, int cy) in PaintableCells())
            {
                if (!m.TryCellPlacement(cx, cy, out NsbmdRenderModel.CellPlacement cp)) continue;
                Dictionary<(int x, int z), (int script, int who)> here = Walks().GetValueOrDefault(ci);
                float tsx = cp.Width / MapFile.MapSize, tsz = cp.Height / MapFile.MapSize;
                void Mark(int x, int z, float inset, float r, float g, float b)
                {
                    float x0 = cp.OriginX + (x + inset) * tsx, x1 = cp.OriginX + (x + 1 - inset) * tsx, z0 = cp.OriginZ + (z + inset) * tsz, z1 = cp.OriginZ + (z + 1 - inset) * tsz;
                    float y = m.SurfaceY((x0 + x1) / 2, (z0 + z1) / 2) + tsx * 0.05f;
                    Flat(v, m, x0, z0, x1, z1, y, r, g, b);
                }
                if (_standing != null && _standing.TryGetValue(ci, out Dictionary<(int x, int z), string> on))
                    foreach (KeyValuePair<(int x, int z), string> e in on)
                        if (e.Value.StartsWith("overworld", StringComparison.Ordinal)) Mark(e.Key.x, e.Key.z, 0.15f, 0.25f, 0.6f, 1f);
                        else if (e.Value.StartsWith("warp", StringComparison.Ordinal)) Mark(e.Key.x, e.Key.z, 0.15f, 1f, 0.85f, 0.2f);
                if (here != null && _walkSteps.TryGetValue(ci, out List<ScriptedWalks.Tile> steps))
                    foreach (ScriptedWalks.Tile t in steps) Step(m, cp, v, t);
            }
        }

        private static void Step(NsbmdRenderModel m, NsbmdRenderModel.CellPlacement cp, List<float> v, ScriptedWalks.Tile t)
        {
            float tsx = cp.Width / MapFile.MapSize, tsz = cp.Height / MapFile.MapSize;
            (float x, float z) Centre(float x, float z) => (cp.OriginX + (x + 0.5f) * tsx, cp.OriginZ + (z + 0.5f) * tsz);
            (float ax, float az) = Centre(t.X - t.Dx, t.Z - t.Dz);
            (float bx, float bz) = Centre(t.X, t.Z);
            float y = Math.Max(m.SurfaceY(ax, az), m.SurfaceY(bx, bz)) + tsx * 0.06f;
            float half = tsx * 0.07f, head = tsx * 0.22f;
            (float px, float pz) = (-t.Dz * half, t.Dx * half);
            (float tipX, float tipZ) = (bx - t.Dx * tsx * 0.15f, bz - t.Dz * tsz * 0.15f);
            (float neckX, float neckZ) = (tipX - t.Dx * head, tipZ - t.Dz * head);
            (float r, float g, float b) = WalkColour(t.Walk);
            AddQuad(v, m.ToNormalized(ax + px, y, az + pz), m.ToNormalized(neckX + px, y, neckZ + pz),
                    m.ToNormalized(neckX - px, y, neckZ - pz), m.ToNormalized(ax - px, y, az - pz), r, g, b);
            (float wx, float wz) = (-t.Dz * head * 0.7f, t.Dx * head * 0.7f);
            AddQuad(v, m.ToNormalized(neckX + wx, y, neckZ + wz), m.ToNormalized(tipX, y, tipZ),
                    m.ToNormalized(tipX, y, tipZ), m.ToNormalized(neckX - wx, y, neckZ - wz), r, g, b);
        }

        private static (float r, float g, float b) WalkColour(int walk) => (walk % 3) switch
        {
            0 => (1f, 0.55f, 0.1f),
            1 => (1f, 0.3f, 0.45f),
            _ => (0.95f, 0.8f, 0.15f),
        };

        private string _walkWarning;

        private void NoteWalks()
        {
            string careful = WalksBroken();
            if (careful != null) GroundNote = careful;
            else ForgetWalkWarning();
            _walkWarning = careful;
        }

        private void ForgetWalkWarning()
        {
            if (_walkWarning != null && GroundNote == _walkWarning) GroundNote = "";
            _walkWarning = null;
        }

        // Surf water has a walkable walk byte, so its type stops people
        private static bool Stops(byte collision, byte type) => TilePermissions.IsBlocked(collision) || TilePermissions.IsSurfWater(type, RomInfo.GameFamily);

        // Water or a ledge on a scripted walk freezes the scene (seen in HeartGold); walls and trees don't
        private string WalksBroken()
        {
            List<string> broken = new List<string>(), covered = new List<string>();
            Walks();
            foreach ((int cell, int x, int z) in _strokePainted)
            {
                if (_standing != null && _standing.TryGetValue(cell, out Dictionary<(int x, int z), string> on) && on.TryGetValue((x, z), out string what)
                    && MapAt(cell).map is MapFile under && Stops(under.Collisions[z, x], under.Types[z, x]) && !covered.Contains(what)
                    && _wallsBefore.TryGetValue((cell, x, z), out (byte collision, byte type) was) && !Stops(was.collision, was.type))
                    covered.Add(what);
                if (!Walks().TryGetValue(cell, out Dictionary<(int x, int z), (int script, int who)> here) || !here.TryGetValue((x, z), out (int script, int who) walk)) continue;
                MapFile map = MapAt(cell).map;
                byte type = map.Types[z, x];
                bool blocks = TilePermissions.IsSurfWater(type, RomInfo.GameFamily) || TilePermissions.IsLedge(type, RomInfo.GameFamily);
                string said = $"script {walk.script} walks overworld {walk.who}";
                if (blocks && !broken.Contains(said)) broken.Add(said);
            }
            _strokePainted.Clear();
            _wallsBefore.Clear();
            if (covered.Count > 0)
                return $"{Plural.Capital(string.Join(", ", covered))} {(covered.Count == 1 ? "is" : "are")} now on water or a blocked tile.";
            return broken.Count == 0 ? null
                : $"{Plural.Capital(Plural.And(broken))} onto water or a ledge (orange tiles), so the scene freezes.";
        }
    }
}
