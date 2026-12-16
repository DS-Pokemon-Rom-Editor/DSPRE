using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSPRE.Avalonia.Gl;
using DSPRE.Models;
using DSPRE.ROMFiles;
using LibNDSFormats.NSBMD;
using LibNDSFormats.NSBTX;

namespace DSPRE.Avalonia.ViewModels.World
{
    /// <summary>A map texture pack's pictures as RGBA; missing ones come from other packs</summary>
    internal sealed class PackPictures
    {
        private readonly List<NSBMDTexture> _textures;
        private readonly List<NSBMDPalette> _palettes;
        private readonly bool _lendable;
        private readonly Dictionary<string, (byte[] rgba, int w, int h)> _decoded = new Dictionary<string, (byte[] rgba, int w, int h)>();
        private readonly Dictionary<int, PackPictures> _others = new Dictionary<int, PackPictures>();
        private readonly Dictionary<string, List<(byte[] rgba, int w, int h, int frames)>> _flips = new Dictionary<string, List<(byte[] rgba, int w, int h, int frames)>>();

        public PackPictures(byte[] pack, bool lendable = true)
        {
            _lendable = lendable;
            if (pack != null) NSBTXLoader.LoadNsbtx(new MemoryStream(pack), out _textures, out _palettes);
            _textures ??= new List<NSBMDTexture>();
            _palettes ??= new List<NSBMDPalette>();
        }

        public bool Get(string name, string colours, out byte[] rgba, out int width, out int height)
        {
            string key = name + "|" + colours;
            if (!_decoded.TryGetValue(key, out (byte[] rgba, int w, int h) found))
            {
                NsbmdTextureData data = NsbmdTextureDecoder.Decode(_textures.FirstOrDefault(t => t.Texname == name), _palettes.FirstOrDefault(p => p.Palname == colours));
                found = data?.Rgba == null ? (null, 0, 0) : (data.Rgba, data.Width, data.Height);
                // A missing texture is looked up again until the background scan ends.
                bool later = found.rgba == null && _lendable && name != null && !PictureCopy.Holders.Ready;
                if (found.rgba == null && _lendable && name != null && !later && PictureCopy.Holders.Value.TryGetValue(name, out List<int> packs))
                    foreach (int pack in packs)
                    {
                        if (!_others.TryGetValue(pack, out PackPictures other))
                            _others[pack] = other = new PackPictures(ArchiveMembers.ReadOrNull(RomInfo.DirNames.MapTextures, pack), lendable: false);
                        if (other.Get(name, colours, out byte[] lent, out int w, out int h)) { found = (lent, w, h); break; }
                    }
                if (!later) _decoded[key] = found;
            }
            (rgba, width, height) = found;
            return rgba != null;
        }

        /// <summary>An animated picture's frames (fldtanime) in its own palette, or null.</summary>
        public List<(byte[] rgba, int w, int h, int frames)> Frames(string name, string colours)
        {
            string key = name + "|" + colours;
            if (_flips.TryGetValue(key, out List<(byte[] rgba, int w, int h, int frames)> had)) return had;
            List<(byte[] rgba, int w, int h, int frames)> made = null;
            FieldTextureAnimations.Entry entry = name == null ? null : MatrixSceneBuilder.FieldAnimations()?.For(name);
            NSBMDPalette palette = _palettes.FirstOrDefault(p => p.Palname == colours);
            if (entry?.FramePack != null && entry.Frames.Count > 0 && palette != null)
            {
                NSBTXLoader.LoadNsbtx(new MemoryStream(entry.FramePack), out List<NSBMDTexture> frames, out _);
                made = new List<(byte[] rgba, int w, int h, int frames)>();
                foreach ((byte frame, byte duration) in entry.Frames)
                    if (frames != null && frame < frames.Count && NsbmdTextureDecoder.Decode(frames[frame], palette) is NsbmdTextureData data && data.Rgba != null)
                        made.Add((data.Rgba, data.Width, data.Height, Math.Max(1, (int)duration)));
                if (made.Count < 2) made = null;
            }
            _flips[key] = made;
            return made;
        }
    }
}
