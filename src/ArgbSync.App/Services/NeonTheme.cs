using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using ArgbSync.Core.Lighting;
using CommunityToolkit.Mvvm.ComponentModel;
using Wpf.Ui.Appearance;
using RgbColor = OpenRGB.NET.Color;

namespace ArgbSync.App.Services;

/// <summary>The app's accent, which follows the color of the lights. Use it in XAML with <see cref="NeonExtension"/>.</summary>
public sealed partial class NeonTheme : ObservableObject
{
    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(300);

    private readonly DispatcherTimer _settle;
    private RgbColor _color = new(255, 0, 255);
    private RgbColor _background = new(8, 8, 12);

    private NeonTheme()
    {
        _settle = new DispatcherTimer { Interval = SettleDelay };
        _settle.Tick += (_, _) => ApplyToStandardControls();
        Refresh();
    }

    public static NeonTheme Current { get; } = new();

    /// <summary>The lights' color, for filled buttons and bars.</summary>
    [ObservableProperty]
    public partial Brush Fill { get; private set; }

    /// <summary>Text on top of <see cref="Fill"/>.</summary>
    [ObservableProperty]
    public partial Brush OnFill { get; private set; }

    /// <summary>The lights' color made readable, for text, outlines and sliders.</summary>
    [ObservableProperty]
    public partial Brush Text { get; private set; }

    public RgbColor Color => _color;

    /// <param name="settled">
    /// False while the color keeps moving on its own (the rainbow effects): the standard Windows controls are
    /// then left alone, because recoloring them refreshes the whole window.
    /// </param>
    public void SetColor(RgbColor color, bool settled = true)
    {
        if (settled)
        {
            _settle.Stop();
            _settle.Start();
        }
        if (color == _color) return;
        _color = color;
        Refresh();
    }

    public void SetBackground(RgbColor background)
    {
        _background = background;
        Refresh();
        ApplyToStandardControls();
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Fill), nameof(OnFill), nameof(Text))]
    private void Refresh()
    {
        var palette = AccentPalette.From(_color, _background);
        Fill = ToBrush(palette.Fill);
        OnFill = ToBrush(palette.OnFill);
        Text = ToBrush(palette.Text);
    }

    /// <summary>The boxes, lists and menus that keep their Windows look still take the accent.</summary>
    private void ApplyToStandardControls()
    {
        _settle.Stop();
        ApplicationAccentColorManager.Apply(((SolidColorBrush)Text).Color, ApplicationThemeManager.GetAppTheme());
    }

    private static SolidColorBrush ToBrush(RgbColor c)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Shorthand for binding to <see cref="NeonTheme"/>: <c>{services:Neon Fill}</c>. A binding rather than a
/// resource, because the color can change many times a second and replacing a resource refreshes every control.
/// </summary>
public sealed class NeonExtension : Binding
{
    public NeonExtension(string path) : base(path)
    {
        Source = NeonTheme.Current;
        Mode = BindingMode.OneWay;
    }
}
