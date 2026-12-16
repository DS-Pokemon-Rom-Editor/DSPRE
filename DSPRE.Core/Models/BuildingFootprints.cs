using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Models
{
    public static class BuildingFootprints
    {
        // One Keep setting per tile, first match wins: exit, warp event, building.
        public static Func<int, int, bool> KeptPermissions(MapFile map, int areaId, ISet<(int x, int z)> warps, bool turned, DirNames? models = null,
                                                           byte[] modelBefore = null)
        {
            DspreSettings settings = SettingsManager.Settings;
            byte[] judged = modelBefore ?? map.MapModelData;
            MapPaint paint = settings.KeepBuildingWalls && judged != null ? MapPaint.Read(judged, out _) : null;
            // A tree or wall of the map model under a building's outline is the map's, not the building's.
            HashSet<(int x, int z)> under = settings.KeepBuildingWalls
                ? Tiles(map, areaId, turned, models).Where(t => TilePermissions.IsBlocked(map.Collisions[t.z, t.x])
                    && (paint == null || !paint.Take(t.x, t.z).Pieces.Any(Stands))).ToHashSet() : null;
            bool? Exit(int x, int z) => TilePermissions.ExitOf(map.Types[z, x], GameFamily) switch
            {
                TilePermissions.TileExit.Door => settings.KeepDoorTiles,
                TilePermissions.TileExit.Warp => settings.KeepWarpTiles,
                TilePermissions.TileExit.FloorChange => settings.KeepFloorChanges,
                _ => null,
            };
            HashSet<(int x, int z)> faced = new HashSet<(int x, int z)>();
            for (int z = 0; z < MapFile.MapSize; z++)
                for (int x = 0; x < MapFile.MapSize; x++)
                    if (Exit(x, z) == true && TilePermissions.ExitFacing(map.Types[z, x], GameFamily) is (int dx, int dz) && MapFile.OnMap(x + dx, z + dz))
                        faced.Add((x + dx, z + dz));
            return (x, z) => Exit(x, z) ?? (faced.Contains((x, z))
                || (warps != null && warps.Contains((x, z)) ? settings.KeepWarpEvents : under != null && under.Contains((x, z))));
        }

        private static readonly PerLoad<Dictionary<(string dir, uint id), (float x0, float x1, float z0, float z1, float y0, float y1)?>> Extents =
            new PerLoad<Dictionary<(string dir, uint id), (float x0, float x1, float z0, float z1, float y0, float y1)?>>(() => new());

        private static Dictionary<(string dir, uint id), (float x0, float x1, float z0, float z1, float y0, float y1)?> ModelExtent => Extents.Value;

        private static string ModelsDir(int areaId, DirNames? staged)
        {
            DirNames models = DirNames.ExteriorBuildingModels;
            if (GameFamily == GameFamilies.HGSS && staged is DirNames set) models = set;
            else if (GameFamily == GameFamilies.HGSS && areaId >= 0)
                try { models = new AreaData((byte)areaId).BuildingModels; } catch (Exception caught) when (AppLogger.Noted("BuildingFootprints.ModelsDir", caught)) { }
            if (models == DirNames.InteriorBuildingModels) DSUtils.TryUnpackNarcs(new List<DirNames> { DirNames.InteriorBuildingModels });
            return GameDirs[models].unpackedDir;
        }

        public static List<(int index, double x0, double z0, double x1, double z1)> Of(MapFile map, int areaId, bool turned, DirNames? models = null)
        {
            List<(int, double, double, double, double)> found = new List<(int, double, double, double, double)>();
            if (map?.Buildings == null) return found;
            string dir;
            try { dir = ModelsDir(areaId, models); } catch (Exception ex) { AppLogger.WarnOnce("BuildingFootprints.Of", ex); return found; }
            int n = MapFile.MapSize;
            for (int number = 0; number < map.Buildings.Count; number++)
            {
                Building b = map.Buildings[number];
                if (Extent(dir, b.ModelID) is not (float ex0, float ex1, float ez0, float ez1, float ey0, float ey1)) continue;
                double sx = Math.Max(1u, b.Width) / 16.0, sz = Math.Max(1u, b.Length) / 16.0, sy = Math.Max(1u, b.Height) / 16.0;
                double a0 = ex0 * sx / 16, a1 = ex1 * sx / 16, c0 = ez0 * sz / 16, c1 = ez1 * sz / 16;
                // Map-wide scenery (HGSS wind, lake surfaces, sky domes) isn't a footprint.
                double across = a1 - a0, down = c1 - c0, tall = (ey1 - ey0) * sy / 16;
                if ((tall < 1 && across >= n / 2 && down >= n / 2) || across > n + 1 || down > n + 1) continue;
                int quarter = turned ? (int)Math.Round(Building.U16ToDeg(b.YRotation) / 90.0) & 3 : 0;
                if (quarter == 1) (a0, a1, c0, c1) = (c0, c1, -a1, -a0);
                if (quarter == 2) (a0, a1, c0, c1) = (-a1, -a0, -c1, -c0);
                if (quarter == 3) (a0, a1, c0, c1) = (-c1, -c0, a0, a1);
                double cx = n / 2 + b.XPosition + b.XFraction / 65536.0, cz = n / 2 + b.ZPosition + b.ZFraction / 65536.0;
                found.Add((number, cx + a0, cz + c0, cx + a1, cz + c1));
            }
            return found;
        }

        private static (float x0, float x1, float z0, float z1, float y0, float y1)? Extent(string dir, uint modelId)
        {
            if (ModelExtent.TryGetValue((dir, modelId), out (float x0, float x1, float z0, float z1, float y0, float y1)? extent)) return extent;
            try
            {
                byte[] model = ArchiveMembers.ReadOrNull(Path.Combine(dir, modelId.ToString("D4")));
                MapMesh mesh = model != null ? MapMesh.Read(model, out _) : null;
                if (mesh != null && mesh.Vertices.Count > 0)
                {
                    float s = mesh.ModelScale == 0f ? 1f : mesh.ModelScale;
                    extent = (mesh.Vertices.Min(v => v.X) * s, mesh.Vertices.Max(v => v.X) * s, mesh.Vertices.Min(v => v.Z) * s,
                              mesh.Vertices.Max(v => v.Z) * s, mesh.Vertices.Min(v => v.Y) * s, mesh.Vertices.Max(v => v.Y) * s);
                }
            }
            catch (Exception caught) when (AppLogger.Noted("BuildingFootprints.Extent", caught)) { }
            ModelExtent[(dir, modelId)] = extent;
            return extent;
        }

        public static HashSet<(int x, int z)> Tiles(MapFile map, int areaId, bool turned, DirNames? models = null)
        {
            HashSet<(int x, int z)> tiles = new HashSet<(int x, int z)>();
            int n = MapFile.MapSize;
            foreach ((int _, double x0, double z0, double x1, double z1) in Of(map, areaId, turned, models))
                for (int z = Math.Max(0, (int)Math.Floor(z0)); z <= Math.Min(n - 1, (int)Math.Floor(z1)); z++)
                    for (int x = Math.Max(0, (int)Math.Floor(x0)); x <= Math.Min(n - 1, (int)Math.Floor(x1)); x++)
                        if (x + 0.5 >= x0 && x + 0.5 <= x1 && z + 0.5 >= z0 && z + 0.5 <= z1) tiles.Add((x, z));
            return tiles;
        }

        public static List<int> AttachedTo(List<(int index, double x0, double z0, double x1, double z1)> all, int index)
        {
            List<int> attached = new List<int>();
            if (!all.Any(r => r.index == index)) return attached;
            (int _, double hx0, double hz0, double hx1, double hz1) = all.First(r => r.index == index);
            foreach ((int other, double x0, double z0, double x1, double z1) in all)
                if (other != index && x0 >= hx0 - 0.75 && x1 <= hx1 + 0.75 && z0 >= hz0 - 0.75 && z1 <= hz1 + 0.75
                    && (x1 - x0) * (z1 - z0) * 2 < (hx1 - hx0) * (hz1 - hz0))
                    attached.Add(other);
            return attached;
        }

        public static bool CrossesSeam((double x0, double z0, double x1, double z1) was, int dx, int dz)
            => Math.Min(was.x0, was.x0 + dx) < 0 || Math.Min(was.z0, was.z0 + dz) < 0
               || Math.Max(was.x1, was.x1 + dx) > MapFile.MapSize || Math.Max(was.z1, was.z1 + dz) > MapFile.MapSize;

        public static int MovePermissions(MapFile map, (double x0, double z0, double x1, double z1) was, int dx, int dz)
        {
            if (map?.Collisions == null || map.Types == null) return 0;
            int n = MapFile.MapSize;
            bool Within(int x, int z, double reach)
                => x + 0.5 >= was.x0 - reach && x + 0.5 <= was.x1 + reach && z + 0.5 >= was.z0 - reach && z + 0.5 <= was.z1 + reach;
            bool roofHidesRowBehind = was.z1 - was.z0 >= 2;
            bool Near(int x, int z) => Within(x, z, 1.2) || roofHidesRowBehind && z + 0.5 < was.z0 && Within(x, z + 1, 1.2);
            // HGSS footstep sounds belong to the ground, so they neither join nor move.
            bool sounds = TilePermissions.HasFootsteps(GameFamily);
            byte Walls(byte collision) => sounds ? (byte)(collision & TilePermissions.BlockedBit) : collision;
            // Blocked tiles nearby join in, unless the map model has a tree or wall over half of one.
            MapPaint paint = map.MapModelData == null ? null : MapPaint.Read(map.MapModelData, out _);
            bool Bare(int x, int z) => paint == null || !paint.Take(x, z).Pieces.Any(Stands);
            bool Blocked(int x, int z) => Walls(map.Collisions[z, x]) != 0 && Bare(x, z);
            HashSet<(int x, int z)> taken = new HashSet<(int x, int z)>();
            Queue<(int x, int z)> queue = new Queue<(int x, int z)>();
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    if (Within(x, z, 0) && (Blocked(x, z) || map.Types[z, x] != 0 && Bare(x, z)) && taken.Add((x, z))) queue.Enqueue((x, z));
            HashSet<(int x, int z)> seeds = new HashSet<(int x, int z)>(taken), scenery = new HashSet<(int x, int z)>();
            while (queue.Count > 0)
            {
                (int qx, int qz) = queue.Dequeue();
                foreach ((int ox, int oz) in Sides)
                {
                    int x = qx + ox, z = qz + oz;
                    if (x < 0 || z < 0 || x >= n || z >= n || !Near(x, z) || !Blocked(x, z) || taken.Contains((x, z))) continue;
                    if (scenery.Contains((x, z)) || CarriesOn(x, z, seeds, scenery, Blocked, Near)) continue;
                    taken.Add((x, z));
                    queue.Enqueue((x, z));
                }
            }
            List<(int x, int z, byte walk, byte type)> carried = taken.Select(q => (q.x, q.z, walk: Walls(map.Collisions[q.z, q.x]), type: map.Types[q.z, q.x])).ToList();
            foreach ((int x, int z, byte walk, byte _) in carried) { map.Collisions[z, x] ^= walk; map.Types[z, x] = 0; }
            int moved = 0;
            foreach ((int x, int z, byte walk, byte type) in carried)
            {
                int tx = x + dx, tz = z + dz;
                if (tx < 0 || tz < 0 || tx >= n || tz >= n) continue;
                map.Collisions[tz, tx] = sounds ? (byte)((map.Collisions[tz, tx] & TilePermissions.FootstepMask) | walk) : walk;
                map.Types[tz, tx] = type;
                moved++;
            }
            return moved;
        }

        private static bool Stands(MapPaint.Brush.Piece p)
            => !p.IsFlat() && p.Corners.Max(c => c.x) - p.Corners.Min(c => c.x) >= MapTileset.TileWidth / 2
                && p.Corners.Max(c => c.z) - p.Corners.Min(c => c.z) >= MapTileset.TileWidth / 2;

        private static readonly (int x, int z)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        // A blocked run that carries on past the reach, like a wall strip, stays put.
        private static bool CarriesOn(int sx, int sz, HashSet<(int x, int z)> seeds, HashSet<(int x, int z)> scenery,
                                      Func<int, int, bool> used, Func<int, int, bool> near)
        {
            int n = MapFile.MapSize;
            HashSet<(int x, int z)> run = new HashSet<(int x, int z)> { (sx, sz) };
            Queue<(int x, int z)> queue = new Queue<(int x, int z)>(run);
            bool beyond = false;
            while (queue.Count > 0)
            {
                (int qx, int qz) = queue.Dequeue();
                if (!near(qx, qz)) beyond = true;
                foreach ((int ox, int oz) in Sides)
                {
                    int x = qx + ox, z = qz + oz;
                    if (x < 0 || z < 0 || x >= n || z >= n || seeds.Contains((x, z)) || !used(x, z) || !run.Add((x, z))) continue;
                    queue.Enqueue((x, z));
                }
            }
            if (beyond) scenery.UnionWith(run);
            return beyond;
        }
    }
}
