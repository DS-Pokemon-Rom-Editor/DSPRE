using System.Collections.Generic;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Screens
{
    /// <summary>HeartGold's colour cycle on a move background (Thunderous Kick).</summary>
    public sealed class BattleBgColourCycle
    {
        public const int SwitchFlag = 0x80;

        private static readonly Dictionary<int, int> DataFiles = new()
        {
            [0] = 0, [1] = 0, [3] = 0, [5] = 0, [4] = 2, [19] = 4, [53] = 6, [52] = 8, [22] = 10, [58] = 12,
            [28] = 14, [29] = 16, [17] = 18, [14] = 20, [2] = 22, [11] = 24, [57] = 26, [7] = 28, [44] = 30,
        };
        private const int RowsEnd = 0xFF, WaitsAt = 128, WaitsEnd = 0xFF98;

        private readonly ushort[][] _rows;
        private readonly List<int> _order = new(), _waits = new();
        private int _step, _timer = 255;

        public ushort[] Colours { get; private set; }

        private BattleBgColourCycle(ushort[][] rows) { _rows = rows; }

        public static BattleBgColourCycle Load(int bgId)
        {
            if (GameFamily != GameFamilies.HGSS) return null;
            ScriptNarc narc = new ScriptNarc(DirNames.BattleBgPlanm);
            if (!narc.Available) return null;
            int file = DataFiles.TryGetValue(bgId, out int f) ? f : 0;
            byte[] data = NitroBgCodec.Inflate(narc.Get(file));
            byte[] nclr = NitroBgCodec.Inflate(narc.Get(file + 1));
            if (data == null || nclr == null || data.Length < WaitsAt) return null;
            BattleBgColourCycle cycle = new BattleBgColourCycle(NitroBgCodec.ReadColourRows(nclr));
            for (int i = 0; i < WaitsAt && data[i] != RowsEnd; i++) cycle._order.Add(data[i]);
            for (int at = WaitsAt; at + 1 < data.Length && cycle._waits.Count < cycle._order.Count; at += 2)
            {
                int wait = NitroBgCodec.U16(data, at);
                if (wait == WaitsEnd) break;
                cycle._waits.Add(wait);
            }
            return cycle._order.Count > 0 && cycle._waits.Count == cycle._order.Count ? cycle : null;
        }

        public bool Step()
        {
            if (_timer < _waits[_step] - 2) { _timer++; return false; }
            int row = _order[_step];
            Colours = row < _rows.Length ? _rows[row] : null;
            _timer = 0;
            _step = _step >= _order.Count - 1 ? 0 : _step + 1;
            return Colours != null;
        }
    }
}
