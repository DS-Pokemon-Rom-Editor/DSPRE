using System.Linq;
using DSPRE.ROMFiles;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.World
{
    /// <summary>Texture packs and the pack of each area, held by the Map editor until Save.</summary>
    public interface ITextureStore
    {
        byte[] Pack(int pack);

        int PackOf(byte area);

        AreaData Area(byte area);

        int AddPack(byte[] bytes);

        void PointArea(byte area, int pack);

        void PutPack(int pack, byte[] bytes);

        bool UsedOnlyBy(int pack, byte area);
    }

    /// <summary>Writes at once, for windows without Save.</summary>
    public sealed class DiskTextureStore : ITextureStore
    {
        public static readonly DiskTextureStore Instance = new DiskTextureStore();

        public byte[] Pack(int pack) => pack < 0 ? null : ArchiveMembers.ReadOrNull(DirNames.MapTextures, pack);

        public int PackOf(byte area) => new AreaData(area).MapTileset;

        public AreaData Area(byte area) => new AreaData(area);

        public int AddPack(byte[] bytes)
        {
            int pack = ArchiveMembers.Count(DirNames.MapTextures);
            ArchiveMembers.Write(ArchiveMembers.PathOf(DirNames.MapTextures, pack), bytes);
            return pack;
        }

        public void PutPack(int pack, byte[] bytes) => ArchiveMembers.Write(ArchiveMembers.PathOf(DirNames.MapTextures, pack), bytes);

        public bool UsedOnlyBy(int pack, byte area)
            => PackOf(area) == pack && ArchiveMembers.Ids(DirNames.AreaData).All(i => i == area || PackOf((byte)i) != pack);

        public void PointArea(byte area, int pack)
        {
            AreaData data = new AreaData(area) { MapTileset = (ushort)pack };
            data.SaveToFileDefaultDir(area, showSuccessMessage: false);
            AppEvents.RaiseAreaDataSaved(this, area);
        }
    }
}
