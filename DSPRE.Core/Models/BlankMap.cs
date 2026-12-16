using System.Collections.Generic;
using DSPRE.ROMFiles;

namespace DSPRE.Models
{
    /// <summary>A new map: one flat ground texture, all walkable, no buildings.</summary>
    public static class BlankMap
    {
        // Ground in Platinum and HeartGold maps measures 16 texels per tile.
        public const int TexelsPerTile = 16;

        public static string Lay(MapFile map, string picture, string palette, MaterialLook look)
        {
            ObjMesh mesh = new ObjMesh { Name = "map" };
            mesh.Materials.Add(new ObjMesh.Material { Name = picture, PaletteName = string.IsNullOrEmpty(palette) ? null : palette, Look = look?.Repeating() });
            float w = MapTileset.TileWidth, edge = MapTileset.HalfMap, across = MapFile.MapSize * TexelsPerTile;
            for (int row = 0; row < MapFile.MapSize; row++)
            {
                float z0 = -edge + row * w, z1 = z0 + w, t0 = row * TexelsPerTile, t1 = t0 + TexelsPerTile;
                (float x, float z, float s, float t)[] corners = { (-edge, z0, 0, t0), (-edge, z1, 0, t1), (edge, z1, across, t1), (edge, z0, across, t0) };
                ObjMesh.Face face = new ObjMesh.Face { Material = 0 };
                foreach ((float x, float z, float s, float t) in corners)
                {
                    face.Corners.Add(new ObjMesh.Corner { Position = mesh.Positions.Count, Normal = -1, TexCoord = mesh.TexCoords.Count });
                    mesh.Positions.Add(new ObjMesh.Vec3 { X = x, Y = 0, Z = z });
                    mesh.TexCoords.Add(new ObjMesh.Vec2 { U = s, V = t });
                }
                mesh.Faces.Add(face);
            }
            NsbmdWriter.Result made = NsbmdWriter.Build(mesh, null, picturesAreElsewhere: true, drawnAtScale: 64f);
            if (made.Whynot != null) return made.Whynot;

            map.LoadMapModel(made.Bytes, showMessages: false);
            map.MapModelData = made.Bytes;
            map.ImportPermissions(new byte[MapFile.MapSize * MapFile.MapSize * 2]);
            map.ImportBuildings(new byte[0]);
            map.KeptPlates.Clear();
            map.Bgs = MapFile.BlankBGS;
            byte[] terrain = BdhcBuild.ForMap(MapMesh.Read(made.Bytes, out string whynot), map.Collisions, null, out whynot, new List<BdhcBuild.Piece>());
            if (terrain == null) return whynot ?? "The walking heights couldn't be built.";
            map.ImportTerrain(terrain);
            return null;
        }
    }
}
