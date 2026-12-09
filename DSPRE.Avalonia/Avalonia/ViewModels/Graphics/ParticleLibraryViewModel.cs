using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using DSPRE.Avalonia.Data;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.Graphics
{
    /// <summary>One particle file, named by what the game uses it for.</summary>
    public sealed class ParticleFileRow
    {
        public string Category { get; init; }
        public string Name { get; init; }
        public string ArchiveName { get; init; }
        public int Index { get; init; }
        public int Emitters { get; init; }
        public int Textures { get; init; }
        public ArchiveFiles Source { get; init; }
        /// <summary>Seal bursts are drawn with the orthographic camera.</summary>
        public bool Orthographic { get; init; }

        public string Title => Name;
        public string Detail => $"{Category} · {ArchiveName} file {Index} · {Emitters} emitter{(Emitters == 1 ? "" : "s")}, {Textures} texture{(Textures == 1 ? "" : "s")}";
    }

    /// <summary>Lists every particle file in the game, grouped by what it is for.</summary>
    public sealed class ParticleLibraryViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        private bool Set<T>(ref T f, T v, [CallerMemberName] string n = null)
        {
            if (EqualityComparer<T>.Default.Equals(f, v)) return false;
            f = v; OnPropertyChanged(n); return true;
        }

        public const string Everything = "Everything";

        private readonly List<ParticleFileRow> _all = new();

        public ObservableCollection<ParticleFileRow> Shown { get; } = new();
        public ObservableCollection<string> Categories { get; } = new();

        public ParticleLibraryViewModel() { }

        /// <summary>Reads the archives. Slow, so call it off the UI thread.</summary>
        public void Gather()
        {
            if (Design.IsDesignMode) return;
            _all.Clear();
            try { GatherScripted(); } catch (Exception ex) { AppLogger.Error("Particle library, scripts: " + ex.Message); }
            try { GatherBall(); } catch (Exception ex) { AppLogger.Error("Particle library, ball particles: " + ex.Message); }
            try { GatherEncounter(); } catch (Exception ex) { AppLogger.Error("Particle library, battle intros: " + ex.Message); }
            try { GatherLoose(); } catch (Exception ex) { AppLogger.Error("Particle library, other archives: " + ex.Message); }
        }

        /// <summary>Call on the UI thread after Gather.</summary>
        public void Ready()
        {
            Categories.Clear();
            Categories.Add(Everything);
            foreach (string c in ParticleFileNames.Order)
                if (_all.Any(r => r.Category == c)) Categories.Add(c);
            _category = Everything;
            OnPropertyChanged(nameof(Category));
            Show();
        }

        private string _category = Everything;
        public string Category { get => _category; set { if (Set(ref _category, value ?? Everything)) Show(); } }

        private string _search = "";
        public string Search { get => _search; set { if (Set(ref _search, value ?? "")) Show(); } }

        private int _selectedIndex = -1;
        public int SelectedIndex
        {
            get => _selectedIndex;
            set { if (Set(ref _selectedIndex, value)) OnPropertyChanged(nameof(CanCopyToNewFile)); }
        }
        public ParticleFileRow Selected => _selectedIndex >= 0 && _selectedIndex < Shown.Count ? Shown[_selectedIndex] : null;

        public bool CanCopyToNewFile => Selected?.Source.Dir == DirNames.WazaParticle && Selected.Source.CanAppend;

        public ParticleFileRow CopyToNewFile()
        {
            ParticleFileRow from = Selected;
            if (!CanCopyToNewFile) return null;
            try
            {
                int id = from.Source.Append(from.Source.Get(from.Index));
                ParticleFileRow row = Added(from.Source, from.ArchiveName, id);
                if (_category != Everything && _category != row.Category) { _category = Everything; OnPropertyChanged(nameof(Category)); Show(); }
                SelectedIndex = Shown.IndexOf(row);
                StatusText = $"Copied file {from.Index} to file {id}.";
                return row;
            }
            catch (Exception ex) when (AppLogger.Noted("ParticleLibraryViewModel.CopyToNewFile", ex)) { StatusText = "Couldn't copy: " + ex.Message; return null; }
        }

        /// <summary>Lists new move particle files as they are saved, from any editor.</summary>
        public void Attach() => ArchiveMembers.Written += OnWritten;
        public void Detach() => ArchiveMembers.Written -= OnWritten;

        private void OnWritten(DirNames dir, int id, byte[] before, byte[] after)
        {
            if (dir != DirNames.WazaParticle || before != null) return;
            ParticleFileRow sibling = _all.FirstOrDefault(r => r.Source.Dir == DirNames.WazaParticle);
            if (sibling == null || _all.Any(r => r.Source.Dir == DirNames.WazaParticle && r.Index == id)) return;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => Added(sibling.Source, sibling.ArchiveName, id));
        }

        private ParticleFileRow Added(ArchiveFiles source, string archiveName, int id)
        {
            if (_all.FirstOrDefault(r => r.Source.Dir == DirNames.WazaParticle && r.Index == id) is { } known) return known;
            (int emitters, int textures) = Counts(source.Get(id));
            ParticleFileRow row = new ParticleFileRow
            {
                Category = ParticleFileNames.Unused, Name = $"Move particle file {id} (no move loads it)", Source = source,
                ArchiveName = archiveName, Index = id, Emitters = emitters, Textures = textures,
            };
            _all.Add(row);
            ParticleFileRow keep = Selected;
            Show();
            SelectedIndex = Shown.IndexOf(keep);
            return row;
        }

        private string _status = "";
        public string StatusText { get => _status; private set => Set(ref _status, value); }

        private void Show()
        {
            Shown.Clear();
            string want = _search.Trim();
            foreach (ParticleFileRow row in _all)
            {
                if (_category != Everything && row.Category != _category) continue;
                if (want.Length > 0 && row.Name.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0
                    && row.Index.ToString() != want) continue;
                Shown.Add(row);
            }
            SelectedIndex = Shown.Count > 0 ? 0 : -1;
            StatusText = $"{Shown.Count} of {_all.Count} particle files.";
        }

        // ── the sources ─────────────────────────────────────────────────────────────────────────────

        private static (int Emitters, int Textures) Counts(byte[] file)
            => file != null && file.Length >= 12 && file[0] == ' ' && file[1] == 'A' && file[2] == 'P' && file[3] == 'S'
                ? (file[8] | file[9] << 8, file[10] | file[11] << 8) : (-1, -1);

        private void Add(string category, string name, ArchiveFiles source, string archiveName, int index, byte[] file, bool orthographic = false)
        {
            (int emitters, int textures) = Counts(file);
            if (emitters < 0) return;
            _all.Add(new ParticleFileRow
            {
                Category = category, Name = name, Source = source, ArchiveName = archiveName, Index = index,
                Emitters = emitters, Textures = textures, Orthographic = orthographic,
            });
        }

        /// <summary>Move animations and effect scripts, named by the scripts that load each file.</summary>
        private void GatherScripted()
        {
            if (!GameDirs.ContainsKey(DirNames.WazaParticle)) return;
            WazaSeqVersion version = GameFamily switch
            {
                GameFamilies.DP => WazaSeqVersion.DP,
                GameFamilies.Plat => WazaSeqVersion.Plat,
                _ => WazaSeqVersion.HGSS,
            };
            Dictionary<int, List<int>> usedByMove = new Dictionary<int, List<int>>();
            Dictionary<int, List<int>> usedByEffect = new Dictionary<int, List<int>>();
            void Scan(DirNames dir, Dictionary<int, List<int>> into)
            {
                if (!GameDirs.ContainsKey(dir)) return;
                ScriptNarc narc = new ScriptNarc(dir);
                for (int i = 0; i < narc.Count; i++)
                {
                    List<WazaSeqCommand> cmds;
                    try { cmds = BattleAnimScript.Parse(narc.Get(i), version); } catch (Exception ex) { AppLogger.WarnOnce("ParticleLibraryViewModel.GatherScripted", ex); continue; }
                    foreach (WazaSeqCommand c in cmds)
                    {
                        string op = BattleAnimCommands.Name(version, c.OpId);
                        // The extended load names the archive before the file.
                        int at = op == "LoadDebugParticleSystem" ? 2 : op == "LoadParticleSystem" ? 1 : -1;
                        if (at < 0 || c.Args.Length <= at) continue;
                        if (!into.TryGetValue(c.Args[at], out List<int> list)) into[c.Args[at]] = list = new List<int>();
                        if (!list.Contains(i)) list.Add(i);
                    }
                }
            }
            Scan(DirNames.WazaEffectScripts, usedByMove);
            Scan(DirNames.WazaEffectSub, usedByEffect);

            string[] moves;
            try { moves = GetAttackNames(); } catch (Exception ex) { AppLogger.WarnOnce("ParticleLibraryViewModel.GatherScripted", ex); moves = Array.Empty<string>(); }
            string MoveName(int i) => i > 0 && i < moves.Length && !string.IsNullOrWhiteSpace(moves[i]) ? moves[i].Trim() : $"Move {i}";

            ArchiveFiles source = ArchiveFiles.Mapped(DirNames.WazaParticle);
            ScriptNarc particles = new ScriptNarc(DirNames.WazaParticle);
            for (int f = 0; f < particles.Count; f++)
            {
                byte[] file = particles.Get(f);
                // The leading files belong to battle code and effect scripts, whatever move happens to reuse one.
                if (ParticleFileNames.MoveArchive(GameFamily, f) is { } fixedName)
                    Add(fixedName.Category, fixedName.Name, source, "Move particles", f, file);
                else if (usedByMove.TryGetValue(f, out List<int> byMoves))
                {
                    List<string> names = byMoves.Select(MoveName).ToList();
                    string name = names.Count <= 3 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more";
                    Add(ParticleFileNames.Moves, name, source, "Move particles", f, file);
                }
                else if (usedByEffect.TryGetValue(f, out List<int> byEffects))
                    Add(ParticleFileNames.BattleEffects, "Battle effect " + string.Join(", ", byEffects), source, "Move particles", f, file);
                else
                    Add(ParticleFileNames.Unused, $"Move particle file {f} (no move loads it)", source, "Move particles", f, file);
            }
        }

        /// <summary>Seals, the burst each ball opens with, and whatever else the ball archive holds.</summary>
        private void GatherBall()
        {
            if (!GameDirs.ContainsKey(DirNames.BallParticles)) return;
            ArchiveFiles source = ArchiveFiles.Mapped(DirNames.BallParticles);
            ScriptNarc narc = new ScriptNarc(DirNames.BallParticles);
            Dictionary<int, (string Category, string Name, bool Ortho)> named = new Dictionary<int, (string Category, string Name, bool Ortho)>();
            foreach (BallSeal seal in BallSeals.Read())
                if (seal != null) named[seal.Particle] = (ParticleFileNames.Seals, "Seal: " + seal.Name, true);
            Dictionary<int, string> ballNames = new Dictionary<int, string>();
            foreach ((int ball, string name) in SendOutGraphics.Balls())
            {
                ballNames[ball] = name;
                int entry = SendOutGraphics.BurstEntry(ball);
                if (!named.ContainsKey(entry)) named[entry] = (ParticleFileNames.Balls, name + " opening", false);
            }
            for (int f = 0; f < narc.Count; f++)
            {
                (string category, string name, bool ortho) = named.TryGetValue(f, out (string Category, string Name, bool Ortho) n) ? n
                    : ParticleFileNames.BallArchive(GameFamily, f, ballNames) is { } b ? (b.Category, b.Name, false)
                    : (ParticleFileNames.Other, $"Ball particle file {f}", false);
                Add(category, name, source, "Ball particles", f, narc.Get(f), ortho);
            }
        }

        /// <summary>
        /// The battle intro archive is edited unpacked by the VS intro editor, so its particle files are read and
        /// written through the same unpacked copy; a loose copy would be overwritten when the ROM is saved.
        /// </summary>
        private void GatherEncounter()
        {
            if (!GameDirs.TryGetValue(DirNames.EncounterEffectGraphics, out (string packedDir, string unpackedDir) dirs)) return;
            ArchiveFiles source = ArchiveFiles.Mapped(DirNames.EncounterEffectGraphics);
            ScriptNarc narc = new ScriptNarc(DirNames.EncounterEffectGraphics);
            string relative = string.IsNullOrEmpty(DataPath) ? dirs.packedDir : ProjectPaths.RelativeKey(DataPath, dirs.packedDir);
            for (int f = 0; f < narc.Count; f++)
            {
                (string category, string name) = ParticleFileNames.Loose(GameFamily, relative, f);
                Add(category, name, source, relative, f, narc.Get(f));
            }
        }

        /// <summary>Unmapped archives that hold particle files.</summary>
        private void GatherLoose()
        {
            foreach (ArchiveFiles source in ArchiveFiles.Unmapped(DataPath))
            {
                string relative = source.Name;
                int count;
                try { count = source.Count; } catch (Exception ex) { AppLogger.WarnOnce("ParticleLibraryViewModel.GatherLoose", ex); continue; }
                for (int f = 0; f < count; f++)
                {
                    byte[] file;
                    try { file = source.Get(f); } catch (Exception ex) { AppLogger.WarnOnce("ParticleLibraryViewModel.GatherLoose", ex); continue; }
                    (string category, string name) = ParticleFileNames.Loose(GameFamily, relative, f);
                    Add(category, name, source, relative, f, file);
                }
            }
        }
    }
}
