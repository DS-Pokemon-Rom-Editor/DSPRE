namespace DSPRE.Avalonia.Gating
{
    /// <summary>Editors and menus by window class or menu name. Where names their menu.</summary>
    public abstract class HiddenEditors : HiddenElement
    {
        protected HiddenEditors(Condition when) : base(when)
        {
        }

        public string WhyHidden(string name) => When.WhyHidden(name);
    }
}
