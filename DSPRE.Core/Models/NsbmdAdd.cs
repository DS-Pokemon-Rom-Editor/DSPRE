using System;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.Models
{
    public static class NsbmdAdd
    {
        private sealed class Users
        {
            public string Name;
            public byte Bound;
            public List<byte> Materials = new List<byte>();
        }

        public static byte[] With(NsbmdFile f, string materialName, byte[] record, string picture, string colours,
                                  out int material, out int shape, out string whynot)
        {
            material = shape = -1;
            whynot = null;
            byte[] b = f.Bytes;
            int at = f.ModelAt;
            int sbcAt = f.CommandsAt, matAt = f.MaterialSetAt, shpAt = f.ShapeSetAt, end = at + f.ModelSize;
            if (f.BlockCount != 1 || f.HasEnvelopes || !(sbcAt < matAt && matAt < shpAt))
            { whynot = "This model's layout can't take a new material."; return null; }

            int count = f.MaterialCount;
            if (count >= 255 || f.Shapes.Count >= 255) { whynot = "This model has no room for another material."; return null; }

            List<string> matNames = Enumerable.Range(0, count).Select(f.MaterialName).ToList();
            List<byte[]> records = Enumerable.Range(0, count).Select(f.MaterialRecord).ToList();
            if (records.Any(r => r == null)) { whynot = "A material of this model can't be read."; return null; }
            if (matNames.Any(n => n == null)) { whynot = "A material of this model can't be read."; return null; }
            List<Users> pictures = f.Pictures.Select(UsersOf).ToList();
            List<Users> palettes = f.Colours.Select(UsersOf).ToList();

            // Reuse an empty material the area animates (pond_on) so new water moves
            int empty = matNames.IndexOf(NitroDictionary.Fit(materialName ?? ""));
            bool dress = empty >= 0 && !pictures.Any(u => u.Materials.Contains((byte)empty));
            material = dress ? empty : count;
            if (dress) records[empty] = record;
            else { matNames.Add(Unique(matNames, materialName)); records.Add(record); }
            if (!string.IsNullOrEmpty(picture)) Join(pictures, picture, (byte)material);
            if (!string.IsNullOrEmpty(colours)) Join(palettes, colours, (byte)material);

            byte[] mat = NsbmdWriter.MaterialBlock(matNames, records, Listed(pictures), Listed(palettes));

            int drawnBy = dress ? f.ShapeDrawnWith(empty) : -1;
            // A new shape draws with the last node's matrix, which these models move.
            if (drawnBy < 0 && f.MovesNodes) { whynot = "New textures can't be placed on a model with offset nodes."; return null; }
            shape = drawnBy >= 0 ? drawnBy : f.Shapes.Count;
            List<string> shapeNames = f.Shapes.Select(s => s.Name).ToList();
            List<byte[]> shapeRecords = f.Shapes.Select(s => Slice(b, s.RecordAt, 16)).ToList();
            List<byte[]> lists = Enumerable.Range(0, f.Shapes.Count).Select(f.DisplayList).ToList();
            int flags = shapeRecords.Aggregate(0, (acc, r) => acc | U32(r, 4));
            byte[] fresh = new byte[16];
            Put16(fresh, 2, 16);
            Put32(fresh, 4, flags);
            if (drawnBy < 0)
            {
                shapeNames.Add(Unique(shapeNames, materialName));
                shapeRecords.Add(fresh);
                lists.Add(new byte[] { 0, 0, 0, 0 });
            }
            byte[] shp = NsbmdWriter.BuildShp(shapeNames.Select((n, i) => (n, lists[i], U32(shapeRecords[i], 4), 0)).ToList());

            byte[] sbc = Slice(b, sbcAt, matAt - sbcAt);
            int last = sbc.Length;
            while (last > 0 && sbc[last - 1] == 0) last--;
            if (last < 2 || sbc[last - 1] != 0x01 || sbc[last - 2] != 0x2B)
            { whynot = "This model's drawing commands don't end the usual way."; return null; }
            List<byte> drawn = sbc.Take(last - 2).ToList();
            if (drawnBy < 0) drawn.AddRange(new byte[] { 0x04, (byte)material, 0x05, (byte)shape });
            drawn.AddRange(new byte[] { 0x2B, 0x01 });
            while (drawn.Count % 4 != 0) drawn.Add(0);

            int newMat = sbcAt - at + drawn.Count, newShp = newMat + mat.Length, newSize = newShp + shp.Length;
            byte[] model = new byte[newSize];
            Array.Copy(b, at, model, 0, sbcAt - at);
            drawn.CopyTo(model, sbcAt - at);
            Array.Copy(mat, 0, model, newMat, mat.Length);
            Array.Copy(shp, 0, model, newShp, shp.Length);
            Put32(model, 0, newSize);
            Put32(model, 8, newMat);
            Put32(model, 12, newShp);
            Put32(model, 16, newSize);
            model[24] = (byte)matNames.Count;
            model[25] = (byte)shapeNames.Count;

            byte[] made = new byte[at + newSize + (b.Length - end)];
            Array.Copy(b, 0, made, 0, at);
            Array.Copy(model, 0, made, at, newSize);
            Array.Copy(b, end, made, at + newSize, b.Length - end);
            int mdl0 = f.ModelBlockAt;
            Put32(made, mdl0 + 4, U32(b, mdl0 + 4) + made.Length - b.Length);
            Put32(made, 8, made.Length);
            return made;
        }

        private static Users UsersOf(NsbmdFile.Named named)
            => new Users { Name = named.Name, Bound = named.Bound, Materials = named.Materials.Select(m => (byte)m).ToList() };

        private static List<(string Name, IReadOnlyList<byte> Materials, byte Bound)> Listed(List<Users> users)
            => users.Select(u => (u.Name, (IReadOnlyList<byte>)u.Materials, u.Bound)).ToList();

        private static void Join(List<Users> into, string name, byte material)
        {
            Users u = into.FirstOrDefault(x => x.Name == name);
            if (u == null) into.Add(u = new Users { Name = name });
            u.Materials.Add(material);
        }

        private static string Unique(List<string> taken, string wanted)
        {
            string name = NitroDictionary.Fit(string.IsNullOrEmpty(wanted) ? "painted" : wanted);
            for (int n = 1; taken.Contains(name); n++)
                name = name.Substring(0, Math.Min(name.Length, NitroDictionary.NameSize - n.ToString().Length)) + n;
            return name;
        }

        private static byte[] Slice(byte[] from, int at, int count) { byte[] s = new byte[count]; Array.Copy(from, at, s, 0, count); return s; }
        private static int U32(byte[] b, int at) => BitConverter.ToInt32(b, at);
        private static void Put32(byte[] b, int at, int v) => BitConverter.GetBytes(v).CopyTo(b, at);
        private static void Put16(byte[] b, int at, int v) { b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); }
    }
}
