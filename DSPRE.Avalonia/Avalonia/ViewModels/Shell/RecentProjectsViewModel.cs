using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using DSPRE.HgEngine;
using DSPRE.Resources;
using DSPRE.Tracking;

namespace DSPRE.Avalonia.ViewModels.Shell
{
    /// <summary>The recent projects the start panel lists, split into project folders and ROM files.</summary>
    public class RecentProjectsViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

        /// <summary>One recent entry: its own name first, since many projects sit in look-alike folders.</summary>
        public sealed class RecentEntry : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;

            public string Path { get; init; }
            public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/'));
            public string Where => System.IO.Path.GetDirectoryName(Path.TrimEnd('\\', '/')) ?? "";
            // Screen readers and UI automation read a row by this.
            public override string ToString() => Path;

            /// <summary>The name without the extracted folder's suffix. A ROM keeps its .nds, which tells the two apart.</summary>
            public string Title => Name.EndsWith(RomInfo.FolderSuffix, StringComparison.OrdinalIgnoreCase)
                ? Name[..^RomInfo.FolderSuffix.Length] : Name;
            /// <summary>"Platinum, English", or hg-engine for a checkout.</summary>
            public string Game { get; private set; }
            public Bitmap Icon { get; private set; }
            public bool Missing { get; private set; }

            /// <summary>Fills in the game, its icon and whether the project is still there.</summary>
            public async Task ReadAsync()
            {
                // Off the UI thread: a project on a network drive or in WSL can take seconds to answer.
                try { (Missing, Game, Icon) = await Task.Run(() => Read(Path)); }
                catch (Exception ex)
                {
                    AppLogger.Warn("Recent project not readable: " + ex.Message);
                    return;
                }
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
            }

            private static (bool Missing, string Game, Bitmap Icon) Read(string path)
            {
                if (File.Exists(path))
                    return (false, BaseRom.TryReadHeader(path, out string code, out int _) ? GameName(code) : null,
                        ImageConverter.ToAvaloniaBitmap(GameBanner.ReadRomIcon(path)));
                if (!Directory.Exists(path)) return (true, null, null);

                string checkout = HgEngineProject.CheckoutFor(path);
                string project = checkout == null ? path : System.IO.Path.Combine(checkout, HgEngineBase.DsRomDirName);
                string icon = System.IO.Path.Combine(project, "banner", "bitmap.png");
                return (false,
                    checkout != null ? "hg-engine" : GameName(YamlUtils.ReadGameCodeFromHeaderYaml(System.IO.Path.Combine(project, "header.yaml"))?.gamecode),
                    File.Exists(icon) ? new Bitmap(icon) : null);
            }

            private static string GameName(string code) => RomInfo.IsSupportedGameCode(code)
                ? $"{PokeDatabase.System.VersionsDict[code]}, {RomInfo.LanguageOfCode(code)}" : null;
        }

        /// <summary>Everything recent, last opened first.</summary>
        public ObservableCollection<RecentEntry> All { get; } = [];

        /// <summary>Extracted and hg-engine project folders.</summary>
        public ObservableCollection<RecentEntry> RecentFolders { get; } = new();
        /// <summary>ROM files, kept for extracting afresh, as when testing on a clean base ROM.</summary>
        public ObservableCollection<RecentEntry> RecentRoms { get; } = new();

        public bool HasRecents => RecentFolders.Count + RecentRoms.Count > 0;
        public bool HasRecentFolders => RecentFolders.Count > 0;
        public bool HasRecentRoms => RecentRoms.Count > 0;

        public RecentProjectsViewModel()
        {
            if (global::Avalonia.Controls.Design.IsDesignMode)
            {
                Add(@"C:\hacks\HeartGold (USA)_DSPRE_contents");
                Add(@"C:\hacks\HeartGold (USA).nds");
                return;
            }
            Reload();
        }

        /// <summary>Reads the list again from the settings, as after a project was opened or removed.</summary>
        public void Reload()
        {
            All.Clear();
            RecentFolders.Clear();
            RecentRoms.Clear();
            List<string> recents = SettingsManager.Settings?.RecentProjects;
            if (recents != null)
                foreach (string r in recents) Add(r);
            OnPropertyChanged(nameof(HasRecents));
            OnPropertyChanged(nameof(HasRecentFolders));
            OnPropertyChanged(nameof(HasRecentRoms));
        }

        private void Add(string path)
        {
            RecentEntry entry = new RecentEntry { Path = path };
            All.Add(entry);
            if (path.EndsWith(".nds", System.StringComparison.OrdinalIgnoreCase)) RecentRoms.Add(entry);
            else RecentFolders.Add(entry);
        }
    }
}
