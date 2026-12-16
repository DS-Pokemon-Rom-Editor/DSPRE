using System;
using System.Collections.Generic;
using System.Linq;

namespace DSPRE.ROMFiles
{
    public static class ScriptedWalks
    {
        public readonly record struct Tile(int X, int Z, int Script, int Who, int Dx = 0, int Dz = 0, int Walk = 0);

        /// <summary>Matrix-wide tiles. Scripts are read in order; branches aren't followed.</summary>
        public static List<Tile> Of(ScriptFile scripts, EventFile events, Func<ushort, string> legacyName = null)
        {
            List<Tile> walked = new List<Tile>();
            int walk = 0;
            if (scripts == null || events == null) return walked;
            legacyName ??= ScriptWalker.DefaultLegacyName;
            Func<int, IReadOnlyList<ScriptAction>> movements = ScriptWalker.ActionsById(scripts.AllActions);
            Dictionary<int, (int x, int z)> placed = new Dictionary<int, (int x, int z)>();
            foreach (Overworld ow in events.Overworlds)
                placed.TryAdd(ow.OwID, (ow.XMatrixPosition * 32 + ow.XMapPosition, ow.YMatrixPosition * 32 + ow.YMapPosition));

            foreach (ScriptCommandContainer container in scripts.AllScripts.Concat(scripts.AllFunctions))
            {
                Dictionary<int, (int x, int z)> at = new Dictionary<int, (int x, int z)>(placed);
                foreach (ScriptCommand cmd in container.Commands ?? new List<ScriptCommand>())
                {
                    string bare = ScriptWalker.BareName(cmd), name = (cmd.Id != null ? legacyName(cmd.Id.Value) : null) ?? bare;
                    if (bare == "SetObjectEventPos") { at[Value(cmd, 0)] = (Value(cmd, 1), Value(cmd, 2)); continue; }
                    if (bare is "SetPosition" or "MovePersonFacing") { at[Value(cmd, 0)] = (Value(cmd, 1), Value(cmd, 3)); continue; }
                    if (name != "Movement") continue;
                    int who = Value(cmd, 0), movement = Value(cmd, 1);
                    if (!at.TryGetValue(who, out (int x, int z) p)) continue;
                    walk++;
                    foreach (FieldMovementStep step in FieldMovementScript.Parse(movements?.Invoke(movement) ?? Array.Empty<ScriptAction>()))
                    {
                        (int dx, int dz) = step.Facing switch
                        {
                            MoveFacing.Up => (0, -1), MoveFacing.Down => (0, 1), MoveFacing.Left => (-1, 0), _ => (1, 0),
                        };
                        for (int i = 0; i < step.Tiles; i++)
                        {
                            p = (p.x + dx, p.z + dz);
                            walked.Add(new Tile(p.x, p.z, (int)container.ManualUserID, who, dx, dz, walk));
                        }
                    }
                    at[who] = p;
                }
            }
            return walked;
        }

        private static int Value(ScriptCommand cmd, int param)
        {
            byte[] b = cmd?.CmdParams != null && param < cmd.CmdParams.Count ? cmd.CmdParams[param] : null;
            return b == null ? -1 : b.Length == 1 ? b[0] : b.Length == 2 ? BitConverter.ToUInt16(b, 0) : b.Length == 4 ? BitConverter.ToInt32(b, 0) : -1;
        }
    }
}
