using System.Collections.Generic;
using System.Linq;

namespace DSPRE.Models
{
    public static class TileBrush
    {
        public sealed class Square
        {
            public int Dx, Dz;
            public MapPaint.Brush Brush;

            public byte? Collision, Type;
        }

        public sealed class Stamp
        {
            public List<Square> Squares;
            public List<(int Dx, int Dz, MapPaint.Brush Tree)> Trees = new List<(int Dx, int Dz, MapPaint.Brush Tree)>();

            public int FootX, FootZ, Across, Down;
        }

        private const int At = 12;

        public static Stamp Of(MapTileset set, int tile, byte turn, out string whynot)
        {
            whynot = null;
            if (set == null || tile < 0 || tile >= set.Tiles.Count) { whynot = "No tile picked."; return null; }
            MapTileset.Tile picked = set.Tiles[tile];
            TileGrid one = new TileGrid();
            one.Put(At, At, tile, 0f, turn, picked.Wide, picked.Deep);
            TileBake.Result baked = TileBake.Of(one, set);
            if (baked.Whynot != null) { whynot = baked.Whynot; return null; }
            byte[] model = TileBake.ToModel(baked, out whynot);
            MapPaint paint = model == null ? null : MapPaint.Read(model, out whynot);
            if (paint == null) return null;

            byte[,] types = new byte[TileGrid.Across, TileGrid.Across], collisions = new byte[TileGrid.Across, TileGrid.Across];
            byte[,] typesHigh = new byte[TileGrid.Across, TileGrid.Across], collisionsHigh = new byte[TileGrid.Across, TileGrid.Across];
            for (int z = 0; z < TileGrid.Across; z++)
                for (int x = 0; x < TileGrid.Across; x++) { typesHigh[z, x] = 0xFF; collisionsHigh[z, x] = 0xFF; }
            TileCollisions.Apply(one, set, types, collisions);
            TileCollisions.Apply(one, set, typesHigh, collisionsHigh);
            byte? Default(byte[,] low, byte[,] high, int x, int z) => low[z, x] == high[z, x] ? low[z, x] : null;

            List<(int x, int z, MapPaint.Brush brush)> taken = new List<(int x, int z, MapPaint.Brush brush)>();
            for (int z = 0; z < TileGrid.Across; z++)
                for (int x = 0; x < TileGrid.Across; x++)
                {
                    MapPaint.Brush brush = paint.Take(x, z);
                    // Every square is measured from the tile's own base, so the pieces stay joined.
                    foreach (MapPaint.Brush.Piece piece in brush.Pieces)
                        piece.Corners = piece.Corners.Select(c => (c.x, c.y + brush.Ground, c.z)).ToArray();
                    brush.Ground = 0f;
                    if (brush.Pieces.Count > 0 || Default(types, typesHigh, x, z) != null || Default(collisions, collisionsHigh, x, z) != null)
                        taken.Add((x, z, brush));
                }
            if (taken.Count == 0) { whynot = "This tile has nothing to paint."; return null; }
            int x0 = taken.Min(t => t.x), z0 = taken.Min(t => t.z);
            (int across, int down) = TileGrid.Footprint(picked.Wide, picked.Deep, turn);
            return new Stamp
            {
                FootX = At - x0, FootZ = At - z0, Across = across, Down = down,
                Squares = taken.Select(t => new Square
                {
                    Dx = t.x - x0, Dz = t.z - z0, Brush = t.brush,
                    Collision = Default(collisions, collisionsHigh, t.x, t.z), Type = Default(types, typesHigh, t.x, t.z),
                }).ToList(),
            };
        }
    }
}
