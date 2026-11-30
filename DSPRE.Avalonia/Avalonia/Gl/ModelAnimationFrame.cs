using System;
using System.Collections.Generic;
using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.Gl
{
    /// <summary>Texture and colour animation values for each material on one frame.</summary>
    public static class ModelAnimationFrame
    {
        private static bool InRange(int key, int from, int to) => key >= from && key < to;

        public static void AddTextureMatrices(NsbmdRenderModel model, TextureSrtAnimation slide, int frame, Dictionary<int, float[]> into,
                                              int from = 0, int to = int.MaxValue)
        {
            if (model == null || slide == null) return;
            foreach (KeyValuePair<int, string> kv in model.MaterialNameByKey)
            {
                int m = InRange(kv.Key, from, to) ? slide.IndexOf(kv.Value) : -1;
                if (m >= 0) into[kv.Key] = slide.Evaluate(m, frame % Math.Max(1, slide.FrameCount)).ToMatrix3();
            }
        }

        public static void AddTextureSwaps(NsbmdRenderModel model, TexturePatternAnimation swap, int frame, Dictionary<int, string> into,
                                           int from = 0, int to = int.MaxValue)
        {
            if (model == null || swap == null) return;
            foreach (KeyValuePair<int, string> kv in model.MaterialNameByKey)
            {
                int m = InRange(kv.Key, from, to) ? swap.IndexOf(kv.Value) : -1;
                if (m < 0) continue;
                TexturePatternAnimation.Swap s = swap.Evaluate(m, frame % Math.Max(1, swap.FrameCount));
                if (s.IsSet) into[kv.Key] = s.TextureName;
            }
        }

        public static void AddColours(NsbmdRenderModel model, MaterialColourAnimation colour, int frame, Dictionary<int, float> fades,
                                      Dictionary<int, (float r, float g, float b)> colours, int from = 0, int to = int.MaxValue)
        {
            if (model == null || colour == null) return;
            foreach (KeyValuePair<int, string> kv in model.MaterialNameByKey)
            {
                int m = InRange(kv.Key, from, to) ? colour.IndexOf(kv.Value) : -1;
                if (m < 0) continue;
                int at = frame % Math.Max(1, colour.FrameCount);
                float? v = colour.Evaluate(m, at);
                if (v.HasValue) fades[kv.Key] = v.Value;
                (float r, float g, float b)? c = colour.ColourAt(m, at);
                if (c.HasValue) colours[kv.Key] = c.Value;
            }
        }
    }
}
