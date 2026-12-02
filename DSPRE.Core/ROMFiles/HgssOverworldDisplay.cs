using System;
using System.Collections.Generic;
using System.IO;
using static DSPRE.RomInfo;

namespace DSPRE.ROMFiles
{
    /// <summary>HGSS overworld properties: effects, behaviour and drawing, 5/5/6 bits.</summary>
    public sealed class HgssOverworldDisplay
    {
        // Measured on every HGSS dump; the game stores no counts.
        public const int EffectsCount = 10, BehaviourCount = 20, DrawingCount = 24;
        public const int NoDrawing = 63;

        public readonly record struct Effects(int Raw)
        {
            public int Shadow => (Raw >> 4) & 7;
            public int Prints => (Raw >> 7) & 0xF;
            public bool Reflects => ((Raw >> 11) & 3) != 0;
        }

        public readonly record struct Sequence(int Start, int End, bool Loops);

        public sealed record Drawing(int ModelMember, int FrameMapMember, IReadOnlyList<Sequence> Sequences);

        /// <summary>Which texture (by name order) shows from each start time.</summary>
        public sealed record FrameMap(IReadOnlyList<int> Starts, IReadOnlyList<int> Textures)
        {
            public int TextureAt(int time)
            {
                int texture = Textures.Count > 0 ? Textures[0] : 0;
                for (int i = 0; i < Starts.Count && Starts[i] <= time; i++) texture = Textures[i];
                return texture;
            }
        }

        public IReadOnlyList<Effects> EffectPresets { get; }
        public IReadOnlyList<Drawing> Drawings { get; }

        private HgssOverworldDisplay(IReadOnlyList<Effects> effects, IReadOnlyList<Drawing> drawings)
        {
            EffectPresets = effects;
            Drawings = drawings;
        }

        public static int EffectsOf(int properties) => properties & 0x1F;
        public static int BehaviourOf(int properties) => (properties >> 5) & 0x1F;
        public static int DrawingOf(int properties) => (properties >> 10) & 0x3F;
        public static int Pack(int effects, int behaviour, int drawing) =>
            (effects & 0x1F) | (behaviour & 0x1F) << 5 | (drawing & 0x3F) << 10;

        public static HgssOverworldDisplay Read(out string error)
        {
            error = null;
            if (RomInfo.GameFamily != RomInfo.GameFamilies.HGSS) { error = "Only HeartGold and SoulSilver"; return null; }
            try
            {
                byte[] ov = RomLocator.ReadFile(RomLocator.Thing.OverworldEffectsPointer);
                byte[] synth = File.Exists(Filesystem.ExpArmPath) ? File.ReadAllBytes(Filesystem.ExpArmPath) : Array.Empty<byte>();
                (byte[] effectData, int effectsAt) = Pointed(ov, synth, RomLocator.Thing.OverworldEffectsPointer, EffectsCount * 2);
                Effects[] effects = new Effects[EffectsCount];
                for (int i = 0; i < EffectsCount; i++)
                {
                    int raw = BitConverter.ToUInt16(effectData, effectsAt + 2 * i);
                    if (raw >> 13 != 0) throw new InvalidDataException($"Effects preset {i} has bits the game never sets.");
                    effects[i] = new Effects(raw);
                }

                Dictionary<int, int> models = SelectionMap(ov, synth, RomLocator.Thing.OverworldModelMapPointer);
                Dictionary<int, int> frameMaps = SelectionMap(ov, synth, RomLocator.Thing.OverworldFrameMapPointer);
                (byte[] drawData, int drawAt) = Pointed(ov, synth, RomLocator.Thing.OverworldDrawingPointer, DrawingCount * 8);
                Drawing[] drawings = new Drawing[DrawingCount];
                for (int i = 0; i < DrawingCount; i++)
                {
                    int row = drawAt + 8 * i;
                    if (BitConverter.ToUInt16(drawData, row) != 0) throw new InvalidDataException($"Drawing setup {i} doesn't start with zero.");
                    drawings[i] = new Drawing(models.GetValueOrDefault(drawData[row + 2], -1), frameMaps.GetValueOrDefault(drawData[row + 3], -1),
                        Sequences(ov, synth, BitConverter.ToUInt32(drawData, row + 4), i));
                }
                return new HgssOverworldDisplay(effects, drawings);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is InvalidOperationException || ex is ArgumentException)
            {
                AppLogger.WarnOnce("HgssOverworldDisplay.Read", ex);
                error = ex.Message;
                return null;
            }
        }

        /// <summary>u32 count, then count u16 start times, u8 textures and u8 palettes.</summary>
        public static FrameMap ReadFrameMap(int member)
        {
            byte[] data = ArchiveMembers.Read(DirNames.OWSprites, member);
            if (data.Length < 4) throw new InvalidDataException($"Frame map {member} is empty.");
            uint count = BitConverter.ToUInt32(data, 0);
            if (count == 0 || 4 + 4L * count > data.Length) throw new InvalidDataException($"Frame map {member} is shorter than its count.");
            int[] starts = new int[count], textures = new int[count];
            for (int i = 0; i < count; i++)
            {
                starts[i] = BitConverter.ToUInt16(data, 4 + 2 * i);
                textures[i] = data[4 + 2 * (int)count + i];
            }
            return new FrameMap(starts, textures);
        }

        private static IReadOnlyList<Sequence> Sequences(byte[] ov, byte[] synth, uint ram, int setup)
        {
            const int maxSequences = 32, recordSize = 12, endMode = 2;
            List<Sequence> list = new List<Sequence>();
            (byte[] data, int at) = Resolve(ov, synth, ram, recordSize, $"drawing setup {setup}'s animations");
            for (int p = at; p + recordSize <= data.Length && list.Count < maxSequences; p += recordSize)
            {
                uint mode = BitConverter.ToUInt32(data, p + 8);
                if (mode == endMode) return list;
                if (mode > endMode) throw new InvalidDataException($"Drawing setup {setup} has an animation of unknown mode {mode}.");
                list.Add(new Sequence(BitConverter.ToInt32(data, p), BitConverter.ToInt32(data, p + 4), mode == 0));
            }
            throw new InvalidDataException($"Drawing setup {setup}'s animation list has no end.");
        }

        // (selection, member) u16 pairs ending at selection 0xFF.
        private static Dictionary<int, int> SelectionMap(byte[] ov, byte[] synth, RomLocator.Thing pointer)
        {
            const int maxPairs = 64, end = 0xFF;
            (byte[] data, int at) = Pointed(ov, synth, pointer, 4);
            Dictionary<int, int> map = new Dictionary<int, int>();
            for (int p = at; p + 4 <= data.Length && map.Count < maxPairs; p += 4)
            {
                int selection = BitConverter.ToUInt16(data, p);
                if (selection == end) return map;
                map[selection] = BitConverter.ToUInt16(data, p + 2);
            }
            throw new InvalidDataException("An overworld model or frame map list has no end.");
        }

        private static (byte[] Data, int At) Pointed(byte[] ov, byte[] synth, RomLocator.Thing pointer, int length)
        {
            RomLocator.Spot spot = RomLocator.Where(pointer) ?? throw new InvalidOperationException("This ROM isn't a measured HGSS dump.");
            if (spot.Offset + 4 > ov.Length) throw new InvalidDataException("Overlay 1 is too short for the overworld tables.");
            return Resolve(ov, synth, BitConverter.ToUInt32(ov, spot.Offset), length, pointer switch
            {
                RomLocator.Thing.OverworldEffectsPointer => "overworld effects presets",
                RomLocator.Thing.OverworldDrawingPointer => "drawing setups",
                RomLocator.Thing.OverworldModelMapPointer => "model map",
                _ => "frame map",
            });
        }

        private static (byte[] Data, int At) Resolve(byte[] ov, byte[] synth, uint ram, int length, string what)
        {
            (int region, int offset) = RamAddress.Find(ram, length, RamAddress.Overlay(1, ov.Length), RamAddress.Synthetic(synth.Length));
            return region switch
            {
                0 => (ov, offset),
                1 => (synth, offset),
                _ => throw new InvalidDataException($"DSPRE can't find the {what} at 0x{ram:X8}."),
            };
        }
    }
}
