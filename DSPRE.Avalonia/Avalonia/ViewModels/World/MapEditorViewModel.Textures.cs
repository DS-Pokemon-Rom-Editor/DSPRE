using System.Collections.Generic;
using System.IO;
using System.Linq;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    public partial class MapEditorViewModel
    {
        // Texture packs and the areas pointing at them wait here with the maps until Save.
        private PendingArchiveWrites _staged = new();
        private StagedTextures _textures;

        public ITextureStore Textures => _textures ??= new StagedTextures(this);

        private byte[] MapPack(int id) => id < 0 ? null : _staged.ReadMember(DirNames.MapTextures, id);

        private AreaData StagedArea(byte area)
            => area == _areaId && _area != null ? _area
             : _staged.Read(DirNames.AreaData, area) is byte[] bytes ? new AreaData(new MemoryStream(bytes)) : null;

        private AreaData AreaNow(byte area) => StagedArea(area) ?? new AreaData(area);

        // The area as the store holds it, not the copy open here.
        private DirNames? BuildingSet(int area) => area is >= 0 and <= byte.MaxValue ? AreaInStore((byte)area).BuildingModels : null;

        private AreaData AreaInStore(byte area)
            => _staged.Read(DirNames.AreaData, area) is byte[] bytes ? new AreaData(new MemoryStream(bytes)) : new AreaData(area);


        private sealed class StagedTextures : ITextureStore
        {
            private readonly MapEditorViewModel _editor;

            public StagedTextures(MapEditorViewModel editor) { _editor = editor; }

            public byte[] Pack(int pack) => _editor.MapPack(pack);

            public int PackOf(byte area) => _editor.AreaNow(area).MapTileset;

            public AreaData Area(byte area) => _editor.AreaNow(area);

            public int AddPack(byte[] bytes)
            {
                int pack = _editor._staged.Count(DirNames.MapTextures);
                _editor._staged.Change(step => step.Put(DirNames.MapTextures, pack, bytes));
                _editor.ForgetPictures();
                _editor.SyncTilesetsToArea();
                _editor.MarkDirty();
                return pack;
            }

            public void PutPack(int pack, byte[] bytes)
            {
                _editor._staged.Change(step => step.Put(DirNames.MapTextures, pack, bytes));
                _editor.ForgetPictures();
                _editor.MarkDirty();
            }

            public bool UsedOnlyBy(int pack, byte area) => PackOf(area) == pack && !_editor.SharedPack(pack, area);

            public void PointArea(byte area, int pack)
            {
                if (area == _editor._areaId && _editor._area != null)
                {
                    _editor._area.MapTileset = (ushort)pack;
                    _editor.StageArea();
                }
                else
                {
                    AreaData data = _editor.AreaNow(area);
                    data.MapTileset = (ushort)pack;
                    _editor._staged.Change(step => step.Put(DirNames.AreaData, area, data.ToByteArray()));
                }
                _editor.ForgetPictures();
                _editor.SyncTilesetsToArea();
                _editor.MarkDirty();
            }
        }
    }
}
