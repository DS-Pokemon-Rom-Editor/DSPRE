using System;
using System.Threading.Tasks;
using DSPRE.Sound;

namespace DSPRE.ROMFiles
{
    /// <summary>The sequence HGSS plays for each footstep sound in a collision byte.</summary>
    public static class FootstepSounds
    {
        private const double Seconds = 2;

        public static bool IsAvailable => RomLocator.Where(RomLocator.Thing.FootstepSoundsPointer) != null;

        public static int[] Sequences()
        {
            RomLocator.Spot spot = RomLocator.Where(RomLocator.Thing.FootstepSoundsPointer);
            if (spot == null) return null;
            ARM9.DecompressIfMarked();
            byte[] arm9 = ARM9.ReadBytes(0);
            if (spot.Offset < 0 || spot.Offset + 4 > arm9.Length) return null;
            long at = BitConverter.ToUInt32(arm9, spot.Offset) - (long)ARM9.Address;
            int count = TilePermissions.FootstepCount;
            if (at < 0 || at + count * 4 > arm9.Length) return null;
            int[] sequences = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (BitConverter.ToUInt16(arm9, (int)at + i * 4 + 2) > 1) return null;
                sequences[i] = BitConverter.ToUInt16(arm9, (int)at + i * 4);
            }
            return sequences;
        }

        /// <summary>Plays the sound once. Returns why it can't, or null.</summary>
        public static string Play(int sound)
        {
            int[] sequences = Sequences();
            if (sequences == null) return "The footstep sounds couldn't be found in this ROM.";
            if (sound < 0 || sound >= sequences.Length) return null;
            int sequence = sequences[sound];
            Task.Run(() =>
            {
                try
                {
                    SdatArchive sdat = SoundArchive.Load();
                    short[] pcm = sdat == null ? null : SseqPlayer.Render(sdat, sequence, AudioOutput.RenderRate, Seconds);
                    if (pcm != null && pcm.Length > 0) AudioOutput.Current.Start(pcm, AudioOutput.RenderRate);
                }
                catch (Exception ex) when (AppLogger.Noted("FootstepSounds.Play", ex)) { }
            });
            return null;
        }
    }
}
