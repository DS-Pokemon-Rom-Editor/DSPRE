using System;
using global::Avalonia;
using global::Avalonia.Controls;

namespace DSPRE.Avalonia
{
    /// <summary>Windows sit at 0,0 until X11 places them.</summary>
    public static class CenterOnPlacedOwner
    {
        public static void Install()
        {
            if (!OperatingSystem.IsLinux()) return;
            Window.WindowOpenedEvent.AddClassHandler<Window>((owner, _) =>
            {
                if (owner.Position != default) return;
                EventHandler<PixelPointEventArgs> placed = null;
                placed = (_, _) =>
                {
                    owner.PositionChanged -= placed;
                    foreach (Window w in owner.OwnedWindows)
                        if (w.WindowStartupLocation == WindowStartupLocation.CenterOwner && w.IsVisible) w.Position = Centered(owner, w);
                };
                owner.PositionChanged += placed;
                owner.Closed += (_, _) => owner.PositionChanged -= placed;
            });
        }

        private static PixelPoint Centered(Window owner, Window w)
        {
            Size outer = owner.FrameSize ?? owner.Bounds.Size, inner = w.FrameSize ?? w.Bounds.Size;
            double width = outer.Width * owner.RenderScaling - inner.Width * w.RenderScaling;
            double height = outer.Height * owner.RenderScaling - inner.Height * w.RenderScaling;
            return new PixelPoint(owner.Position.X + (int)(width / 2), owner.Position.Y + (int)(height / 2));
        }
    }
}
