using DSPRE.ROMFiles;

namespace DSPRE.Avalonia.Gl
{
    public static class FieldCameraFraming
    {
        public static (float x, float y, float z) Target(NsbmdRenderModel scene, (int x, int z)? focus)
        {
            if (focus is not (int gx, int gz) || scene.CellStrideX == 0)
            {
                float ground = scene.HasMapBounds ? scene.MapMinY : scene.RawMinY;
                return (0f, (ground - scene.Cy) * scene.Scale, 0f);
            }

            int cellX = gx / MapFile.MapSize, cellZ = gz / MapFile.MapSize;
            float inX = gx % MapFile.MapSize + 0.5f, inZ = gz % MapFile.MapSize + 0.5f;
            float rawX, rawZ;
            if (scene.TryCellPlacement(cellX, cellZ, out NsbmdRenderModel.CellPlacement p))
            {
                rawX = p.OriginX + inX / MapFile.MapSize * p.Width;
                rawZ = p.OriginZ + inZ / MapFile.MapSize * p.Height;
            }
            else
            {
                rawX = scene.CellBaseX + (cellX + inX / MapFile.MapSize) * scene.CellStrideX;
                rawZ = scene.CellBaseZ + (cellZ + inZ / MapFile.MapSize) * scene.CellStrideZ;
            }
            float rawY = scene.SurfaceY(rawX, rawZ);
            return ((rawX - scene.Cx) * scene.Scale, (rawY - scene.Cy) * scene.Scale, (rawZ - scene.Cz) * scene.Scale);
        }

        public static (double width, double height, float fov) Fit(double viewWidth, double viewHeight, float gameFov)
        {
            double tall = System.Math.Min(viewHeight, viewWidth * 3 / 4);
            float fov = gameFov > 0 ? (float)(2 * System.Math.Atan(System.Math.Tan(gameFov * System.Math.PI / 360) * viewHeight / tall) * 180 / System.Math.PI) : 0f;
            return (tall * 4 / 3, tall, fov);
        }

        public static (float x, float y, float z) Apply(NsbmdGlControl gl, NsbmdRenderModel scene, FieldCameraEntry cam,
                                                        (int x, int z)? focus, FieldWeather.Fog fog)
        {
            float tile = scene.CellStrideX / MapFile.MapSize;
            float unit = tile * scene.Scale;
            (float x, float y, float z) = Target(scene, focus);
            gl.LookAt(x + cam.ShiftXInTiles * unit, y + cam.ShiftYInTiles * unit, z + cam.ShiftZInTiles * unit);
            gl.Distance = cam.DistanceForScene(tile) * scene.Scale;
            gl.Orthographic = cam.Orthographic;
            gl.VerticalFieldOfViewDegrees = cam.FieldOfViewDegrees;
            gl.Roll = cam.RollDegrees;
            // The game turns the offset by +yaw; the orbit view turns the world, so the sign flips.
            gl.SetOrientation(-cam.YawDegrees, cam.PitchDegrees);
            gl.SetFog(unit > 0 ? fog : null, cam.NearClip, cam.FarClip, unit > 0 ? FieldCameraEntry.GameUnitsPerTile / unit : 0);
            return (x, y, z);
        }
    }
}
