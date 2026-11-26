using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.Data
{
    /// <summary>One seal of a capsule, placed on a small picture of the ball.</summary>
    public sealed class CapsuleSticker
    {
        public Bitmap Sticker { get; init; }
        public double Left { get; init; }
        public double Top { get; init; }
        public string Name { get; init; }
    }

    /// <summary>Trainer capsules shared by the Trainer editor and Ball capsules, reloaded when Ball capsules saves.</summary>
    public static class TrainerCapsuleCatalog
    {
        /// <summary>Raised on the window thread after the capsules were saved.</summary>
        public static event Action Changed;

        private sealed record Catalog(BallCapsule[] Capsules, Dictionary<int, BallSeal> Seals, Dictionary<int, Bitmap> Stickers);
        private static readonly PerLoad<Catalog> Read = new(ReadCatalog);

        public static bool Available => GameFamily != GameFamilies.DP && TrainerCapsules.Available;

        private static Catalog ReadCatalog()
        {
            Catalog empty = new Catalog(Array.Empty<BallCapsule>(), new Dictionary<int, BallSeal>(), new Dictionary<int, Bitmap>());
            if (!Available) return empty;
            try
            {
                DSUtils.TryUnpackNarcs(new List<DirNames> { DirNames.TrainerCapsules, DirNames.SealGraphics }
                    .Where(d => GameDirs.ContainsKey(d)).ToList());
                return new Catalog(TrainerCapsules.ReadAll(), BallSeals.Read().Where(s => s != null).ToDictionary(s => s.Id),
                                   new Dictionary<int, Bitmap>());
            }
            catch (Exception ex) { AppLogger.Error("Trainer capsules couldn't be read: " + ex.Message); return empty; }
        }

        /// <summary>Row 0 is no capsule; row N is capsule N, the number a party entry stores.</summary>
        public static List<string> Names()
        {
            BallCapsule[] capsules = Read.Value.Capsules;
            List<string> names = new List<string> { "None" };
            for (int i = 0; i < capsules.Length; i++)
            {
                int count = capsules[i].Seals.Count(s => s.Seal != 0);
                names.Add(count == 0 ? $"Empty capsule {i + 1}" : $"Capsule {i + 1}, {count} seal{(count == 1 ? "" : "s")}");
            }
            return names;
        }

        private const double Thumb = 64, Scale = Thumb / (2 * BallCapsule.BoardRadius + 32);

        /// <summary>Where each seal of capsule <paramref name="number"/> sits on a 64 by 64 ball, empty for none.</summary>
        public static IReadOnlyList<(BallSeal Seal, double Left, double Top)> Placements(int number)
        {
            Catalog catalog = Read.Value;
            List<(BallSeal, double, double)> placed = new List<(BallSeal, double, double)>();
            if (number < 1 || number > catalog.Capsules.Length) return placed;
            foreach (BallCapsule.Placed s in catalog.Capsules[number - 1].Seals)
            {
                if (s.Seal == 0 || !catalog.Seals.TryGetValue(s.Seal, out BallSeal seal)) continue;
                placed.Add((seal, Thumb / 2 + (s.X - BallCapsule.BoardCentreX - 16) * Scale,
                                  Thumb / 2 + (s.Y - BallCapsule.BoardCentreY - 16) * Scale));
            }
            return placed;
        }

        /// <summary>The seals of capsule <paramref name="number"/> as pictures on the small ball.</summary>
        public static IReadOnlyList<CapsuleSticker> Stickers(int number)
        {
            List<CapsuleSticker> shown = new List<CapsuleSticker>();
            Dictionary<int, Bitmap> stickers = Read.Value.Stickers;
            foreach ((BallSeal seal, double left, double top) in Placements(number))
            {
                if (!stickers.TryGetValue(seal.Id, out Bitmap bitmap))
                {
                    try { bitmap = BallCapsuleGraphics.Sticker(seal); } catch (Exception ex) { AppLogger.WarnOnce("TrainerCapsuleCatalog.Stickers", ex); bitmap = null; }
                    stickers[seal.Id] = bitmap;
                }
                if (bitmap != null) shown.Add(new CapsuleSticker { Sticker = bitmap, Name = seal.Name, Left = left, Top = top });
            }
            return shown;
        }

        public static double StickerSize => 32 * Scale;

        /// <summary>Tells every open editor the capsules on disk changed.</summary>
        public static void Saved()
        {
            Read.Forget();
            Changed?.Invoke();
        }

        /// <summary>Trainers whose Pokemon carry each capsule. Slow, so run it behind the busy overlay.</summary>
        public static Dictionary<int, List<string>> UsedBy()
        {
            Dictionary<int, List<string>> used = new Dictionary<int, List<string>>();
            if (!Available || !GameDirs.ContainsKey(DirNames.TrainerProperties) || !GameDirs.ContainsKey(DirNames.TrainerParty))
                return used;
            string[] names = DSPRE.TrainerNames.GetAll().ToArray();
            ScriptNarc props = new ScriptNarc(DirNames.TrainerProperties), party = new ScriptNarc(DirNames.TrainerParty);
            for (int i = 0; ; i++)
            {
                byte[] p = props.Get(i), q = party.Get(i);
                if (p == null || q == null) break;
                try
                {
                    TrainerFile file = new TrainerFile(new TrainerProperties((ushort)i, new MemoryStream(p)), new MemoryStream(q),
                                                       i < names.Length ? names[i] : "");
                    string who = i < names.Length && !string.IsNullOrWhiteSpace(names[i]) ? names[i] : $"Trainer {i}";
                    for (int m = 0; m < file.Trp.PartyCount; m++)
                    {
                        PartyPokemon mon = file.Party[m];
                        if (mon == null || mon.CheckEmpty() || mon.BallSeals == 0) continue;
                        if (!used.TryGetValue(mon.BallSeals, out List<string> list)) used[mon.BallSeals] = list = new List<string>();
                        if (!list.Contains(who)) list.Add(who);
                    }
                }
                catch (Exception caught) when (AppLogger.Noted("TrainerCapsuleCatalog.UsedBy", caught)) { }   // a trainer that can't be read is left out of the seal users
            }
            return used;
        }
    }
}
