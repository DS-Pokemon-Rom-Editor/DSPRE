using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using DSPRE.Avalonia.ViewModels.Shell;
using Xunit;

namespace DSPRE.Tests.Editors
{
    public class RecentProjectsTests : IDisposable
    {
        private const int BannerAt = 0x400;
        private readonly string _folder = Directory.CreateTempSubdirectory("dspre-recents").FullName;

        public void Dispose() => Directory.Delete(_folder, true);

        // A .nds holding only what the recent list reads: game code and banner pointer.
        private string Rom(string name, string code, byte[] banner = null)
        {
            byte[] rom = new byte[BannerAt + (banner?.Length ?? 0)];
            Encoding.ASCII.GetBytes(code).CopyTo(rom, 0x0C);
            if (banner != null)
            {
                BitConverter.GetBytes(BannerAt).CopyTo(rom, 0x68);
                banner.CopyTo(rom, BannerAt);
            }
            string path = Path.Combine(_folder, name);
            using FileStream file = File.Create(path);
            file.Write(rom);
            return path;
        }

        [Fact]
        public async Task An_extracted_folder_is_named_after_its_rom_and_game()
        {
            string folder = Directory.CreateDirectory(Path.Combine(_folder, "My hack" + RomInfo.FolderSuffix)).FullName;
            File.WriteAllText(Path.Combine(folder, "header.yaml"), "gamecode: ADAD\nrom_version: 5\n");

            RecentProjectsViewModel.RecentEntry entry = new() { Path = folder };
            await entry.ReadAsync();

            Assert.Equal("My hack", entry.Title);
            Assert.Equal("Diamond, German", entry.Game);
            Assert.False(entry.Missing);
        }

        [Fact]
        public async Task A_deleted_project_is_marked_missing()
        {
            RecentProjectsViewModel.RecentEntry entry = new() { Path = Path.Combine(_folder, "gone.nds") };
            await entry.ReadAsync();

            Assert.True(entry.Missing);
        }

        [Fact]
        public void The_icon_is_read_through_the_roms_banner_pointer()
        {
            byte[] banner = new byte[0x840];
            banner[0x20] = 0x21;               // first two pixels: palette slots 1 and 2
            banner[0x222] = 0x1F;              // slot 1: red
            banner[0x225] = 0x7C;              // slot 2: blue

            RawImage icon = GameBanner.ReadRomIcon(Rom("icon.nds", "CPUE", banner));

            Assert.Equal((0, 0, 248, 255), Pixel(icon, 0, 0));
            Assert.Equal((248, 0, 0, 255), Pixel(icon, 1, 0));
            Assert.Equal(0, Pixel(icon, 2, 0).A);
            Assert.Null(GameBanner.ReadRomIcon(Rom("bare.nds", "CPUE")));
        }

        private static (int B, int G, int R, int A) Pixel(RawImage image, int x, int y)
        {
            int at = y * image.Stride + x * 4;
            return (image.Bgra[at], image.Bgra[at + 1], image.Bgra[at + 2], image.Bgra[at + 3]);
        }
    }
}
