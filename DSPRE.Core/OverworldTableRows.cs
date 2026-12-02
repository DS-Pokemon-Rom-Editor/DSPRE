using System;
using System.IO;
using static DSPRE.RomInfo;

namespace DSPRE
{
    /// <summary>The overworld table rows: id, texture file, HGSS properties.</summary>
    public static class OverworldTableRows
    {
        public static string WhyNotChangeTexture() =>
            HgEngine.HgEngineProject.IsActive ? "hg-engine keeps the overworld table in its source" : null;

        /// <summary>Where an id's row and its texture field are; false when it has none.</summary>
        public static bool TryLocate(uint id, out string path, out long row, out int textureAt, out int textureSize)
        {
            path = null;
            row = -1;
            bool hgss = GameFamily == GameFamilies.HGSS;
            textureAt = hgss ? 2 : 4;
            textureSize = hgss ? 2 : 4;
            if (OverworldSpriteTableExpansion.IsApplied)
                return OverworldSpriteTableExpansion.TryGetRowLocation(2, id, out path, out row, out _);

            path = OWtablePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            int rowSize = hgss ? 6 : 8;
            byte[] data = File.ReadAllBytes(path);
            for (long at = OWTableOffset; at + rowSize <= data.Length; at += rowSize)
            {
                uint key = hgss ? BitConverter.ToUInt16(data, (int)at) : BitConverter.ToUInt32(data, (int)at);
                if (key == 0xFFFF) break;
                if (key != id) continue;
                row = at;
                return true;
            }
            return false;
        }

        public static bool TrySetTexture(uint id, uint file, out string error)
        {
            error = WhyNotChangeTexture();
            if (error != null) return false;
            if (!TryLocate(id, out string path, out long row, out int at, out int size))
            {
                error = $"Overworld {id} has no row in the overworld table.";
                return false;
            }
            if (size == 2 && file >= 0xFFFF)
            {
                error = "This table can't name texture files past 65534.";
                return false;
            }
            byte[] bytes = size == 2 ? BitConverter.GetBytes((ushort)file) : BitConverter.GetBytes(file);
            DSUtils.WriteToFile(path, bytes, (uint)(row + at));
            return true;
        }

        /// <summary>HGSS only: the packed effects, behaviour and drawing value.</summary>
        public static bool TrySetProperties(uint id, int properties, out string error)
        {
            error = null;
            if (GameFamily != GameFamilies.HGSS) { error = "Only HeartGold and SoulSilver rows hold properties."; return false; }
            if (HgEngine.HgEngineProject.IsActive) return HgEngine.HgEngineOverworlds.TrySetProperties((int)id, properties, out error);
            if (!TryLocate(id, out string path, out long row, out int at, out int size))
            {
                error = $"Overworld {id} has no row in the overworld table.";
                return false;
            }
            DSUtils.WriteToFile(path, BitConverter.GetBytes((ushort)properties), (uint)(row + at + size));
            return true;
        }
    }
}
