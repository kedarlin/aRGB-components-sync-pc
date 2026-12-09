using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArgbSync.Core.Lighting;

namespace ArgbSync.App.Views.Controls;

/// <summary>
/// A hue/whiteness wheel like vendor RGB apps use: the angle picks the hue (red at the top,
/// clockwise), and the distance from the center picks how white it is (white in the middle,
/// pure color at the edge). Drag with the mouse, or use the arrow keys.
/// </summary>
public sealed class ColorWheel : FrameworkElement
{
    public static readonly DependencyProperty HueProperty = DependencyProperty.Register(
        nameof(Hue), typeof(double), typeof(ColorWheel),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty WhitenessProperty = DependencyProperty.Register(
        nameof(Whiteness), typeof(double), typeof(ColorWheel),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    private const double ThumbRadius = 9;
    private WriteableBitmap? _wheel;
    private int _wheelPixels;

    public ColorWheel()
    {
        Focusable = true;
        FocusVisualStyle = null; // a focus ring is drawn around the thumb instead
        Cursor = Cursors.Cross;
    }

    public double Hue
    {
        get => (double)GetValue(HueProperty);
        set => SetValue(HueProperty, value);
    }

    public double Whiteness
    {
        get => (double)GetValue(WhitenessProperty);
        set => SetValue(WhitenessProperty, value);
    }

    private double Diameter => Math.Max(0, Math.Min(ActualWidth, ActualHeight) - 2 * ThumbRadius);
    private Point Center => new(ActualWidth / 2, ActualHeight / 2);

    protected override void OnRender(DrawingContext dc)
    {
        var diameter = Diameter;
        if (diameter <= 0) return;

        var pixels = (int)Math.Ceiling(diameter * VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (_wheel is null || _wheelPixels != pixels)
        {
            _wheel = DrawWheel(pixels);
            _wheelPixels = pixels;
        }
        var c = Center;
        dc.DrawImage(_wheel, new Rect(c.X - diameter / 2, c.Y - diameter / 2, diameter, diameter));

        // Thumb: filled with the picked color, white ring, thin dark outline so it shows on white too
        var thumb = ThumbPosition();
        var rgb = ColorMath.ToRgb(new ColorChoice(Hue, Whiteness));
        var fill = new SolidColorBrush(Color.FromRgb(rgb.R, rgb.G, rgb.B));
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)), 1), thumb, ThumbRadius + 1.5, ThumbRadius + 1.5);
        dc.DrawEllipse(fill, new Pen(Brushes.White, 2.5), thumb, ThumbRadius, ThumbRadius);
        if (IsKeyboardFocused)
        {
            var focus = TryFindResource("TextFillColorPrimaryBrush") as Brush ?? Brushes.White;
            dc.DrawEllipse(null, new Pen(focus, 1.5) { DashStyle = DashStyles.Dot }, thumb, ThumbRadius + 5, ThumbRadius + 5);
        }
    }

    private Point ThumbPosition()
    {
        var radius = Diameter / 2 * (1 - Math.Clamp(Whiteness, 0, 1));
        var angle = Hue * Math.PI / 180;
        var c = Center;
        return new Point(c.X + radius * Math.Sin(angle), c.Y - radius * Math.Cos(angle));
    }

    private static WriteableBitmap DrawWheel(int size)
    {
        var bitmap = new WriteableBitmap(size, size, 96, 96, PixelFormats.Pbgra32, null);
        var data = new byte[size * size * 4];
        var r = size / 2.0;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                double dx = x + 0.5 - r, dy = y + 0.5 - r;
                var dist = Math.Sqrt(dx * dx + dy * dy);
                var alpha = Math.Clamp(r - dist + 0.5, 0, 1); // soft edge instead of jaggies
                if (alpha <= 0) continue;
                var hue = Math.Atan2(dx, -dy) * 180 / Math.PI;
                var color = ColorMath.FromHsv(hue, Math.Min(1, dist / r), 1);
                var i = (y * size + x) * 4;
                data[i] = (byte)(color.B * alpha);
                data[i + 1] = (byte)(color.G * alpha);
                data[i + 2] = (byte)(color.R * alpha);
                data[i + 3] = (byte)(255 * alpha);
            }
        }
        bitmap.WritePixels(new Int32Rect(0, 0, size, size), data, size * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        CaptureMouse();
        PickAt(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured) PickAt(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    private void PickAt(Point p)
    {
        var radius = Diameter / 2;
        if (radius <= 0) return;
        var c = Center;
        double dx = p.X - c.X, dy = p.Y - c.Y;
        var dist = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / radius);
        if (dist > 0.001) Hue = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
        Whiteness = 1 - dist;
    }

    /// <summary>Left/Right turn the hue, Up/Down move toward the edge (more color) or center (whiter).</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 15 : 3;
        switch (e.Key)
        {
            case Key.Left: Hue = (Hue - step + 360) % 360; break;
            case Key.Right: Hue = (Hue + step) % 360; break;
            case Key.Up: Whiteness = Math.Max(0, Whiteness - step / 100.0); break;
            case Key.Down: Whiteness = Math.Min(1, Whiteness + step / 100.0); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ColorWheelPeer(this);

    /// <summary>Lets screen readers announce the picked color.</summary>
    private sealed class ColorWheelPeer(ColorWheel owner) : FrameworkElementAutomationPeer(owner), IValueProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string GetLocalizedControlTypeCore() => "color wheel";

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Value ? this : base.GetPattern(patternInterface);

        public bool IsReadOnly => false;

        public string Value
        {
            get
            {
                var rgb = ColorMath.ToRgb(new ColorChoice(owner.Hue, owner.Whiteness));
                return $"{ColorMath.ToHex(rgb)}, hue {owner.Hue:0}°, whiteness {owner.Whiteness:P0}";
            }
        }

        /// <summary>Accepts a hex color such as #FF8800.</summary>
        public void SetValue(string value)
        {
            var hex = value.Trim().TrimStart('#');
            if (hex.Length != 6 || !int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var n))
                throw new ArgumentException("Use a hex color such as #FF8800");
            var choice = ColorMath.ToChoice(new OpenRGB.NET.Color((byte)(n >> 16), (byte)(n >> 8), (byte)n));
            owner.Hue = choice.Hue;
            owner.Whiteness = choice.Whiteness;
        }
    }
}
