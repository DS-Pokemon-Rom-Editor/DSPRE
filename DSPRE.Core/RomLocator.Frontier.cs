using static DSPRE.RomInfo;

namespace DSPRE
{
    public static partial class RomLocator
    {
        // The row count compare is 10 bytes before each pointer.
        private static Spot FrontierClassOverworldsPointer(GameVersions game, GameLanguages language, int revision) => game switch
        {
            GameVersions.Diamond => language switch
            {
                GameLanguages.English => Ov(6, 0xAC44),
                GameLanguages.Japanese => Ov(6, 0xBB40),
                GameLanguages.French or GameLanguages.German or GameLanguages.Italian or GameLanguages.Spanish or GameLanguages.Korean => Ov(6, 0xABEC),
                _ => null,
            },
            GameVersions.Pearl => language switch
            {
                GameLanguages.English => Ov(6, 0xAC50),
                GameLanguages.Japanese => Ov(6, 0xBB40),
                GameLanguages.French or GameLanguages.German or GameLanguages.Italian or GameLanguages.Spanish or GameLanguages.Korean => Ov(6, 0xABF8),
                _ => null,
            },
            GameVersions.Platinum => Ov(104, 0x44C),
            GameVersions.HeartGold or GameVersions.SoulSilver => Ov(80, 0x44C),
            _ => null,
        };

        private static Spot TowerClassOverworldsPointer(GameVersions game, GameLanguages language, int revision) => game switch
        {
            GameVersions.Platinum => language switch
            {
                GameLanguages.English => Arm9(0x4AFBC),
                GameLanguages.Japanese => Arm9(0x4A898),
                GameLanguages.Korean => Arm9(0x4B4B0),   // unverified dump
                GameLanguages.French or GameLanguages.German or GameLanguages.Italian or GameLanguages.Spanish => Arm9(0x4B060),
                _ => null,
            },
            GameVersions.HeartGold => language switch
            {
                GameLanguages.Japanese => Arm9(0x4B09C),
                GameLanguages.Korean => Arm9(0x4B704),
                GameLanguages.Spanish => Arm9(0x4B600),   // measured on a dump that is not a known good dump
                GameLanguages.English or GameLanguages.French or GameLanguages.German or GameLanguages.Italian => Arm9(0x4B608),
                _ => null,
            },
            GameVersions.SoulSilver => language switch
            {
                GameLanguages.Japanese => Arm9(0x4B09C),
                GameLanguages.Korean => Arm9(0x4B6FC),
                GameLanguages.English or GameLanguages.French or GameLanguages.German or GameLanguages.Italian or GameLanguages.Spanish => Arm9(0x4B608),
                _ => null,
            },
            _ => null,
        };
    }
}
