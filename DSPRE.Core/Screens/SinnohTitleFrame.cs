namespace DSPRE.Screens
{
    /// <summary>The DP or Platinum top title screen; Platinum blends two borders at 10/10.</summary>
    public sealed class SinnohTitleFrame
    {
        private const int BlendWeight = 10;

        private readonly short[] _border, _overBorder, _logo;
        private readonly ushort[] _borderColours, _logoColours;

        public SinnohTitleFrame(short[] border, short[] overBorder, short[] logo, ushort[] borderColours, ushort[] logoColours)
        {
            (_border, _overBorder, _logo) = (border, overBorder, logo);
            (_borderColours, _logoColours) = (borderColours, logoColours);
        }

        public byte[] Render()
        {
            byte[] rgba = new byte[TitleScreenFrame.Width * TitleScreenFrame.Height * 4];
            for (int i = 0; i < TitleScreenFrame.Width * TitleScreenFrame.Height; i++)
            {
                short logo = TitleScreenFrame.Slot(_logo, i), under = TitleScreenFrame.Slot(_border, i), over = TitleScreenFrame.Slot(_overBorder, i);
                int shown;
                if (logo > 0) shown = TitleScreenFrame.Six(TitleScreenFrame.Colour(_logoColours, logo));
                else if (over > 0 && under >= 0)
                    shown = TitleScreenFrame.Blend(TitleScreenFrame.Colour(_borderColours, over), TitleScreenFrame.Colour(_borderColours, under), BlendWeight, BlendWeight);
                else shown = TitleScreenFrame.Six(TitleScreenFrame.Colour(_borderColours, over > 0 ? over : under >= 0 ? under : 0));
                TitleScreenFrame.PutSix(rgba, i, shown);
            }
            return rgba;
        }
    }
}
