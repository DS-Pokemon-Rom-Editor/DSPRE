using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Models
{
    public static class MapKits
    {

        public static List<EdgeKit> For(GameFamilies family) => family switch
        {
            GameFamilies.HGSS => HeartGold(),
            GameFamilies.DP or GameFamilies.Plat => Sinnoh(),
            _ => new List<EdgeKit>(),
        };

        /// <summary>Kits the loaded maps draw, learned once per load.</summary>
        public static readonly PerLoad<List<EdgeKit>> Learned = new PerLoad<List<EdgeKit>>(LearnAll);

        private static List<EdgeKit> LearnAll()
        {
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            DSUtils.TryUnpackNarcs(new List<DirNames> { DirNames.Maps });
            List<(byte[] model, byte[,] collisions, byte[,] types)> maps = new List<(byte[], byte[,], byte[,])>();
            List<byte[]> files = new List<byte[]>();
            using (PreviewFileGate.Reading())
                foreach (int id in ArchiveMembers.Ids(DirNames.Maps))
                {
                    try { files.Add(ArchiveMembers.Read(DirNames.Maps, id)); }
                    catch (IOException ex) { AppLogger.WarnOnce("MapKits.LearnAll", ex); }
                }
            foreach (byte[] file in files)
            {
                try
                {
                    MapFile map = new MapFile(new MemoryStream(file), GameFamily, false, false);
                    if (map.MapModelData != null) maps.Add((map.MapModelData, map.Collisions, map.Types));
                }
                catch (Exception ex) when (ex is IOException || ex is EndOfStreamException) { AppLogger.WarnOnce("MapKits.LearnAll", ex); }
            }
            long read = clock.ElapsedMilliseconds;
            List<EdgeKit> learned = EdgeKit.LearnAll(For(GameFamily), maps);
            AppLogger.Debug($"Map kits: {learned.Count} learned from {maps.Count} maps, read in {read} ms, learned in {clock.ElapsedMilliseconds - read} ms");
            return learned;
        }

        private static List<EdgeKit> Sinnoh()
        {
            byte T(string key) => TilePermissions.ValueOf(key, GameFamilies.Plat) ?? throw new KeyNotFoundException(key);
            return new List<EdgeKit>
        {
            new EdgeKit("Path", new[] { "nsand" }, new[] { "nsandp" }) { Types = new[] { T("ground") } },
            new EdgeKit("Light path", new[] { "lgreen" }, new[] { "lgreenp" }) { Types = new[] { T("ground") } },
            new EdgeKit("Pond", new[] { "lake", "puddle_b" }, new[] { "lakep.1", "seaside3" }) { Types = new[] { T("pond_water") } },
            new EdgeKit("Sea", new[] { "sea" }, new[] { "seaside3", "seaside3_2" }) { Types = new[] { T("sea_water") } },
            new EdgeKit("Tall grass", new[] { "nectgr" }, new string[0]) { Types = new[] { T("tall_grass") } },
            new EdgeKit("Very tall grass", new[] { "l_grass_m" }, new[] { "l_grass_u" }) { Types = new[] { T("very_tall_grass") } },
            new EdgeKit("Flowers", new[] { "nhana", "shana", "rhana" }, new string[0]),
            new EdgeKit("Raise ground", new string[0], new[] { "criffp", "criffp2", "criffp3" }) { Raises = MapTileset.TileWidth },
            new EdgeKit("Stairs", new string[0], new[] { "newstep" }) { Raises = MapTileset.TileWidth, Walkable = true },
            Ledge("Ledge, jump down", T("jump_down"), "allpeak"),
            Ledge("Ledge, jump up", T("jump_up"), "allpeak"),
            Ledge("Ledge, jump left", T("jump_left"), "allpeak"),
            Ledge("Ledge, jump right", T("jump_right"), "allpeak"),
        };
        }

        private static List<EdgeKit> HeartGold()
        {
            byte T(string key) => TilePermissions.ValueOf(key, GameFamilies.HGSS) ?? throw new KeyNotFoundException(key);
            return new List<EdgeKit>
        {
            new EdgeKit("Path", new[] { "road01" }, new[] { "road01_r", "road01_sub" }) { Types = new[] { T("ground") } },
            new EdgeKit("Dirt path", new[] { "droad01" }, new[] { "droad01_r", "droad01_r2", "droad01_sub", "droad01_sub2" }) { Types = new[] { T("ground") } },
            new EdgeKit("Pond", new[] { "pond_on", "pond_un" }, new[] { "pond_edge", "pond_line" }) { Types = new[] { T("pond_water") } },
            new EdgeKit("River", new[] { "river" }, new[] { "river_r", "pond_line" }) { Types = new[] { T("sea_water") } },
            new EdgeKit("Sea", new[] { "sea_on", "sea_un" }, new[] { "sea_line02", "pond_line" }) { Types = new[] { T("sea_water") } },
            new EdgeKit("Tall grass", new[] { "egrass", "grass01gs" }, new[] { "egrass_ro", "egrass_v", "egrass_u", "egrass_ri" }) { Types = new[] { T("tall_grass") } },
            new EdgeKit("Very tall grass", new[] { "l_grass", "grass01gs" }, new string[0]) { Types = new[] { T("very_tall_grass") } },
            new EdgeKit("Flowers", new[] { "flower01", "flower02", "flower03" }, new string[0]) { Under = new[] { "grass01gs", "grass01_a" } },
            new EdgeKit("Raise ground", new string[0], new[] { "wall01_d", "wall01_g" }) { Raises = MapTileset.TileWidth },
            new EdgeKit("Stairs", new string[0], new[] { "slope" }) { Raises = MapTileset.TileWidth, Walkable = true },
            Ledge("Ledge, jump down", T("jump_down"), "allpeak_pgs", "allpeakgs"),
            Ledge("Ledge, jump up", T("jump_up"), "allpeak_pgs", "allpeakgs"),
            Ledge("Ledge, jump left", T("jump_left"), "allpeak_pgs", "allpeakgs"),
            Ledge("Ledge, jump right", T("jump_right"), "allpeak_pgs", "allpeakgs"),
        };
        }

        private static EdgeKit Ledge(string name, byte type, params string[] pictures)
            => new EdgeKit(name, new string[0], pictures) { Types = new[] { type } };
    }
}
