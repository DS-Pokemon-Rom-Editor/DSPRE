using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DSPRE.Models;
using AvBitmap = global::Avalonia.Media.Imaging.Bitmap;

namespace DSPRE.Avalonia.ViewModels.World
{
    internal static class Flipbook
    {
        public static AvBitmap At(IReadOnlyList<(AvBitmap Picture, int Frames)> flip, long step)
        {
            if (flip == null || flip.Count == 0) return null;
            int total = flip.Sum(f => f.Frames);
            long at = total > 0 ? step % total : 0;
            foreach ((AvBitmap picture, int frames) in flip)
            {
                if (at < frames) return picture;
                at -= frames;
            }
            return flip[0].Picture;
        }
    }

    public partial class MapEditorViewModel
    {
        private readonly Dictionary<string, List<(AvBitmap Picture, int Frames)>> _flips = new Dictionary<string, List<(AvBitmap Picture, int Frames)>>();
        private global::Avalonia.Threading.DispatcherTimer _flipTimer;
        private readonly Stopwatch _flipClock = Stopwatch.StartNew();

        // Thumbnails animate like the field (flowers, water), 30 steps a second.
        private List<(AvBitmap Picture, int Frames)> FlipOf(string key, MapPaint.Brush brush, bool angled, float yaw)
        {
            if (brush == null || Pictures == null) return null;
            if (_flips.TryGetValue(key, out List<(AvBitmap Picture, int Frames)> had)) return had;
            List<(AvBitmap Picture, int Frames)> made = null;
            MapPaint.Brush.Piece moving = brush.Pieces.FirstOrDefault(p => Pictures.Frames(p.Picture, p.Colours) != null);
            if (moving != null)
            {
                MapTileset.Tile tile = brush.ToTile();
                made = new List<(AvBitmap Picture, int Frames)>();
                foreach ((byte[] dots, int w, int h, int frames) in Pictures.Frames(moving.Picture, moving.Colours))
                {
                    bool Swap(string name, string colours, out byte[] rgba, out int width, out int height)
                    {
                        if (name == moving.Picture && colours == moving.Colours) { rgba = dots; width = w; height = h; return true; }
                        return Pictures.Get(name, colours, out rgba, out width, out height);
                    }
                    (byte[] rgba, int wide, int tall) = angled
                        ? (TileThumbnail.Draw(tile, Thumb, Swap, yaw), Thumb, Thumb)
                        : TileThumbnail.DrawFromAbove(tile, 0, Thumb / Math.Max(tile.Wide, tile.Deep), Swap);
                    if (wide > 0 && tall > 0) made.Add((ImageConverter.FromRgba(rgba, wide, tall), frames));
                }
            }
            _flips[key] = made;
            return made;
        }

        private void AnimateThumbs(bool on)
        {
            if (!on) { _flipTimer?.Stop(); return; }
            if (_flipTimer == null)
            {
                _flipTimer = new global::Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(66) };
                _flipTimer.Tick += (_, _) =>
                {
                    long step = (long)(_flipClock.Elapsed.TotalSeconds * 30);
                    foreach (TerrainRow row in TerrainGround.Concat(TerrainTrees)) row.ShowStep(step);
                    Card?.ShowStep(step);
                };
            }
            _flipTimer.Start();
        }
    }
}
