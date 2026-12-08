using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace SE3D.Editor.Controls;

/// <summary>
/// Placeholder 3D viewport rendered with WPF drawing primitives.
/// Shows a perspective grid, axis gizmo and a wireframe cube that can be
/// orbited/zoomed with the mouse. Replaced by the native renderer in M1.
/// </summary>
public sealed class ViewportSurface : FrameworkElement
{
    private const int GridExtent = 12;      // grid lines each side
    private const float GridStep = 1.0f;

    private float _yaw = -0.62f;
    private float _pitch = 0.48f;
    private float _distance = 9.5f;

    private Point _lastMouse;
    private bool _orbiting;

    private static readonly Color Background = Color.FromRgb(0x1A, 0x1C, 0x20);
    private static readonly Color GridMinor = Color.FromRgb(0x2C, 0x30, 0x37);
    private static readonly Color GridMajor = Color.FromRgb(0x3B, 0x41, 0x4A);
    private static readonly Color AxisX = Color.FromRgb(0xD6, 0x5A, 0x6A);
    private static readonly Color AxisY = Color.FromRgb(0x6F, 0xC2, 0x6F);
    private static readonly Color AxisZ = Color.FromRgb(0x5A, 0x8F, 0xD6);
    private static readonly Color CubeStroke = Color.FromRgb(0x8F, 0xB8, 0xF0);

    public ViewportSurface()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = Cursors.Arrow;

        // Real frame-rate counter driven by the actual composition loop.
        CompositionTarget.Rendering += OnCompositionRendering;
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnCompositionRendering;
    }

    /// <summary>Raised roughly twice a second with the measured viewport frame rate.</summary>
    public event Action<double>? FpsUpdated;

    private long _frameTicks;
    private long _lastFpsTicks = Environment.TickCount64;
    private int _framesSinceSample;

    private void OnCompositionRendering(object? sender, EventArgs e)
    {
        _framesSinceSample++;
        _frameTicks = Environment.TickCount64;

        var elapsed = _frameTicks - _lastFpsTicks;
        if (elapsed < 500)
        {
            return;
        }

        var fps = _framesSinceSample * 1000.0 / elapsed;
        _framesSinceSample = 0;
        _lastFpsTicks = _frameTicks;
        FpsUpdated?.Invoke(fps);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 2 || h < 2)
        {
            return;
        }

        // Backdrop with a subtle vertical gradient.
        var bg = new LinearGradientBrush(
            Color.FromRgb(0x1C, 0x1F, 0x24), Background, 90.0);
        dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));

        var cx = w * 0.5;
        var cy = h * 0.5 + h * 0.06;

        var camera = new Camera(_yaw, _pitch, _distance);
        var scale = Math.Min(w, h) * 0.085;
        DrawGroundGrid(dc, camera, cx, cy, scale);
        DrawWorldAxes(dc, camera, cx, cy, scale);
        DrawCube(dc, camera, cx, cy, scale);
        DrawAxisGizmo(dc, w, h);
    }

    // --- geometry ---------------------------------------------------------

    private void DrawGroundGrid(DrawingContext dc, Camera cam, double cx, double cy, double scale)
    {
        var minor = new Pen(new SolidColorBrush(GridMinor), 1.0);
        var major = new Pen(new SolidColorBrush(GridMajor), 1.05);
        minor.Freeze();
        major.Freeze();

        Point? prev = null;
        for (int i = -GridExtent; i <= GridExtent; i++)
        {
            var t = i * GridStep;

            // Lines parallel to Z.
            var p0 = cam.Project(new Vec3(t, 0, -GridExtent * GridStep), cx, cy, scale);
            var p1 = cam.Project(new Vec3(t, 0, GridExtent * GridStep), cx, cy, scale);
            if (p0.HasValue && p1.HasValue)
                dc.DrawLine(i == 0 ? major : minor, p0.Value, p1.Value);

            // Lines parallel to X.
            p0 = cam.Project(new Vec3(-GridExtent * GridStep, 0, t), cx, cy, scale);
            p1 = cam.Project(new Vec3(GridExtent * GridStep, 0, t), cx, cy, scale);
            if (p0.HasValue && p1.HasValue)
                dc.DrawLine(i == 0 ? major : minor, p0.Value, p1.Value);
        }
        prev = null;
        _ = prev;
    }

    private void DrawWorldAxes(DrawingContext dc, Camera cam, double cx, double cy, double scale)
    {
        var len = 2.2f;
        DrawArrow(dc, cam, cx, cy, scale, Vec3.Zero, new Vec3(len, 0, 0), AxisX);
        DrawArrow(dc, cam, cx, cy, scale, Vec3.Zero, new Vec3(0, len, 0), AxisY);
        DrawArrow(dc, cam, cx, cy, scale, Vec3.Zero, new Vec3(0, 0, len), AxisZ);
    }

    private void DrawArrow(DrawingContext dc, Camera cam, double cx, double cy, double scale,
                           Vec3 from, Vec3 to, Color color)
    {
        var a = cam.Project(from, cx, cy, scale);
        var b = cam.Project(to, cx, cy, scale);
        if (!a.HasValue || !b.HasValue)
        {
            return;
        }

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, 1.6);
        pen.Freeze();
        dc.DrawLine(pen, a.Value, b.Value);

        // Round head.
        var head = new SolidColorBrush(color);
        head.Freeze();
        dc.DrawEllipse(head, null, b.Value, 2.6, 2.6);
    }

    private void DrawCube(DrawingContext dc, Camera cam, double cx, double cy, double scale)
    {
        var verts = new Vec3[]
        {
            new(-1, 0, -1), new(1, 0, -1), new(1, 2, -1), new(-1, 2, -1),
            new(-1, 0, 1),  new(1, 0, 1),  new(1, 2, 1),  new(-1, 2, 1),
        };
        var edges = new (int, int)[]
        {
            (0,1),(1,2),(2,3),(3,0),
            (4,5),(5,6),(6,7),(7,4),
            (0,4),(1,5),(2,6),(3,7),
        };

        var projected = new Point?[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            projected[i] = cam.Project(verts[i], cx, cy, scale);
        }

        var brush = new SolidColorBrush(CubeStroke);
        brush.Freeze();
        var pen = new Pen(brush, 1.2);
        pen.Freeze();

        foreach (var (a, b) in edges)
        {
            if (projected[a].HasValue && projected[b].HasValue)
            {
                dc.DrawLine(pen, projected[a]!.Value, projected[b]!.Value);
            }
        }

        // Selection outline accent at the base.
        var baseBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0x9A, 0xFF));
        baseBrush.Freeze();
        var basePen = new Pen(baseBrush, 1.6);
        basePen.Freeze();
        if (projected[0].HasValue && projected[1].HasValue &&
            projected[5].HasValue && projected[4].HasValue)
        {
            dc.DrawLine(basePen, projected[0]!.Value, projected[1]!.Value);
            dc.DrawLine(basePen, projected[1]!.Value, projected[5]!.Value);
            dc.DrawLine(basePen, projected[5]!.Value, projected[4]!.Value);
            dc.DrawLine(basePen, projected[4]!.Value, projected[0]!.Value);
        }
    }

    private void DrawAxisGizmo(DrawingContext dc, double w, double h)
    {
        var cam = new Camera(_yaw, _pitch, 10);
        var ox = w - 52;
        var oy = h - 52;
        var s = 34;

        Vec3 o = Vec3.Zero;
        DrawGizmoAxis(dc, cam, o, new Vec3(1, 0, 0), ox, oy, s, AxisX, "X");
        DrawGizmoAxis(dc, cam, o, new Vec3(0, 1, 0), ox, oy, s, AxisY, "Y");
        DrawGizmoAxis(dc, cam, o, new Vec3(0, 0, 1), ox, oy, s, AxisZ, "Z");
    }

    private static void DrawGizmoAxis(DrawingContext dc, Camera cam, Vec3 origin, Vec3 dir,
                                      double ox, double oy, double scale, Color color, string label)
    {
        var a = cam.Project(origin, ox, oy, scale);
        var b = cam.Project(dir, ox, oy, scale);
        if (!a.HasValue || !b.HasValue)
        {
            return;
        }

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, 1.6);
        pen.Freeze();
        dc.DrawLine(pen, a.Value, b.Value);

        var text = new FormattedText(label, System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 10.5, brush, 1.0);
        dc.DrawText(text, new Point(b.Value.X - 3, b.Value.Y - 12));
    }

    // --- interaction ------------------------------------------------------

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton == MouseButton.Middle ||
            (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers == ModifierKeys.Alt))
        {
            _orbiting = true;
            _lastMouse = e.GetPosition(this);
            CaptureMouse();
            Cursor = Cursors.SizeAll;
        }    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_orbiting)
        {
            return;
        }

        var p = e.GetPosition(this);
        _yaw -= (float)((p.X - _lastMouse.X) * 0.01);
        // Vertical orbit matches the native viewport: dragging down looks up.
        _pitch += (float)((p.Y - _lastMouse.Y) * 0.01);
        _pitch = Math.Clamp(_pitch, -1.4f, 1.4f);
        _lastMouse = p;
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_orbiting)
        {
            _orbiting = false;
            ReleaseMouseCapture();
            Cursor = Cursors.Arrow;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        _distance *= e.Delta > 0 ? 0.9f : 1.1f;
        _distance = Math.Clamp(_distance, 2.5f, 40f);
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    // --- camera -----------------------------------------------------------

    private readonly record struct Vec3(float X, float Y, float Z)
    {
        public static Vec3 Zero => new(0, 0, 0);
    }

    private sealed class Camera
    {
        private readonly float _yaw;
        private readonly float _pitch;
        private readonly float _distance;

        public Camera(float yaw, float pitch, float distance)
        {
            _yaw = yaw;
            _pitch = pitch;
            _distance = distance;
        }

        public Point? Project(Vec3 p, double cx, double cy, double scale)
        {
            // Rotate around Y then X.
            var cyaw = Math.Cos(_yaw);
            var syaw = Math.Sin(_yaw);
            var x1 = p.X * cyaw + p.Z * syaw;
            var z1 = -p.X * syaw + p.Z * cyaw;

            var cp = Math.Cos(_pitch);
            var sp = Math.Sin(_pitch);
            var y2 = p.Y * cp - z1 * sp;
            var z2 = p.Y * sp + z1 * cp;

            var depth = z2 + _distance;
            if (depth < 0.1)
            {
                return null;
            }

            var s = scale * _distance / depth;
            return new Point(cx + x1 * s, cy - y2 * s);
        }
    }
}
