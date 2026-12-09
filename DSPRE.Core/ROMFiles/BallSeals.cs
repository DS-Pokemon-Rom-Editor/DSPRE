using System;
using System.Collections.Generic;
using System.IO;
using static DSPRE.RomInfo;

namespace DSPRE.ROMFiles
{
    /// <summary>One Ball Capsule seal as the ROM defines it.</summary>
    public sealed class BallSeal
    {
        public int Id { get; init; }
        public string Name { get; init; }
        /// <summary>Its sticker drawing in the capsule editor's archive.</summary>
        public int Sprite { get; init; }
        /// <summary>Its particle file in the ball particle archive.</summary>
        public int Particle { get; init; }
        /// <summary>Letter seals A to Z, ! and ?, which always wait the same short time before bursting.</summary>
        public bool IsLetter { get; init; }
    }

    /// <summary>
    /// The arm9 seal table, 10-byte rows in Diamond, Pearl and Platinum and 4-byte rows in HeartGold and SoulSilver,
    /// row 0 unused. Found by shape because its address differs per language.
    /// </summary>
    public static class BallSeals
    {
        public const int Count = 80;
        public const int MaxParticleFile = 255;
        private const int FirstLetter = 50, LastLetter = 77;

        /// <summary>Every seal, indexed by id; index 0 is null. Empty when the table is not found.</summary>
        public static IReadOnlyList<BallSeal> Read()
        {
            BallSeal[] seals = new BallSeal[Count + 1];
            byte[] arm9;
            try { arm9 = File.ReadAllBytes(Arm9Path); }
            catch (Exception ex) { AppLogger.WarnOnce("BallSeals.Read", ex); return Array.Empty<BallSeal>(); }

            bool johto = GameFamily == GameFamilies.HGSS;
            int at = FindTable(arm9, johto);
            if (at < 0) return Array.Empty<BallSeal>();

            List<string> names = null;
            try { names = new TextArchive(SealNamesTextNumber).Messages; } catch (Exception ex) { AppLogger.Warn("Ball seal names: " + ex.Message); }

            for (int id = 1; id <= Count; id++)
            {
                int sprite, nameLine, particle;
                bool letter;
                if (johto)
                {
                    int row = at + id * 4;
                    sprite = arm9[row]; nameLine = arm9[row + 1]; particle = arm9[row + 2];
                    letter = id >= FirstLetter && id <= LastLetter;
                }
                else
                {
                    int row = at + id * 10;
                    sprite = BitConverter.ToUInt16(arm9, row); nameLine = arm9[row + 2]; particle = arm9[row + 4];
                    letter = arm9[row + 5] == 1;
                }
                string name = names != null && nameLine < names.Count ? names[nameLine]?.Trim() : null;
                seals[id] = new BallSeal
                {
                    Id = id, Sprite = sprite, Particle = particle, IsLetter = letter,
                    Name = string.IsNullOrEmpty(name) ? $"Seal {id}" : name,
                };
            }
            return seals;
        }

        /// <summary>Points seals at other particle files; each must be 0 to 255.</summary>
        public static void WriteParticles(IReadOnlyDictionary<int, int> particleBySeal)
        {
            byte[] arm9 = File.ReadAllBytes(Arm9Path);
            bool johto = GameFamily == GameFamilies.HGSS;
            int at = FindTable(arm9, johto);
            if (at < 0) throw new InvalidDataException("This ROM's seal table wasn't found.");
            foreach (KeyValuePair<int, int> seal in particleBySeal)
            {
                if (seal.Key < 1 || seal.Key > Count || seal.Value < 0 || seal.Value > MaxParticleFile)
                    throw new ArgumentOutOfRangeException(nameof(particleBySeal), $"Seal {seal.Key} can't use particle file {seal.Value}.");
                int offset = at + seal.Key * (johto ? 4 : 10) + (johto ? 2 : 4);
                arm9[offset] = (byte)seal.Value;
            }
            DSUtils.WriteWholeFile(Arm9Path, arm9);
        }

        /// <summary>Where row 0 of the table starts in arm9, or -1.</summary>
        public static int FindTable(byte[] arm9, bool johto)
        {
            int rowSize = johto ? 4 : 10;
            int firstSprite = johto ? 40 : 185;
            bool[] stickerTaken = new bool[Count];
            for (int at = 0; at + rowSize * (Count + 1) <= arm9.Length; at += johto ? 1 : 2)
            {
                if (SpriteAt(arm9, at, johto) != firstSprite - 1) continue;
                Array.Clear(stickerTaken);
                bool fits = true;
                // Each seal owns one sticker, in any order; DPPt byte 3 is always palette 0x25.
                for (int id = 1; id <= Count && fits; id++)
                {
                    int row = at + id * rowSize;
                    int sticker = SpriteAt(arm9, row, johto) - firstSprite;
                    fits = sticker >= 0 && sticker < Count && !stickerTaken[sticker] && (johto || arm9[row + 3] == 0x25);
                    if (fits) stickerTaken[sticker] = true;
                }
                if (fits) return at;
            }
            return -1;
        }

        private static int SpriteAt(byte[] arm9, int row, bool johto) => johto ? arm9[row] : BitConverter.ToUInt16(arm9, row);
    }
}
