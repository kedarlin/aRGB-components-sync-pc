using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ArgbSync.App.Views.Controls;

/// <summary>
/// A slider you can press anywhere and keep dragging, like a color bar. The standard one only drags from its thumb.
/// </summary>
public sealed class DragSlider : Slider
{
    private Track? _track;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _track = GetTemplateChild("PART_Track") as Track;
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_track is null || _track.Thumb.IsMouseOver || !CaptureMouse())
        {
            base.OnPreviewMouseLeftButtonDown(e);
            return;
        }
        Focus();
        MoveTo(e);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured) MoveTo(e);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (IsMouseCaptured) ReleaseMouseCapture();
        base.OnPreviewMouseLeftButtonUp(e);
    }

    private void MoveTo(MouseEventArgs e)
    {
        var value = _track!.ValueFromPoint(e.GetPosition(_track));
        if (!double.IsFinite(value)) return; // no width yet
        if (IsSnapToTickEnabled && TickFrequency > 0) value = Minimum + Math.Round((value - Minimum) / TickFrequency) * TickFrequency;
        // SetCurrentValue leaves the binding in place
        SetCurrentValue(ValueProperty, Math.Clamp(value, Minimum, Maximum));
    }
}
