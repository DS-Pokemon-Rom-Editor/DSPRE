using System.Collections.Generic;
using DSPRE.ROMFiles;

namespace DSPRE.Graphics
{
    public readonly struct BattleAnimParticleRef
    {
        public readonly int DataNo;
        public readonly int EmitterNo;
        public readonly int Callback;
        public readonly int SepIndex;
        public readonly int SepCount;
        public BattleAnimParticleRef(int dataNo, int emitterNo, int callback, int sepIndex = 0, int sepCount = 1)
        { DataNo = dataNo; EmitterNo = emitterNo; Callback = callback; SepIndex = sepIndex; SepCount = sepCount; }
    }

    public static class BattleAnimParticles
    {
        /// <summary>Every emitter the script could create, by particle file, on any branch.</summary>
        public static void CollectEmitterUse(IReadOnlyList<WazaSeqCommand> cmds, WazaSeqVersion version, Dictionary<int, HashSet<int>> into)
        {
            Dictionary<int, HashSet<int>> slotFiles = new Dictionary<int, HashSet<int>>();
            List<(int Slot, int Emitter)> creates = new List<(int Slot, int Emitter)>();
            foreach (WazaSeqCommand c in cmds ?? (IReadOnlyList<WazaSeqCommand>)new List<WazaSeqCommand>())
            {
                int n = c.Args.Length;
                switch (BattleAnimCommands.Name(version, c.OpId))
                {
                    case "LoadParticleSystem" when n >= 2:
                        Bind(c.Args[0], c.Args[1]);
                        break;
                    case "LoadDebugParticleSystem" when n >= 3:
                        Bind(c.Args[0], c.Args[2]);
                        break;
                    case "CreateEmitter" when n >= 2:
                        creates.Add((c.Args[0], c.Args[1]));
                        break;
                    case "CreateEmitterEx" when n >= 4:
                        creates.Add((c.Args[0], c.Args[2]));
                        break;
                    case "CreateEmitterForMove" or "CreateEmitterForFriendlyFire" when n >= 3:
                        for (int k = 1; k < n - 1; k++) creates.Add((c.Args[0], c.Args[k]));
                        break;
                }
            }
            foreach ((int slot, int emitter) in creates)
            {
                if (!slotFiles.TryGetValue(slot, out HashSet<int> files)) continue;
                foreach (int file in files)
                {
                    if (!into.TryGetValue(file, out HashSet<int> used)) into[file] = used = new HashSet<int>();
                    used.Add(emitter);
                }
            }

            void Bind(int slot, int file)
            {
                if (!slotFiles.TryGetValue(slot, out HashSet<int> files)) slotFiles[slot] = files = new HashSet<int>();
                files.Add(file);
            }
        }

        public static List<BattleAnimParticleRef> Extract(IReadOnlyList<WazaSeqCommand> cmds, WazaSeqVersion version,
                                                    bool attackerIsOpponent = false)
        {
            Dictionary<int, int> slot = new Dictionary<int, int>();
            List<BattleAnimParticleRef> refs = new List<BattleAnimParticleRef>();
            if (cmds == null || cmds.Count == 0) return refs;

            Dictionary<int, int> wordToIndex = new Dictionary<int, int>();
            int[] wordPos = new int[cmds.Count];
            int wp = 0;
            for (int i = 0; i < cmds.Count; i++)
            {
                wordPos[i] = wp;
                wordToIndex[wp] = i;
                wp += 1 + cmds[i].Args.Length;
            }
            bool Jump(ref int pc, int argWord, int offset)
            {
                if (wordToIndex.TryGetValue(argWord + offset, out int idx)) { pc = idx; return true; }
                return false;
            }

            List<int> callStack = new List<int>();
            HashSet<int> visited = new HashSet<int>();
            int pc = 0, guard = 0;
            while (pc >= 0 && pc < cmds.Count && guard++ < 100000)
            {
                WazaSeqCommand c = cmds[pc];
                if (!visited.Add(pc) && callStack.Count == 0) break;
                int cur = pc;
                pc++;

                string name = BattleAnimCommands.Name(version, c.OpId);
                if (name == null) continue;
                int n = c.Args.Length;

                switch (name)
                {
                    case "End":
                        return refs;

                    case "Jump":
                        if (n >= 1) Jump(ref pc, wordPos[cur] + 1, c.Args[0]);
                        break;

                    case "JumpIfBattlerSide":
                        if (n >= 3)
                        {
                            bool checkedIsOpponent = c.Args[0] == 0 ? attackerIsOpponent : !attackerIsOpponent;
                            if (checkedIsOpponent) Jump(ref pc, wordPos[cur] + 3, c.Args[2]);
                            else Jump(ref pc, wordPos[cur] + 2, c.Args[1]);
                        }
                        break;

                    case "JumpByTurn":
                        if (n >= 1 && Jump(ref pc, wordPos[cur] + 1, c.Args[0])) break;
                        if (n >= 2) Jump(ref pc, wordPos[cur] + 2, c.Args[1]);
                        break;

                    case "Call":
                        if (n >= 1) { callStack.Add(pc); Jump(ref pc, wordPos[cur] + 1, c.Args[0]); }
                        break;
                    case "Return":
                        if (callStack.Count > 0) { pc = callStack[callStack.Count - 1]; callStack.RemoveAt(callStack.Count - 1); }
                        break;

                    case "LoadParticleSystem":
                    case "LoadDebugParticleSystem":
                        if (n >= 2) slot[c.Args[0]] = c.Args[1];
                        break;

                    case "CreateEmitter":
                        if (n >= 2 && slot.TryGetValue(c.Args[0], out int d0))
                            refs.Add(new BattleAnimParticleRef(d0, c.Args[1], n >= 3 ? c.Args[2] : 0));
                        break;

                    case "CreateEmitterEx":
                        if (n >= 4 && slot.TryGetValue(c.Args[0], out int d1))
                            refs.Add(new BattleAnimParticleRef(d1, c.Args[2], c.Args[3]));
                        break;

                    case "CreateEmitterForMove":
                    case "CreateEmitterForFriendlyFire":
                        if (n >= 3 && slot.TryGetValue(c.Args[0], out int d2))
                        {
                            int cb = c.Args[n - 1];
                            int count = n - 2;
                            for (int k = 0; k < count; k++)
                                refs.Add(new BattleAnimParticleRef(d2, c.Args[1 + k], cb, k, count));
                        }
                        break;
                }
            }
            return refs;
        }
    }
}
