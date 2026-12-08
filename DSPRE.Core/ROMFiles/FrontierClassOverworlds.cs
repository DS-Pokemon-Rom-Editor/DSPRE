using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static DSPRE.RomInfo;

namespace DSPRE.ROMFiles
{
    /// <summary>The overworld the Frontier draws for each trainer class, or Fallback.</summary>
    public sealed class FrontierClassOverworlds
    {
        public sealed class Row
        {
            public ushort TrainerClass { get; set; }
            public ushort Overworld { get; set; }
        }

        public List<Row> Rows { get; } = new List<Row>();
        public ushort Fallback { get; private set; }

        private sealed record Table(string Path, int Offset, int Count);
        private Table _frontier, _tower;
        private List<(ushort Class, ushort Overworld)> _saved = new List<(ushort Class, ushort Overworld)>();

        public static string WhyNot()
        {
            if (RomLocator.WhyNot(RomLocator.Thing.FrontierClassOverworldsPointer, 4) is string why) return why;
            if (RomLocator.Where(RomLocator.Thing.TowerClassOverworldsPointer) != null
                && RomLocator.WhyNot(RomLocator.Thing.TowerClassOverworldsPointer, 4) is string towerWhy) return towerWhy;
            return null;
        }

        public static FrontierClassOverworlds Load()
        {
            if (WhyNot() is string why) throw new InvalidOperationException(why);
            FrontierClassOverworlds table = new FrontierClassOverworlds();
            table._frontier = Locate(RomLocator.Thing.FrontierClassOverworldsPointer, out ushort fallback);
            table.Fallback = fallback;
            try
            {
                if (RomLocator.Where(RomLocator.Thing.TowerClassOverworldsPointer) != null) table._tower = Locate(RomLocator.Thing.TowerClassOverworldsPointer, out _);
            }
            catch (InvalidDataException ex) when (AppLogger.Noted("FrontierClassOverworlds.Load", ex)) { }   // the frontier copy still works
            byte[] data = File.ReadAllBytes(table._frontier.Path);
            for (int i = 0; i < table._frontier.Count; i++)
            {
                (ushort cls, ushort ow) = RowAt(data, table._frontier, i);
                table.Rows.Add(new Row { TrainerClass = cls, Overworld = ow });
                table._saved.Add((cls, ow));
            }
            return table;
        }

        public ushort OverworldOf(int trainerClass) => Rows.FirstOrDefault(r => r.TrainerClass == trainerClass)?.Overworld ?? Fallback;

        public bool HasRow(int trainerClass) => Rows.Any(r => r.TrainerClass == trainerClass);

        public string Save()
        {
            try
            {
                Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
                byte[] Bytes(string path) => files.TryGetValue(path, out byte[] b) ? b : files[path] = File.ReadAllBytes(path);
                byte[] frontier = Bytes(_frontier.Path);
                byte[] tower = _tower == null ? null : Bytes(_tower.Path);
                for (int i = 0; i < Rows.Count; i++)
                {
                    // Leave arm9 rows that already differed from the frontier table
                    if (tower != null && i < _tower.Count && RowAt(tower, _tower, i) == _saved[i]) Put(tower, _tower, i, Rows[i]);
                    Put(frontier, _frontier, i, Rows[i]);
                }
                foreach ((string path, byte[] bytes) in files) DSUtils.WriteWholeFile(path, bytes);
                _saved = Rows.Select(r => (r.TrainerClass, r.Overworld)).ToList();
                return null;
            }
            catch (Exception ex) when (AppLogger.Noted("FrontierClassOverworlds.Save", ex))
            {
                return ex.Message;
            }
        }

        private static (ushort, ushort) RowAt(byte[] data, Table t, int i) =>
            (BitConverter.ToUInt16(data, t.Offset + i * 4), BitConverter.ToUInt16(data, t.Offset + i * 4 + 2));

        private static void Put(byte[] data, Table t, int i, Row row)
        {
            BitConverter.GetBytes(row.TrainerClass).CopyTo(data, t.Offset + i * 4);
            BitConverter.GetBytes(row.Overworld).CopyTo(data, t.Offset + i * 4 + 2);
        }

        private static Table Locate(RomLocator.Thing thing, out ushort fallback)
        {
            RomLocator.Spot spot = RomLocator.Where(thing);
            byte[] code = RomLocator.ReadFile(thing);
            string codePath = RomLocator.PathOf(spot);
            int at = spot.Offset;
            ushort cmp = at >= 10 && at + 4 <= code.Length ? BitConverter.ToUInt16(code, at - 10) : (ushort)0;
            ushort movs = at >= 10 && at + 4 <= code.Length ? BitConverter.ToUInt16(code, at - 6) : (ushort)0;
            // Every retail game has cmp rN, #count and movs r0, #fallback here
            if (!ThumbImm8.Is(cmp, ThumbImm8.Op.Cmp) || !ThumbImm8.Is(movs, ThumbImm8.Op.Movs) || ThumbImm8.Register(movs) != 0)
                throw new InvalidDataException("The class overworld table can't be found. The game's code may have been patched.");
            int count = ThumbImm8.Value(cmp);
            fallback = (ushort)ThumbImm8.Value(movs);
            uint ram = BitConverter.ToUInt32(code, at);
            byte[] synth = SyntheticOverlaySpace.BytesIfAny();
            long arm9Length = new FileInfo(Arm9Path).Length;
            RamAddress.Region own = spot.Overlay >= 0 ? RamAddress.Overlay(spot.Overlay, code.Length) : RamAddress.Arm9(code.Length);
            (int region, int offset) = RamAddress.Find(ram, count * 4, own, RamAddress.Arm9(arm9Length), RamAddress.Synthetic(synth?.Length ?? 0));
            return region switch
            {
                0 => new Table(codePath, offset, count),
                1 when !IsDsRomProject && ARM9.IsStillCompressed() => throw new InvalidDataException("arm9 is still compressed. Convert this project to ds-rom format first."),
                1 => new Table(Arm9Path, offset, count),
                2 => new Table(Filesystem.ExpArmPath, offset, count),
                _ => throw new InvalidDataException($"DSPRE can't reach the class overworld table at 0x{ram:X8}."),
            };
        }
    }
}
