using DSPRE.HgEngine;
using LibNDSFormats.NSBMD;
using LibNDSFormats.NSBTX;
using System;
using System.Collections.Generic;
using System.IO;
using static DSPRE.RomInfo;

namespace DSPRE.ROMFiles
{
    /// <summary>
    /// HGSS walking Pokémon. Each follower model has a row in the overlay 1 object graphics table, whose third
    /// u16 picks the sprite size and shadow, and a 4-byte entry in a/1/4/1: byte 1 keeps it out of maps that
    /// restrict tall followers, byte 2 is its motion (0, 0x10, 0x11 or 0x01 in retail).
    /// </summary>
    public static class HgssFollowers
    {
        /// <summary>SPRITE_FOLLOWER_MON_BULBASAUR; the follower sprites follow one per model.</summary>
        public const int FirstSprite = 428;
        public const int SpeciesCount = 493;

        public const ushort SmallBits = 0x4E27, SmallNoShadowBits = 0x4E26, LargeBits = 0x5208;
        public enum Size { Small, SmallNoShadow, Large, Other }

        public const byte Walks = 0x00, Hovers = 0x10, Flies = 0x11, Unknown01 = 0x01;
        public const string FemaleLabel = "Female";

        public static Size SizeOf(ushort bits) => bits switch
        {
            SmallBits => Size.Small,
            SmallNoShadowBits => Size.SmallNoShadow,
            LargeBits => Size.Large,
            _ => Size.Other,
        };

        public static ushort BitsOf(Size size, ushort other) => size switch
        {
            Size.Small => SmallBits,
            Size.SmallNoShadow => SmallNoShadowBits,
            Size.Large => LargeBits,
            _ => other,
        };

        public class Model
        {
            public int Index;
            public string Label;
            public ushort Bits;
            public bool TooTall;
            public byte Motion;
            public byte[] Param;
            public int TextureWidth, TextureHeight;
        }

        /// <summary>Null when this ROM's follower data can be edited, otherwise why not.</summary>
        public static string WhyNot()
        {
            if (GameFamily != GameFamilies.HGSS) return "Followers exist only in HeartGold and SoulSilver.";
            if (HgEngineProject.IsActive || IsHgEngineBaseProject) return "hg-engine keeps follower data in its source.";
            FollowerTableSites tables = RomLocator.FollowerTables;
            if (tables == null || !File.Exists(Arm9Path)) return "The follower tables weren't found.";
            if (ARM9.IsStillCompressed()) return "The ARM9 is still compressed.";
            if (WhyNotTable(tables.ModelsPointer, SpeciesCount + 1) is string models) return models;
            if (WhyNotTable(tables.FormCountsPointer, SpeciesCount) is string forms) return forms;
            if (WhyNotTable(tables.FemalePointer, SpeciesCount) is string female) return female;
            // A path kept from the last ROM would point at its table.
            SetOWtable();
            if (RowOffset(FirstSprite) < 0) return "Follower sprites are missing from the overworld table.";
            return null;
        }

        private static string WhyNotTable(int pointer, int count)
            => FindTable(pointer, count) is (_, < 0) ? $"DSPRE can't read the follower table at 0x{TableAddress(pointer):X8}." : null;

        private static uint TableAddress(int pointer) => BitConverter.ToUInt32(DSUtils.ReadFromFile(Arm9Path, pointer, 4), 0);

        // A patch can move each table into free ARM9 or synthetic overlay space
        private static (string Path, int Offset) FindTable(int pointer, int count)
        {
            long synthetic = File.Exists(Filesystem.ExpArmPath) ? new FileInfo(Filesystem.ExpArmPath).Length : 0;
            (int region, int offset) = RamAddress.Find(TableAddress(pointer), count * 2,
                RamAddress.Arm9(new FileInfo(Arm9Path).Length), RamAddress.Synthetic(synthetic));
            return (region == 1 ? Filesystem.ExpArmPath : Arm9Path, offset);
        }

        private static ushort[] Lut(int pointer, int index, int count)
        {
            (string path, int offset) = FindTable(pointer, index + count);
            if (offset < 0) return null;
            byte[] bytes = DSUtils.ReadFromFile(path, offset + index * 2, count * 2);
            ushort[] values = new ushort[count];
            for (int i = 0; i < count; i++) values[i] = BitConverter.ToUInt16(bytes, i * 2);
            return values;
        }

        /// <summary>The overworld entry of a species' first follower model, or -1 when it has none.</summary>
        public static int SpriteOf(int species)
        {
            List<(int index, string label)> models = ModelsOf(species);
            return models.Count == 0 ? -1 : FirstSprite + models[0].index;
        }

        /// <summary>The models a species walks as: the base one, then its female or form models.</summary>
        public static List<(int index, string label)> ModelsOf(int species)
        {
            List<(int, string)> list = new List<(int, string)>();
            FollowerTableSites tables = RomLocator.FollowerTables;
            if (tables == null || species < 1 || species > SpeciesCount) return list;
            ushort[] model = Lut(tables.ModelsPointer, species, 1), female = Lut(tables.FemalePointer, species - 1, 1),
                formCount = Lut(tables.FormCountsPointer, species - 1, 1);
            if (model == null || female == null || formCount == null) return list;
            int first = model[0];
            // The form models follow the game's form numbers, so they take the species' form names.
            string[] names = PokemonForms.NamesOf(species);
            string NameOf(int form) => names != null && form < names.Length ? names[form] : form == 0 ? "Normal" : $"Form {form}";
            list.Add((first, NameOf(0)));
            if (female[0] != 0) list.Add((first + 1, FemaleLabel));
            else
                for (int f = 1; f <= formCount[0]; f++)
                    list.Add((first + f, NameOf(f)));
            return list;
        }

        private static long RowOffset(int sprite) =>
            OverworldTableRows.TryLocate((uint)sprite, out _, out long row, out _, out _) ? row : -1;

        private static List<long> RowsUsingModelFile(ushort modelFile)
        {
            List<long> rows = new List<long>();
            using BinaryReader reader = new BinaryReader(File.OpenRead(OWtablePath));
            reader.BaseStream.Position = OWTableOffset;
            while (reader.BaseStream.Position + 6 <= reader.BaseStream.Length)
            {
                long at = reader.BaseStream.Position;
                if (reader.ReadUInt16() == 0xFFFF) break;
                if (reader.ReadUInt16() == modelFile) rows.Add(at);
                reader.BaseStream.Position += 2;
            }
            return rows;
        }

        private static string ParamPath(int model)
        {
            DSUtils.TryUnpackNarcs(new List<DirNames> { DirNames.FollowerParams });
            return Path.Combine(GameDirs[DirNames.FollowerParams].unpackedDir, model.ToString("D4"));
        }

        public static Model Read(int model, string label)
        {
            long row = RowOffset(FirstSprite + model);
            if (row < 0) return null;
            byte[] rowBytes = DSUtils.ReadFromFile(OWtablePath, row, 6);
            string paramPath = ParamPath(model);
            byte[] param = File.Exists(paramPath) ? File.ReadAllBytes(paramPath) : new byte[4];
            if (param.Length < 4) Array.Resize(ref param, 4);

            Model m = new Model
            {
                Index = model, Label = label, Bits = BitConverter.ToUInt16(rowBytes, 4),
                TooTall = param[1] != 0, Motion = param[2], Param = param,
            };
            try
            {
                string art = Filesystem.GetOWSpritePath(BitConverter.ToUInt16(rowBytes, 2));
                if (File.Exists(art))
                {
                    NSBTXLoader.LoadNsbtx(new FileInfo(art), out List<NSBMDTexture> texs, out _);
                    if (texs?.Count > 0) { m.TextureWidth = texs[0].Width; m.TextureHeight = texs[0].Height; }
                }
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is EndOfStreamException) { }   // without the texture the follower keeps its default size
            return m;
        }

        public static void Write(Model m)
        {
            long row = RowOffset(FirstSprite + m.Index);
            if (row < 0) throw new InvalidOperationException($"No overworld row for follower model {m.Index}.");
            DSUtils.WriteToFile(OWtablePath, BitConverter.GetBytes(m.Bits), (uint)(row + 4));
            // The standing sprites used in scenes have their own rows for the same model file.
            ushort modelFile = BitConverter.ToUInt16(DSUtils.ReadFromFile(OWtablePath, row + 2, 2), 0);
            foreach (long other in RowsUsingModelFile(modelFile))
                if (other != row) DSUtils.WriteToFile(OWtablePath, BitConverter.GetBytes(m.Bits), (uint)(other + 4));

            byte[] param = (byte[])m.Param.Clone();
            param[1] = (byte)(m.TooTall ? 1 : 0);
            param[2] = m.Motion;
            DSUtils.TryUnpackNarcs(new List<DirNames> { DirNames.FollowerParams });
            ArchiveMembers.Put(DirNames.FollowerParams, m.Index, param);
            m.Param = param;
        }
    }
}
