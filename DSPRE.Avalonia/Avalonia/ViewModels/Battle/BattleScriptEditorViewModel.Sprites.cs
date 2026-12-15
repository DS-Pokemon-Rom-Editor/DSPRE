using System;
using System.Collections.Generic;
using System.Linq;
using DSPRE.Avalonia.ViewModels.Pokemon;
using DSPRE.Graphics;
using DSPRE.HgEngine;
using global::Avalonia.Media.Imaging;
using static DSPRE.RomInfo;

namespace DSPRE.Avalonia.ViewModels.Battle
{
    public sealed partial class BattleScriptEditorViewModel
    {
        private const int OwnSprite = -1, DollSprite = 2, TurnedSprite = 3;
        private readonly int[] _shownSprite = { OwnSprite, OwnSprite };
        private readonly Dictionary<(int Species, bool Back), Picture?> _spritePictures = new();

        private readonly record struct Picture(byte[] Rgba, int Width, int Height, double Left, double Top);

        private static readonly int[] NoSwaps = { OwnSprite, OwnSprite };

        private void ShowSpriteSwaps(int[] swaps)
        {
            for (int side = 0; side < 2; side++)
                if (swaps[side] != _shownSprite[side]) ShowSprite(side, swaps[side]);
        }

        private void ShowSprite(int side, int swap)
        {
            _shownSprite[side] = swap;
            Picture? picture = swap switch
            {
                OwnSprite => OwnPicture(side),
                DollSprite => DollPicture(side),
                TurnedSprite => SpeciesPicture(_gaugeSpeciesId, side, back: side != 0),
                _ => SpeciesPicture(SwappedSpecies(), side, back: side == 0),
            };
            if (picture is not Picture p) return;
            if (side == 0) _compositor.SetPlayer(p.Rgba, p.Width, p.Height, (int)p.Left, (int)p.Top);
            else _compositor.SetOpponent(p.Rgba, p.Width, p.Height, (int)p.Left, (int)p.Top);
        }

        // Both sides share a species, so a form change swaps in the new form.
        private int SwappedSpecies()
        {
            if (!HgEngineFormChanges.IsAnimation(EntryIdAt(_fileIndex))) return _gaugeSpeciesId;
            int form = HgEngineFormChanges.FormAfter(_gaugeSpeciesId);
            return form > 0 ? HgEngineFormRegistry.ResolveFormSpecies(_gaugeSpeciesId, form) : _gaugeSpeciesId;
        }

        private Picture? OwnPicture(int side)
        {
            Bitmap bitmap = side == 0 ? PlayerSprite : OpponentSprite;
            if (bitmap == null) return null;
            (byte[] rgba, int w, int h) = ToRgba(bitmap);
            return new Picture(rgba, w, h, side == 0 ? PlayerLeft : OpponentLeft, side == 0 ? PlayerTop : OpponentTop);
        }

        private Picture? SpeciesPicture(int species, int side, bool back)
        {
            if (!_spritePictures.TryGetValue((species, back), out Picture? picture))
            {
                PokemonSpriteEditorViewModel sv = new PokemonSpriteEditorViewModel(true);
                sv.LoadMon(species);
                BattleDisplayEditorViewModel bd = new BattleDisplayEditorViewModel(sv);
                bd.LoadMon(species);
                bd.Detach();
                Bitmap bitmap = back ? bd.PlayerSprite ?? sv.BattleBackM?.FirstOrDefault() : bd.OpponentSprite ?? sv.BattleFrontM?.FirstOrDefault();
                picture = null;
                if (bitmap != null)
                {
                    (byte[] rgba, int w, int h) = ToRgba(bitmap);
                    picture = new Picture(rgba, w, h, back ? bd.PlayerLeft : bd.OpponentLeft, back ? bd.PlayerTop : bd.OpponentTop);
                }
                _spritePictures[(species, back)] = picture;
            }
            if (picture is not Picture p) return null;
            return back == (side == 0) ? p : p with { Left = side == 0 ? PlayerLeft : OpponentLeft, Top = side == 0 ? PlayerTop : OpponentTop };
        }

        private static Picture? DollPicture(int side)
        {
            AlternateFormSprites.Form doll = AlternateFormSprites.SubstituteDoll();
            GraphicAssets.Archive other = GraphicAssets.All.First(a => a.Dir == DirNames.OtherPokemonBattleSprites);
            bool back = side == 0;
            GraphicAssets.Preview p = GraphicAssets.Render(other, back ? doll.BackSpriteIndex : doll.FrontSpriteIndex, paletteIndex: doll.NormalPaletteIndex);
            if (p?.Rgba == null) return null;
            byte[] height = new ScriptNarc(DirNames.PokeHeightForms).Get(back
                ? AlternateFormSprites.SubstituteDollBackHeight : AlternateFormSprites.SubstituteDollFrontHeight);
            int h = height is { Length: > 0 } ? (sbyte)height[0] : 0;
            return back
                ? new Picture(p.Rgba, p.Width, p.Height, BattleDisplayEditorViewModel.PlainBackLeft, BattleDisplayEditorViewModel.PlainBackTop(h))
                : new Picture(p.Rgba, p.Width, p.Height, BattleDisplayEditorViewModel.PlainFrontLeft, BattleDisplayEditorViewModel.PlainFrontTop(h));
        }
    }
}
