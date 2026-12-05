using Avalonia;
using Avalonia.Controls.Primitives;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using System;

namespace DSPRE.Avalonia.Views.Controls
{
    // AvaloniaEdit 12.0.0 freezes drag-selecting past a long line (its issue 606); MakeVisible clamps.
    public class CodeEditor : TextEditor
    {
        public CodeEditor() : base(new CodeTextArea()) { }

        protected override Type StyleKeyOverride => typeof(TextEditor);

        private sealed class CodeTextArea : TextArea
        {
            public CodeTextArea() : base(new ClampedTextView()) { }

            protected override Type StyleKeyOverride => typeof(TextArea);
        }

        private sealed class ClampedTextView : TextView
        {
            public override void MakeVisible(Rect rectangle)
            {
                IScrollable scroll = this;
                double width = Math.Max(scroll.Extent.Width, scroll.Viewport.Width);
                double height = Math.Max(scroll.Extent.Height, scroll.Viewport.Height);
                double right = Math.Min(rectangle.Right, width), bottom = Math.Min(rectangle.Bottom, height);
                double left = Math.Min(rectangle.X, right), top = Math.Min(rectangle.Y, bottom);
                base.MakeVisible(new Rect(left, top, right - left, bottom - top));
            }
        }
    }
}
