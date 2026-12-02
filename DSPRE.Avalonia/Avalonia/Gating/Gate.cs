using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace DSPRE.Avalonia.Gating
{
    /// <summary>gating:Gate.Key="X" shows a control only while Gates shows X.</summary>
    public sealed class Gate : AvaloniaObject
    {
        public static readonly AttachedProperty<string> KeyProperty =
            AvaloniaProperty.RegisterAttached<Gate, Control, string>("Key");

        private static readonly List<WeakReference<Control>> Gated = new();

        static Gate()
        {
            KeyProperty.Changed.AddClassHandler<Control>((c, e) =>
            {
                if (e.OldValue == null) Gated.Add(new WeakReference<Control>(c));
                Gates.CheckKey(GetKey(c));
                Apply(c);
            });
            Gates.Changed += () => Dispatcher.UIThread.Post(ApplyAll);
        }

        private Gate()
        {
        }

        public static string GetKey(Control c) => c.GetValue(KeyProperty);

        public static void SetKey(Control c, string value) => c.SetValue(KeyProperty, value);

        private static void Apply(Control c) => c.IsVisible = Gates.Shows(GetKey(c));

        private static void ApplyAll()
        {
            Gated.RemoveAll(w => !w.TryGetTarget(out _));
            foreach (WeakReference<Control> w in Gated)
                if (w.TryGetTarget(out Control c)) Apply(c);
        }
    }
}
