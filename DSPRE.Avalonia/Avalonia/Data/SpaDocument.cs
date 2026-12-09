using System;
using System.Collections.Generic;
using System.IO;

namespace DSPRE.Avalonia.Data
{
    public sealed class SpaTextureInfo
    {
        public int Index, Width, Height, Format;
        public int PaletteColors;
        public bool Color0Transparent;
        public int SharedWith = -1;
        /// <summary>Why this texture cannot be replaced, or null when it can.</summary>
        public string CannotReplace;
    }

    public sealed class SpaTextureImport
    {
        public bool Succeeded => Error == null;
        public string Error;
        /// <summary>The texture as it now draws.</summary>
        public byte[] Rgba;
        public int SourceColors, PaletteColorsUsed;
        public bool Quantized, PaletteKept;
    }

    /// <summary>An SPA particle file edited in place, so bytes it does not model pass through untouched.</summary>
    public sealed class SpaDocument
    {
        private const uint Magic = 0x53504120;
        private const int HeaderSize = 32, TextureHeaderSize = 32;

        // A battle particle set frees at most 16 textures and 16 palettes.
        public const int MaxTextures = 16;

        // Pt and HGSS give a set 0x4800 bytes (seals 0x4200); the game uses 0x419C of them.
        public const int BlockRoom = 0x4800 - 0x419C, SealBlockRoom = 0x4200 - 0x419C;
        public const int TextureMemoryRoom = 220672;

        private byte[] _data;
        private SpaArchive _layout;

        public int EmitterCount => _layout.Records.Count;
        public int TextureCount => _layout.Textures.Count;
        public bool IsModified { get; private set; }

        private SpaDocument(byte[] data, SpaArchive layout) { _data = data; _layout = layout; }

        public static SpaDocument Load(byte[] bytes)
            => TryLoad(bytes, out SpaDocument doc, out string error) ? doc : throw new InvalidDataException(error);

        /// <summary>Refuses any file whose records and textures do not account exactly for where they sit.</summary>
        public static bool TryLoad(byte[] bytes, out SpaDocument document, out string error)
        {
            document = null;
            if (bytes == null || bytes.Length < 32) { error = "The file is too short to be a particle archive."; return false; }
            if (BitConverter.ToUInt32(bytes, 0) != Magic) { error = "The file isn't a particle archive."; return false; }

            byte[] data = (byte[])bytes.Clone();
            SpaArchive a;
            try { a = SpaArchive.Parse(data); }
            catch (Exception ex) when (AppLogger.Noted("SpaDocument.TryLoad", ex)) { error = "The emitter records run past the end of the file: " + ex.Message; return false; }

            if (a.Records.Count != a.EmitterCountInHeader)
            { error = $"The header lists {a.EmitterCountInHeader} emitters but only {a.Records.Count} could be read."; return false; }
            if (a.EmittersEndAt != a.TextureOffset && !(a.EmitterCountInHeader == 0 && a.TextureCount == 0))
            { error = $"The emitter records end at 0x{a.EmittersEndAt:X} but the textures start at 0x{a.TextureOffset:X}."; return false; }
            if (a.Textures.Count != a.TextureCount)
            { error = $"The header lists {a.TextureCount} textures but only {a.Textures.Count} could be found."; return false; }

            foreach (SpaTexture t in a.Textures)
            {
                int pos = t.ResourceOffset;
                int texSize = BitConverter.ToInt32(data, pos + 8);
                int palOfs = BitConverter.ToInt32(data, pos + 12), palSize = BitConverter.ToInt32(data, pos + 16);
                if (texSize < 0 || pos + 32L + texSize > data.Length || palSize < 0 || (palSize > 0 && (palOfs < 32 || pos + (long)palOfs + palSize > data.Length)))
                { error = $"Texture at 0x{pos:X} points outside the file."; return false; }
            }

            document = new SpaDocument(data, a);
            error = null;
            return true;
        }

        public byte[] ToBytes() => (byte[])_data.Clone();

        /// <summary>The file as it now reads, for previewing edits.</summary>
        public SpaArchive Parse() => SpaArchive.Parse(_data);

        public bool Has(int emitter, SpaField field)
            => field != null && Location(emitter, field) >= 0;

        public long GetRaw(int emitter, SpaField field)
        {
            int at = RequireLocation(emitter, field);
            return field.Extract(ReadWord(at, field.Size));
        }

        public void SetRaw(int emitter, SpaField field, long raw)
        {
            int at = RequireLocation(emitter, field);
            if (field.DecidesLayout)
                throw new InvalidOperationException($"{field.Name} decides which blocks the record holds and can't be changed.");
            if (raw < field.MinRaw || raw > field.MaxRaw)
                throw new ArgumentOutOfRangeException(nameof(raw), raw, $"{field.Name} holds {field.MinRaw} to {field.MaxRaw}.");

            uint before = ReadWord(at, field.Size);
            uint after = field.Insert(before, raw);
            if (after == before) return;
            for (int i = 0; i < field.Size; i++) _data[at + i] = (byte)(after >> (8 * i));
            IsModified = true;
        }

        public double GetValue(int emitter, SpaField field) => GetRaw(emitter, field) / field.Divisor;

        public void SetValue(int emitter, SpaField field, double value)
            => SetRaw(emitter, field, (long)Math.Round(value * field.Divisor));

        public SpaTextureInfo GetTextureInfo(int index)
        {
            int pos = TexturePos(index);
            uint param = BitConverter.ToUInt32(_data, pos + 4);
            SpaTextureInfo info = new SpaTextureInfo
            {
                Index = index,
                Format = (int)(param & 0xF),
                Width = 8 << (int)((param >> 4) & 0xF),
                Height = 8 << (int)((param >> 8) & 0xF),
                Color0Transparent = ((param >> 16) & 1) != 0,
                PaletteColors = BitConverter.ToInt32(_data, pos + 16) / 2,
            };
            if (((param >> 17) & 1) != 0)
            {
                info.SharedWith = (int)((param >> 18) & 0xFF);
                info.CannotReplace = $"This texture reuses the pixels of texture {info.SharedWith}; replace that one instead.";
            }
            else if (info.Format == 5)
                info.CannotReplace = "4x4 compressed textures can't be re-encoded.";
            else if (info.Format < 1 || info.Format > 7)
                info.CannotReplace = $"Texture format {info.Format} isn't one the games draw.";
            else if (info.Format != 7 && info.PaletteColors == 0)
                info.CannotReplace = "This texture has no palette to draw its colours from.";
            return info;
        }

        /// <summary>Replaces a texture's pixels, keeping its size, format and palette length.</summary>
        public SpaTextureImport ReplaceTexture(int index, int width, int height, byte[] rgba)
        {
            SpaTextureInfo info = GetTextureInfo(index);
            if (info.CannotReplace != null) return new SpaTextureImport { Error = info.CannotReplace };
            if (width != info.Width || height != info.Height)
                return new SpaTextureImport { Error = $"The image is {width}x{height}; this texture is {info.Width}x{info.Height}." };

            int pos = TexturePos(index);
            int texSize = BitConverter.ToInt32(_data, pos + 8);
            int palOfs = BitConverter.ToInt32(_data, pos + 12), palSize = BitConverter.ToInt32(_data, pos + 16);
            byte[] texels = new byte[texSize];
            Array.Copy(_data, pos + 32, texels, 0, texSize);
            byte[] palette = new byte[palSize];
            if (palSize > 0) Array.Copy(_data, pos + palOfs, palette, 0, palSize);

            SpaTextureEncoding enc = SpaTextureEncoder.Encode(info.Format, width, height, info.Color0Transparent, texels, palette, rgba);
            if (enc.Error != null) return new SpaTextureImport { Error = enc.Error };

            bool changed = !texels.AsSpan().SequenceEqual(enc.Texels) || !palette.AsSpan().SequenceEqual(enc.Palette);
            Array.Copy(enc.Texels, 0, _data, pos + 32, texSize);
            if (palSize > 0) Array.Copy(enc.Palette, 0, _data, pos + palOfs, palSize);
            if (changed) IsModified = true;

            return new SpaTextureImport
            {
                Rgba = SpaArchive.DecodeResource(_data, pos, Array.Empty<SpaTexture>()).Rgba,
                SourceColors = enc.SourceColors, PaletteColorsUsed = enc.PaletteColorsUsed,
                Quantized = enc.Quantized, PaletteKept = enc.PaletteKept,
            };
        }

        public int CopyEmitter(int index)
        {
            if (index < 0 || index >= EmitterCount) throw new ArgumentOutOfRangeException(nameof(index));
            SpaRecordLayout record = _layout.Records[index];
            byte[] copy = new byte[record.Length];
            Array.Copy(_data, record.Offset, copy, 0, record.Length);
            Splice(_layout.TextureOffset, 0, copy, emitters: +1, textures: 0);
            return EmitterCount - 1;
        }

        public void RemoveLastEmitter()
        {
            if (EmitterCount == 0) throw new InvalidOperationException("There are no emitters.");
            SpaRecordLayout record = _layout.Records[EmitterCount - 1];
            Splice(record.Offset, record.Length, Array.Empty<byte>(), emitters: -1, textures: 0);
        }

        public int OwnTextureCount
        {
            get
            {
                int own = 0;
                for (int i = 0; i < TextureCount; i++) if (GetTextureInfo(i).SharedWith < 0) own++;
                return own;
            }
        }

        /// <summary>Bytes this file uses of the particle set's memory block.</summary>
        public int BlockBytes
        {
            get
            {
                int bytes = 20 * TextureCount;
                foreach (SpaRecordLayout record in _layout.Records) bytes += RecordBlockBytes(record);
                return bytes;
            }
        }

        public int TextureBytes
        {
            get
            {
                int bytes = 0;
                for (int i = 0; i < TextureCount; i++)
                    if (GetTextureInfo(i).SharedWith < 0) bytes += BitConverter.ToInt32(_data, TexturePos(i) + 8);
                return bytes;
            }
        }

        public int EmitterBlockBytes(int index) => RecordBlockBytes(_layout.Records[index]);

        private static int RecordBlockBytes(SpaRecordLayout record)
        {
            int behaviours = 0;
            for (int bit = 24; bit <= 29; bit++) if ((record.Flags >> bit & 1) != 0) behaviours++;
            return 32 + 8 * behaviours;
        }

        public int PaletteCount
        {
            get
            {
                int palettes = 0;
                for (int i = 0; i < TextureCount; i++) if (GetTextureInfo(i).PaletteColors > 0) palettes++;
                return palettes;
            }
        }

        /// <summary>Appends a texture: A5I3 up to 8 colours, else A3I5, as the games do.</summary>
        public SpaTextureImport AddTexture(int width, int height, byte[] rgba, int blockRoom = BlockRoom)
        {
            int s = SideCode(width), t = SideCode(height);
            if (s < 0 || t < 0)
                return new SpaTextureImport { Error = $"The image is {width}x{height}; each side must be 8, 16, 32, 64, 128, 256, 512 or 1024." };
            if (OwnTextureCount >= MaxTextures || PaletteCount >= MaxTextures)
                return new SpaTextureImport { Error = $"A particle file can hold {MaxTextures} textures in battle." };
            if (rgba == null || rgba.Length != width * height * 4)
                return new SpaTextureImport { Error = "The image data is the wrong size." };
            if (BlockBytes + 20 > blockRoom)
                return new SpaTextureImport { Error = $"No room: a particle set has {blockRoom} bytes for emitters and textures." };
            if (TextureBytes + width * height > TextureMemoryRoom)
                return new SpaTextureImport { Error = $"Too big: textures can use about {TextureMemoryRoom / 1024} KB in battle." };

            int colours = VisibleColours(rgba);
            int format = colours <= 8 ? 6 : 1;
            int entries = Math.Max(2, Math.Min(colours, format == 6 ? 8 : 32));
            entries += entries & 1;
            SpaTextureEncoding enc = SpaTextureEncoder.Encode(format, width, height, false, new byte[width * height], new byte[entries * 2], rgba);
            if (enc.Error != null) return new SpaTextureImport { Error = enc.Error };

            int texSize = enc.Texels.Length, palSize = enc.Palette.Length, size = TextureHeaderSize + texSize + palSize;
            byte[] record = new byte[size];
            Array.Copy(BitConverter.GetBytes(0x53505420u), 0, record, 0, 4);
            uint param = (uint)format | ((uint)s << 4) | ((uint)t << 8);
            uint[] words = { param, (uint)texSize, (uint)(TextureHeaderSize + texSize), (uint)palSize, (uint)size, 0, (uint)size };
            for (int w = 0; w < words.Length; w++) Array.Copy(BitConverter.GetBytes(words[w]), 0, record, 4 + w * 4, 4);
            Array.Copy(enc.Texels, 0, record, TextureHeaderSize, texSize);
            Array.Copy(enc.Palette, 0, record, TextureHeaderSize + texSize, palSize);
            Splice(_data.Length, 0, record, emitters: 0, textures: +1);

            int pos = TexturePos(TextureCount - 1);
            return new SpaTextureImport
            {
                Rgba = SpaArchive.DecodeResource(_data, pos, Array.Empty<SpaTexture>()).Rgba,
                SourceColors = enc.SourceColors, PaletteColorsUsed = enc.PaletteColorsUsed,
                Quantized = enc.Quantized, PaletteKept = enc.PaletteKept,
            };
        }

        /// <summary>Why the last texture can't be removed, or null when nothing uses it.</summary>
        public string WhyNotRemoveLastTexture()
        {
            int last = TextureCount - 1;
            if (last < 0) return "There are no textures.";
            SpaArchive parsed = SpaArchive.Parse(_data);
            for (int e = 0; e < parsed.Emitters.Count; e++)
            {
                SpaEmitter em = parsed.Emitters[e];
                bool animated = em.UseTexAnm && em.TexSeq != null && Array.IndexOf(em.TexSeq, last, 0, Math.Min(em.TexUseNum, em.TexSeq.Length)) >= 0;
                if (em.TexNo == last || (em.UseChild && em.ChildTexNo == last) || animated)
                    return $"Emitter {e + 1} uses texture {last + 1}.";
            }
            for (int i = 0; i < last; i++)
                if (GetTextureInfo(i).SharedWith == last) return $"Texture {i + 1} reuses texture {last + 1}.";
            return null;
        }

        public void RemoveLastTexture()
        {
            string why = WhyNotRemoveLastTexture();
            if (why != null) throw new InvalidOperationException(why);
            int pos = TexturePos(TextureCount - 1);
            Splice(pos, _data.Length - pos, Array.Empty<byte>(), emitters: 0, textures: -1);
        }

        private void Splice(int at, int remove, byte[] insert, int emitters, int textures)
        {
            byte[] next = new byte[_data.Length - remove + insert.Length];
            Array.Copy(_data, 0, next, 0, at);
            Array.Copy(insert, 0, next, at, insert.Length);
            Array.Copy(_data, at + remove, next, at + insert.Length, _data.Length - at - remove);

            int texOffset = _layout.TextureOffset + (emitters != 0 ? insert.Length - remove : 0);
            WriteU16(next, 8, EmitterCount + emitters);
            WriteU16(next, 10, TextureCount + textures);
            WriteU32(next, 16, texOffset - HeaderSize);
            WriteU32(next, 20, next.Length - texOffset);
            WriteU32(next, 24, texOffset);

            if (!TryLoad(next, out SpaDocument check, out string error))
                throw new InvalidDataException("The edited file no longer reads: " + error);
            _data = check._data;
            _layout = check._layout;
            IsModified = true;
        }

        private static int SideCode(int side)
        {
            for (int code = 0; code < 8; code++) if (side == 8 << code) return code;
            return -1;
        }

        private static int VisibleColours(byte[] rgba)
        {
            HashSet<int> seen = new HashSet<int>();
            for (int j = 0; j + 3 < rgba.Length; j += 4)
                if (rgba[j + 3] >= 8) seen.Add((rgba[j] >> 3) | ((rgba[j + 1] >> 3) << 5) | ((rgba[j + 2] >> 3) << 10));
            return seen.Count;
        }

        private static void WriteU16(byte[] d, int at, int v) { d[at] = (byte)v; d[at + 1] = (byte)(v >> 8); }
        private static void WriteU32(byte[] d, int at, int v) => Array.Copy(BitConverter.GetBytes(v), 0, d, at, 4);

        private int TexturePos(int index)
        {
            if (index < 0 || index >= _layout.Textures.Count) throw new ArgumentOutOfRangeException(nameof(index));
            return _layout.Textures[index].ResourceOffset;
        }

        private int Location(int emitter, SpaField field)
        {
            if (emitter < 0 || emitter >= _layout.Records.Count) throw new ArgumentOutOfRangeException(nameof(emitter));
            int block = _layout.Records[emitter].BlockOffset(field.Block);
            return block < 0 ? -1 : block + field.Offset;
        }

        private int RequireLocation(int emitter, SpaField field)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));
            int at = Location(emitter, field);
            if (at < 0) throw new InvalidOperationException($"Emitter {emitter} has no {field.Block} block.");
            return at;
        }

        private uint ReadWord(int at, int size)
        {
            uint v = 0;
            for (int i = 0; i < size; i++) v |= (uint)_data[at + i] << (8 * i);
            return v;
        }
    }
}
