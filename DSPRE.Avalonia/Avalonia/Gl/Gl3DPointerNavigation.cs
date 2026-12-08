using System;
using global::Avalonia;
using global::Avalonia.Controls;
using global::Avalonia.Input;

namespace DSPRE.Avalonia.Gl
{
    /// <summary>
    /// Mouse camera and picking for every 3D view, as in PDSMS: right-drag orbits, left and middle drag pan. Left acts first
    /// and pans only when painting or editing didn't take the press.
    /// </summary>
    public sealed class Gl3DPointerNavigation
    {
        private readonly Border _host;
        private readonly NsbmdGlControl _view;
        private Point? _lastPointer;
        private bool _orbiting;
        private bool _panning;
        private bool _painting;
        private int _dragAxis = -1;   // gizmo axis being dragged (0=X,1=Y,2=Z), -1 = none

        /// <summary>True while a tile-paint tool is active: the camera is fully locked (any button) and left-drag paints instead.</summary>
        public Func<bool> IsPaintModeActive;
        public Action<Point> PaintAt;

        /// <summary>True while 3D move-gizmo editing is active: left-press hit-tests the gizmo handle before falling back to picking.</summary>
        public Func<bool> IsEditModeActive;
        public Action BeginGizmoDrag;
        /// <summary>Gizmo axis (0=X,1=Y,2=Z) and the raw normalized-space drag delta along it (via <see cref="NsbmdGlControl.ScreenDragToAxis"/>); the caller applies its own model-scale division.</summary>
        public Action<int, float> NudgeAxis;
        public Action<Point> Pick;
        /// <summary>A left press and release that did not drag, outside the edit and paint modes.</summary>
        public Action<Point> Click;
        /// <summary>A click in edit mode that missed every handle.</summary>
        public Action<Point> PlaceAt;
        private Point? _clickStart, _placeStart;

        public Gl3DPointerNavigation(Border host, NsbmdGlControl view)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _host.Focusable = true;

            _host.PointerPressed += OnPressed;
            _host.PointerMoved += OnMoved;
            _host.PointerReleased += OnReleased;
            _host.PointerWheelChanged += (s, e) => _view.ZoomByWheel((float)e.Delta.Y);
        }

        private void OnPressed(object sender, PointerPressedEventArgs e)
        {
            PointerPoint pt = e.GetCurrentPoint(_host);
            _dragAxis = -1; _painting = false; _orbiting = false; _panning = false; _clickStart = null; _placeStart = null;

            if (IsPaintModeActive?.Invoke() == true)
            {
                if (pt.Properties.IsLeftButtonPressed) { _painting = true; PaintAt?.Invoke(pt.Position); }
                // any other button stays locked (no camera movement) while the paint tool is active
            }
            else if (pt.Properties.IsRightButtonPressed)
            {
                _orbiting = true;
            }
            else if (pt.Properties.IsMiddleButtonPressed)
            {
                _panning = true;
            }
            else if (pt.Properties.IsLeftButtonPressed)
            {
                if (IsEditModeActive?.Invoke() == true)
                {
                    int axis = _view.HitTestGizmoAxis((float)pt.Position.X, (float)pt.Position.Y);
                    if (axis >= 0) { _dragAxis = axis; BeginGizmoDrag?.Invoke(); }
                    else { Pick?.Invoke(pt.Position); _panning = true; _placeStart = pt.Position; }
                }
                else
                {
                    _panning = true;
                    _clickStart = pt.Position;
                }
            }

            _lastPointer = pt.Position;
            e.Pointer.Capture(_host);
            _host.Focus();
        }

        private void OnMoved(object sender, PointerEventArgs e)
        {
            if (_lastPointer is not Point last) return;
            Point p = e.GetPosition(_host);
            if (_clickStart is Point c && !Still(c, p)) _clickStart = null;
            if (_placeStart is Point s && !Still(s, p)) _placeStart = null;

            if (_painting) { PaintAt?.Invoke(p); _lastPointer = p; return; }
            if (IsPaintModeActive?.Invoke() == true) { _lastPointer = p; return; }   // camera locked while the paint tool is active

            if (_dragAxis >= 0)
            {
                float normDelta = _view.ScreenDragToAxis(_dragAxis, (float)(p.X - last.X), (float)(p.Y - last.Y));
                NudgeAxis?.Invoke(_dragAxis, normDelta);
            }
            else if (_orbiting) _view.OrbitByDrag((float)(p.X - last.X), (float)(p.Y - last.Y));
            else if (_panning) _view.PanByDrag((float)(p.X - last.X), (float)(p.Y - last.Y));

            _lastPointer = p;
        }

        private static bool Still(Point a, Point b) => Math.Abs(b.X - a.X) <= 3 && Math.Abs(b.Y - a.Y) <= 3;

        private void OnReleased(object sender, PointerReleasedEventArgs e)
        {
            Point end = e.GetPosition(_host);
            if (_clickStart is Point start && Still(start, end)) Click?.Invoke(end);
            if (_placeStart is Point place && Still(place, end)) PlaceAt?.Invoke(end);
            _clickStart = null; _placeStart = null;
            _lastPointer = null; _orbiting = false; _panning = false; _painting = false; _dragAxis = -1;
            e.Pointer.Capture(null);
        }
    }
}
