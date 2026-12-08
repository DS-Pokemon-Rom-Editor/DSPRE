using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DSPRE.ROMFiles
{
    /// <summary>
    /// Trainer battle messages: a table of (trainer, trigger) rows whose row number is the message id in the trainer
    /// text archive, plus an offset file holding each trainer's first row.
    /// </summary>
    public static class TrainerMessageTable
    {
        public struct Entry { public int MessageId; public uint TrainerId; public ushort TriggerId; }

        private static string TablePath => Path.Combine(RomInfo.GameDirs[RomInfo.DirNames.TrainerTextTable].unpackedDir, "0000");
        private static string OffsetPath => Path.Combine(RomInfo.GameDirs[RomInfo.DirNames.TrainerTextOffset].unpackedDir, "0000");

        public static List<Entry> Read()
        {
            List<Entry> entries = new List<Entry>();
            using DSUtils.EasyReader reader = new DSUtils.EasyReader(TablePath);
            while (reader.BaseStream.Position + 4 <= reader.BaseStream.Length)
            {
                int offset = (int)reader.BaseStream.Position;
                ushort trainerId = reader.ReadUInt16();
                ushort triggerId = reader.ReadUInt16();
                entries.Add(new Entry { MessageId = offset / 4, TrainerId = trainerId, TriggerId = triggerId });
            }
            return entries;
        }

        /// <summary>
        /// Rewrites the table and the offsets, and rebuilds the text archive in the new row order from
        /// <paramref name="messages"/>. The game finds a trainer's first row and reads on while the trainer matches,
        /// so each trainer's rows are kept together; otherwise rows stay in the order given, which is the game's own
        /// order for rows that were read.
        /// </summary>
        public static void Write(IEnumerable<Entry> entries, IReadOnlyList<string> messages)
        {
            List<Entry> sorted = entries.GroupBy(e => e.TrainerId).SelectMany(g => g).ToList();
            Dictionary<uint, ushort> firstRow = new Dictionary<uint, ushort>();
            List<string> text = new List<string>();

            using MemoryStream table = new MemoryStream();
            using (BinaryWriter writer = new BinaryWriter(table, System.Text.Encoding.ASCII, leaveOpen: true))
            {
                foreach (Entry e in sorted)
                {
                    if (!firstRow.ContainsKey(e.TrainerId)) firstRow[e.TrainerId] = (ushort)table.Position;
                    writer.Write((ushort)e.TrainerId);
                    writer.Write(e.TriggerId);
                    text.Add(e.MessageId >= 0 && e.MessageId < messages.Count ? messages[e.MessageId] : "ERROR");
                }
            }
            ArchiveMembers.Put(RomInfo.DirNames.TrainerTextTable, 0, table.ToArray());

            new TextArchive(RomInfo.TrainerMessageTextNumber, text).SaveToExpandedDir(RomInfo.TrainerMessageTextNumber, false);

            // Trainers with no rows get 0, as in the games, so no old offset survives.
            long count = Math.Max(File.Exists(OffsetPath) ? new FileInfo(OffsetPath).Length / 2 : 0, firstRow.Count == 0 ? 0 : firstRow.Keys.Max() + 1);
            byte[] offsets = new byte[count * 2];
            for (uint trainer = 0; trainer < count; trainer++)
                if (firstRow.TryGetValue(trainer, out ushort row)) BitConverter.GetBytes(row).CopyTo(offsets, trainer * 2);
            ArchiveMembers.Put(RomInfo.DirNames.TrainerTextOffset, 0, offsets);
        }
    }
}
