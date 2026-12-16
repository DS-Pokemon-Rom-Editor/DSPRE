using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.ROMFiles;

namespace DSPRE.Models
{
    /// <summary>NSBTX writer.</summary>
    public static class NsbtxWriter
    {
        public const int MostPictures = 255;

        public sealed class Result
        {
            public byte[] Bytes;
            public string Whynot;
            public int Pictures;
            public List<string> Notes = new List<string>();
            // Names Extend skipped because the pack already has a texture by that name.
            public HashSet<string> AlreadyThere = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public string Summary => Whynot
                ?? $"{Pictures} picture{(Pictures == 1 ? "" : "s")}, {Bytes.Length:n0} bytes.";
        }

        /// <summary>What a pack holds: its texture names, each palette's colours, and the bytes both take in video memory.</summary>
        public sealed class Contents
        {
            public List<string> Textures = new List<string>();
            public Dictionary<string, byte[]> Palettes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public int TextureBytes, PaletteBytes;
        }

        public static Contents Read(byte[] nsbtx)
        {
            Tex0Block block = nsbtx == null ? null : Tex0Block.ReadBtx0(nsbtx, out _);
            if (block == null) return null;
            Contents c = new Contents { TextureBytes = block.TextureDataSize + block.CompressedDataSize * 3 / 2, PaletteBytes = block.PaletteDataSize };
            c.Textures.AddRange(block.Textures.Select(t => t.Name));
            foreach (Tex0Block.Palette p in block.Palettes) c.Palettes[p.Name] = nsbtx.AsSpan(p.DataAt, p.DataSize).ToArray();
            return c;
        }

        /// <summary>Adds pictures to an existing pack, keeping every texture and palette it had byte for byte.</summary>
        public static Result Extend(byte[] nsbtx, IReadOnlyList<DsTexture> more) => Extend(nsbtx, more, null);

        /// <param name="replace">Names whose texture and palettes the new ones take the place of; the old bytes stay unreferenced.</param>
        public static Result Extend(byte[] nsbtx, IReadOnlyList<DsTexture> more, ISet<string> replace)
        {
            Result r = new Result();
            try
            {
                Tex0Block block = Tex0Block.ReadBtx0(nsbtx, out _);
                if (block == null) { r.Whynot = "Not a texture pack."; return r; }
                byte[] Slice(int from, int length) => nsbtx.AsSpan(from, length).ToArray();

                List<(string name, byte[] entry)> texDict = block.Textures.Select(t => (t.Name, Entry(
                    (ushort)(t.RelativeOffset >> 3), t.Parameters, t.DictionaryData))).ToList();
                List<(string name, byte[] entry)> palDict = block.Palettes.Select(p => (p.Name, Entry((ushort)(p.RelativeOffset >> 3), p.Flags))).ToList();
                byte[] texData = Slice(block.TextureDataAt, block.TextureDataSize);
                byte[] packedData = Slice(block.CompressedDataAt, block.CompressedDataSize);
                byte[] packedIndex = Slice(block.CompressedIndexAt, block.CompressedDataSize / 2);
                byte[] palData = Slice(block.PaletteDataAt, block.PaletteDataSize);

                replace ??= new HashSet<string>();
                HashSet<string> had = new HashSet<string>(texDict.Select(t => t.name), StringComparer.OrdinalIgnoreCase);
                List<DsTexture> adding = more.Where(t => t.Pixels == null || !had.Contains(t.Name) || replace.Contains(t.Name)).ToList();
                r.AlreadyThere.UnionWith(more.Where(t => t.Pixels != null && had.Contains(t.Name) && !replace.Contains(t.Name)).Select(t => t.Name));
                texDict = texDict.Where(t => !adding.Any(a => a.Pixels != null && string.Equals(a.Name, t.name, StringComparison.OrdinalIgnoreCase))).ToList();
                HashSet<string> replacedPalettes = new HashSet<string>(adding.Where(t => replace.Contains(t.Name))
                    .SelectMany(t => t.PaletteNames != null && t.PaletteNames.Count > 0 ? t.PaletteNames : new List<string> { t.Name }));
                palDict = palDict.Where(p => !replacedPalettes.Contains(p.name)).ToList();
                if (texDict.Count + adding.Count(t => t.Pixels != null) > MostPictures)
                { r.Whynot = $"{texDict.Count + adding.Count(t => t.Pixels != null)} textures, but a texture pack holds {MostPictures}."; return r; }

                List<string> texNames = texDict.Select(t => t.name).ToList();
                List<byte[]> texEntries = texDict.Select(t => t.entry).ToList();
                List<string> palNames = palDict.Select(p => p.name).ToList();
                List<byte[]> palEntries = palDict.Select(p => p.entry).ToList();
                List<byte> newTex = new List<byte>(texData);
                List<byte> newPal = new List<byte>(palData);
                foreach (DsTexture t in adding) Append(t, texNames, texEntries, newTex, palNames, palEntries, newPal, r);
                while (newTex.Count % 8 != 0) newTex.Add(0);
                while (newPal.Count % 8 != 0) newPal.Add(0);
                if (newTex.Count >> 3 > 0xFFFF || newPal.Count >> 3 > 0xFFFF)
                { r.Whynot = "The texture pack would be too large."; return r; }

                byte[] td = NitroDictionary.Write(texNames, texEntries);
                byte[] pd = NitroDictionary.Write(palNames, palEntries);
                int header = 0x3C;
                int Align8(int v) => (v + 7) & ~7;
                int texAt = Align8(header + td.Length + pd.Length);
                int packedAt = Align8(texAt + newTex.Count);
                int indexAt = Align8(packedAt + packedData.Length);
                int palAt = Align8(indexAt + packedIndex.Length);
                int size = (palAt + newPal.Count + 3) & ~3;

                byte[] o = new byte[size];
                void P16(int at, int v) { o[at] = (byte)v; o[at + 1] = (byte)(v >> 8); }
                void P32(int at, int v) => BitConverter.GetBytes(v).CopyTo(o, at);
                o[0] = (byte)'T'; o[1] = (byte)'E'; o[2] = (byte)'X'; o[3] = (byte)'0';
                P32(4, size);
                P16(0x0C, newTex.Count >> 3); P16(0x0E, header); P32(0x14, texAt);
                P16(0x1C, packedData.Length >> 3); P32(0x24, packedAt); P32(0x28, indexAt);
                P16(0x30, newPal.Count >> 3); P32(0x34, header + td.Length); P32(0x38, palAt);
                td.CopyTo(o, header); pd.CopyTo(o, header + td.Length);
                newTex.ToArray().CopyTo(o, texAt);
                packedData.CopyTo(o, packedAt); packedIndex.CopyTo(o, indexAt);
                newPal.ToArray().CopyTo(o, palAt);

                r.Bytes = NsbmdWriter.Envelope(new[] { o }, "BTX0", version: 1);
                r.Pictures = texNames.Count;
            }
            catch (Exception ex) when (AppLogger.Noted("NsbtxWriter.Extend", ex)) { r.Whynot = "The texture pack couldn't be built: " + ex.Message; }
            return r;
        }

        private static byte[] Entry(ushort offset, ushort high, uint? second = null)
        {
            byte[] e = new byte[second == null ? 4 : 8];
            BitConverter.GetBytes(offset).CopyTo(e, 0);
            BitConverter.GetBytes(high).CopyTo(e, 2);
            if (second is uint more) BitConverter.GetBytes(more).CopyTo(e, 4);
            return e;
        }

        private static void Append(DsTexture t, List<string> texNames, List<byte[]> texEntries, List<byte> newTex,
                                   List<string> palNames, List<byte[]> palEntries, List<byte> newPal, Result r)
        {
            while (newTex.Count % 8 != 0) newTex.Add(0);
            if (t.Pixels != null)
            {
                byte[] e = new byte[8];
                BitConverter.GetBytes(t.ImageParam(newTex.Count)).CopyTo(e, 0);
                BitConverter.GetBytes(t.Copied is (ushort _, uint second) ? second : (uint)((t.Width & 0x7FF) | ((t.Height & 0x7FF) << 11))).CopyTo(e, 4);
                texNames.Add(t.Name); texEntries.Add(e);
                newTex.AddRange(t.Pixels);
            }

            r.Notes.AddRange(t.Notes);
            if (t.Colours == null || t.Colours.Length == 0) return;
            List<string> called = t.PaletteNames != null && t.PaletteNames.Count > 0 ? t.PaletteNames : new List<string> { t.Name };
            List<string> fresh = called.Where(n => !string.IsNullOrEmpty(n) && !palNames.Contains(n)).Distinct().ToList();
            if (fresh.Count == 0) return;
            // The DS finds colours for all but 4-colour pictures in 16-byte steps.
            while (newPal.Count % 16 != 0) newPal.Add(0);
            foreach (string name in fresh)
            {
                byte[] pe = new byte[4];
                pe[0] = (byte)(newPal.Count >> 3); pe[1] = (byte)(newPal.Count >> 11);
                pe[2] = (byte)(t.Format == DsTexture.Kind.FourColours ? 1 : 0);
                palNames.Add(name); palEntries.Add(pe);
            }
            foreach (ushort c in t.Colours) { newPal.Add((byte)c); newPal.Add((byte)(c >> 8)); }
        }

        public static Result Build(IReadOnlyList<DsTexture> pictures)
        {
            Result r = new Result();
            if (pictures == null || pictures.Count == 0)
            { r.Whynot = "No textures."; return r; }

            if (pictures.Count > MostPictures)
            { r.Whynot = $"{pictures.Count} textures, but a texture pack holds {MostPictures}."; return r; }

            HashSet<string> named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DsTexture picture in pictures)
            {
                if (string.IsNullOrEmpty(picture.Name))
                { r.Whynot = "A texture has no name."; return r; }

                if (!named.Add(picture.Name))
                { r.Whynot = $"Two textures are named {picture.Name}."; return r; }

                r.Notes.AddRange(picture.Notes);
            }

            try
            {
                // The loader rejects BTX0 files that aren't version 1.
                r.Bytes = NsbmdWriter.Envelope(new[] { NsbmdWriter.BuildTex0(pictures) }, "BTX0", version: 1);
                r.Pictures = pictures.Count;
            }
            catch (Exception ex) when (AppLogger.Noted("NsbtxWriter.Build", ex)) { r.Whynot = "The texture pack couldn't be built: " + ex.Message; }

            return r;
        }
    }
}
