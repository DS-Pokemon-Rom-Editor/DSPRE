namespace DSPRE.Avalonia.Gating
{
    /// <summary>Editor parts, by the key their views use. Entry.Where names the editor.</summary>
    public abstract class HiddenFeatures : HiddenElement
    {
        protected HiddenFeatures(Condition when) : base(when)
        {
        }
    }
}
