using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Models
{
    /// <summary>Copies map pictures and colours byte for byte from the packs that have them.</summary>
    public static class PictureCopy
    {

        public static readonly PerLoad<Dictionary<string, List<int>>> Holders = new PerLoad<Dictionary<string, List<int>>>(FindHolders);

        private static Dictionary<string, List<int>> FindHolders()
        {
            Dictionary<string, List<int>> found = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (int pack in ArchiveMembers.Ids(DirNames.MapTextures))
            {
                NsbtxWriter.Contents contents = NsbtxWriter.Read(ArchiveMembers.Read(DirNames.MapTextures, pack));
                if (contents == null) continue;
                foreach (string name in contents.Textures)
                {
                    if (!found.TryGetValue(name, out List<int> packs)) found[name] = packs = new List<int>();
                    packs.Add(pack);
                }
            }
            return found;
        }

        public static List<(string picture, string colours)> Lacking(byte[] pack, IEnumerable<(string picture, string colours)> needs)
        {
            NsbtxWriter.Contents contents = pack == null ? null : NsbtxWriter.Read(pack);
            HashSet<string> textures = new HashSet<string>(contents?.Textures ?? new List<string>(), StringComparer.Ordinal);
            return needs.Where(n => !string.IsNullOrEmpty(n.picture))
                .Where(n => !textures.Contains(n.picture) || (!string.IsNullOrEmpty(n.colours) && contents?.Palettes.ContainsKey(n.colours) != true))
                .Distinct().ToList();
        }

        public static DsTexture Take(byte[] pack, string picture, string colours, bool paletteOnly, out string whynot)
        {
            whynot = null;
            Tex0Block block = Tex0Block.ReadBtx0(pack, out string error);
            if (block == null) { whynot = $"{picture} couldn't be read: {error}"; return null; }
            Tex0Block.Texture found = block.Textures.FirstOrDefault(t => t.Name == picture);
            if (found == null) { whynot = $"{picture} isn't in the pack."; return null; }
            if (found.Format == Tex0Block.NoTexture || found.Format == Tex0Block.CompressedFormat) { whynot = $"{picture} uses a texture format that can't be copied."; return null; }
            DsTexture copy = new DsTexture
            {
                Name = picture, Width = found.Width, Height = found.Height, Format = (DsTexture.Kind)found.Format,
                FirstColourIsClear = found.Color0, Copied = (found.Parameters, found.DictionaryData),
                PaletteNames = string.IsNullOrEmpty(colours) ? new List<string>() : new List<string> { colours },
            };
            if (!paletteOnly)
            {
                if (found.DataAt < 0 || found.DataAt + found.DataSize > pack.Length) { whynot = $"{picture} runs past the end of its pack."; return null; }
                copy.Pixels = new byte[found.DataSize];
                Array.Copy(pack, found.DataAt, copy.Pixels, 0, found.DataSize);
            }
            if (Tex0Block.PaletteBytesFor(found.Format) > 0 && !string.IsNullOrEmpty(colours))
            {
                Tex0Block.Palette palette = block.Palettes.FirstOrDefault(p => p.Name == colours);
                if (palette == null) { whynot = $"{colours} isn't in the pack."; return null; }
                int count = Math.Min(palette.Reach, Tex0Block.PaletteBytesFor(found.Format)) / 2;
                if (palette.DataAt < 0 || palette.DataAt + count * 2 > pack.Length) { whynot = $"{colours} runs past the end of its pack."; return null; }
                copy.Colours = Enumerable.Range(0, count).Select(i => (ushort)(pack[palette.DataAt + i * 2] | (pack[palette.DataAt + i * 2 + 1] << 8))).ToArray();
            }
            return copy;
        }

        /// <param name="from">Pack to try first; packs share names with other colours.</param>
        public static NsbtxWriter.Result AddTo(byte[] target, IReadOnlyList<(string picture, string colours)> lacking, List<string> copied,
                                               Func<string, int> from = null)
        {
            NsbtxWriter.Contents had = NsbtxWriter.Read(target);
            List<DsTexture> adding = new List<DsTexture>();
            foreach ((string picture, string colours) in lacking)
            {
                bool paletteOnly = had?.Textures.Contains(picture) == true;
                DsTexture taken = null;
                string whynot = $"No pack has {picture}" + (string.IsNullOrEmpty(colours) ? "." : $" with {colours}.");
                List<int> holders = Holders.Value.TryGetValue(picture, out List<int> packs) ? packs : new List<int>();
                int first = from?.Invoke(picture) ?? -1;
                foreach (int pack in holders.Contains(first) ? holders.Prepend(first).Distinct() : holders)
                {
                    byte[] source = ArchiveMembers.ReadOrNull(DirNames.MapTextures, pack);
                    taken = source == null ? null : Take(source, picture, colours, paletteOnly, out whynot);
                    if (taken != null) break;
                }
                if (taken == null) return new NsbtxWriter.Result { Whynot = whynot };
                adding.Add(taken);
                copied.Add(paletteOnly ? $"{colours} (colours for {picture})" : picture);
            }
            return NsbtxWriter.Extend(target, adding);
        }
    }
}
