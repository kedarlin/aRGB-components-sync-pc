using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ArgbSync.App.Views.Controls;

/// <summary>A border whose corners are cut off at an angle instead of rounded. Each corner of <see cref="Cut"/> has its own size.</summary>
public sealed class CutBorder : Decorator
{
    public static readonly DependencyProperty BackgroundProperty = Panel.BackgroundProperty.AddOwner(typeof(CutBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(CutBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CutProperty = DependencyProperty.Register(nameof(Cut), typeof(CornerRadius), typeof(CutBorder),
        new FrameworkPropertyMetadata(new CornerRadius(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(nameof(Padding), typeof(Thickness), typeof(CutBorder),
        new FrameworkPropertyMetadata(new Thickness(), FrameworkPropertyMetadataOptions.AffectsMeasure));

    public Brush? Background
    {
        get => (Brush?)GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public CornerRadius Cut
    {
        get => (CornerRadius)GetValue(CutProperty);
        set => SetValue(CutProperty, value);
    }

    public Thickness Padding
    {
        get => (Thickness)GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        double across = Padding.Left + Padding.Right, down = Padding.Top + Padding.Bottom;
        if (Child is null) return new Size(across, down);
        Child.Measure(new Size(Math.Max(0, constraint.Width - across), Math.Max(0, constraint.Height - down)));
        return new Size(Child.DesiredSize.Width + across, Child.DesiredSize.Height + down);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(Padding.Left, Padding.Top,
            Math.Max(0, arrangeSize.Width - Padding.Left - Padding.Right),
            Math.Max(0, arrangeSize.Height - Padding.Top - Padding.Bottom)));
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        // Half a pixel in, so the 1px outline stays inside and sharp
        const double e = 0.5;
        double r = ActualWidth - e, b = ActualHeight - e;
        if (r <= e || b <= e) return;

        var cut = Cut;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(e + cut.TopLeft, e), true, true);
            g.PolyLineTo(
            [
                new Point(r - cut.TopRight, e), new Point(r, e + cut.TopRight),
                new Point(r, b - cut.BottomRight), new Point(r - cut.BottomRight, b),
                new Point(e + cut.BottomLeft, b), new Point(e, b - cut.BottomLeft),
                new Point(e, e + cut.TopLeft),
            ], true, false);
        }
        shape.Freeze();
        dc.DrawGeometry(Background, Stroke is null ? null : new Pen(Stroke, 1), shape);
    }
}
