using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.Graphics
{
    /// <summary>Another overworld that draws with the same texture file.</summary>
    public sealed record SharedOverworld(int Index, string Label);

    public partial class BtxEditorViewModel
    {
        private readonly Dictionary<uint, uint> _pendingTexture = new();
        private readonly Dictionary<uint, byte[]> _newTextureFiles = new();

        public ObservableCollection<SharedOverworld> SharedWith { get; } = new();

        private uint SelectedKey => _owKeys[_selectedIndex];

        private uint TextureOf(uint key) =>
            _pendingTexture.TryGetValue(key, out uint file) ? file : RomInfo.OverworldTable[key].spriteID;

        // HGSS rows for 3D objects still name texture 0, which the game never draws for them.
        private static bool Is3D(uint key) =>
            RomInfo.OverworldTable[key].spriteID == 0x3D3D || RomInfo.Ow3DSpriteDict?.ContainsKey(key) == true;

        private byte[] TextureBytes(uint file) =>
            _newTextureFiles.TryGetValue(file, out byte[] copy) ? copy : ArchiveMembers.ReadOrNull(DirNames.OWSprites, (int)file);

        public bool HasPicture => HasSelectedEntry && !Is3D(SelectedKey);
        public bool IsShared => SharedWith.Count > 0;

        public string WhyNotChangeTexture() => OverworldTableRows.WhyNotChangeTexture()
            ?? (HasSelectedEntry && _modifiedFiles.ContainsKey(SelectedKey) ? "Save or discard the picture change first" : null);

        public bool CanChangeTexture => HasPicture && WhyNotChangeTexture() == null;
        public string ChangeTextureNote => WhyNotChangeTexture();
        public bool CanCopyToNewFile => CanChangeTexture && IsShared;
        public string CopyToNewFileNote => WhyNotChangeTexture() ?? (IsShared ? "Only this overworld will use the copy" : "No other overworld uses this file");

        public bool CanEditPicture => HasPicture && _btxData != null && !_pendingTexture.ContainsKey(SelectedKey);
        public string EditPictureNote => !HasPicture ? "3D objects have no picture here"
            : HasSelectedEntry && _pendingTexture.ContainsKey(SelectedKey) ? "Save the texture file change first" : "PNG image";

        private int _lastTextureFile = -1;
        private int LastTextureFile => _lastTextureFile >= 0 ? _lastTextureFile
            : _lastTextureFile = (int)OverworldSpriteTableExpansion.AllocateNewMmodelSlot() - 1;
        public int TextureFileMaximum => _newTextureFiles.Count == 0 ? LastTextureFile : (int)_newTextureFiles.Keys.Max();

        public int TextureFile
        {
            get => HasPicture ? (int)TextureOf(SelectedKey) : 0;
            set
            {
                if (!CanChangeTexture || value < 0 || value == TextureFile) return;
                uint file = (uint)value;
                if (TextureBytes(file) == null)
                {
                    StatusText = $"Texture file {file} doesn't exist";
                    OnPropertyChanged();
                    return;
                }
                PointAt(SelectedKey, file);
            }
        }

        public void CopyToNewFile()
        {
            if (!CanCopyToNewFile || _btxData == null) return;
            uint file = (uint)TextureFileMaximum + 1;
            _newTextureFiles[file] = (byte[])_btxData.Clone();
            PointAt(SelectedKey, file);
            StatusText = $"Copied to texture file {file}";
        }

        private void PointAt(uint key, uint file)
        {
            if (file == RomInfo.OverworldTable[key].spriteID) _pendingTexture.Remove(key);
            else _pendingTexture[key] = file;
            OnPropertyChanged(nameof(HasUnsavedChanges));
            OnPropertyChanged(nameof(ModifiedCount));
            Edited();
            LoadEntry(_selectedIndex);
        }

        private bool SaveTexture(uint key)
        {
            if (!_pendingTexture.TryGetValue(key, out uint file)) return true;
            try
            {
                if (_newTextureFiles.TryGetValue(file, out byte[] bytes)) ArchiveMembers.Put(DirNames.OWSprites, (int)file, bytes);
                if (!OverworldTableRows.TrySetTexture(key, file, out string error)) return Fail("The texture file wasn't changed:\n" + error);
            }
            catch (System.Exception ex) when (ex is System.IO.IOException || ex is System.UnauthorizedAccessException)
            {
                return Fail("The texture file wasn't changed:\n" + ex.Message);
            }
            _newTextureFiles.Remove(file);
            _pendingTexture.Remove(key);
            _lastTextureFile = -1;
            RomInfo.ReadOWTable();
            return true;
        }

        private void RefreshPicture()
        {
            SharedWith.Clear();
            if (HasPicture)
            {
                uint key = SelectedKey, file = TextureOf(key);
                for (int i = 0; i < _owKeys.Count; i++)
                    if (_owKeys[i] != key && !Is3D(_owKeys[i]) && TextureOf(_owKeys[i]) == file)
                        SharedWith.Add(new SharedOverworld(i, OwEntries[i]));
            }
            foreach (string name in new[] { nameof(HasPicture), nameof(IsShared), nameof(TextureFile), nameof(TextureFileMaximum),
                         nameof(CanChangeTexture), nameof(ChangeTextureNote), nameof(CanCopyToNewFile), nameof(CopyToNewFileNote),
                         nameof(CanEditPicture), nameof(EditPictureNote) })
                OnPropertyChanged(name);
        }
    }
}
