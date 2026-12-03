using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace ScrollX;

// Paths are from ShareX's Modern icon set. Draw them in their original 24-unit viewport.
internal sealed class CaptureIcon : Control
{
    public static readonly StyledProperty<Geometry?> GlyphProperty =
        AvaloniaProperty.Register<CaptureIcon, Geometry?>(nameof(Glyph));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<CaptureIcon>();

    public static readonly StyledProperty<double> FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner<CaptureIcon>();

    static CaptureIcon()
    {
        AffectsRender<CaptureIcon>(GlyphProperty, ForegroundProperty, FontSizeProperty);
        AffectsMeasure<CaptureIcon>(FontSizeProperty);
    }

    public Geometry? Glyph
    {
        get => GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(FontSize, FontSize);

    public override void Render(DrawingContext context)
    {
        if (Glyph is not { } glyph || Foreground is not { } brush)
        {
            return;
        }

        double scale = FontSize / 24;
        using var transform = context.PushTransform(Matrix.CreateScale(scale, scale));
        IDashStyle? dash = ReferenceEquals(glyph, Ready) ? ReadyDash : null;
        context.DrawGeometry(null, new Pen(brush, 2, dash, PenLineCap.Round, PenLineJoin.Round), glyph);

        if (ReferenceEquals(glyph, Help))
        {
            context.DrawEllipse(brush, null, new Point(12, 17.5), 1.25, 1.25);
        }
        else if (ReferenceEquals(glyph, Warning))
        {
            context.DrawEllipse(brush, null, new Point(12, 16.75), 1.25, 1.25);
        }
    }

    private static readonly DashStyle ReadyDash = new(new[] { 0.75, 1.6 }, 0);

    public static Geometry Capture { get; } = StreamGeometry.Parse(
        "M3 8V5.5A2.5 2.5 0 0 1 5.5 3H8M16 3h2.5A2.5 2.5 0 0 1 21 5.5V8M21 16v2.5a2.5 2.5 0 0 1-2.5 2.5H16M8 21H5.5A2.5 2.5 0 0 1 3 18.5V16 " +
        "M7 12h10");

    public static Geometry Save { get; } = StreamGeometry.Parse(
        "M3 15v3.5A2.5 2.5 0 0 0 5.5 21h13a2.5 2.5 0 0 0 2.5-2.5V15 " +
        "M12 3.5V16M7.5 11.5 12 16l4.5-4.5");

    public static Geometry Copy { get; } = StreamGeometry.Parse(
        "M16 4.5A2.5 2.5 0 0 0 13.5 2h-9A2.5 2.5 0 0 0 2 4.5v9A2.5 2.5 0 0 0 4.5 16 " +
        "M10.5 8H19.5a2.5 2.5 0 0 1 2.5 2.5V19.5a2.5 2.5 0 0 1 -2.5 2.5H10.5a2.5 2.5 0 0 1 -2.5 -2.5V10.5a2.5 2.5 0 0 1 2.5 -2.5Z");

    public static Geometry Options { get; } = StreamGeometry.Parse(
        "M11.25 1.75L12.75 1.75A1 1 0 0 1 13.75 2.75L13.75 5.222A7 7 0 0 1 16.995 7.096L19.136 5.859A1 1 0 0 1 20.502 6.225L21.252 7.525A1 1 0 0 1 20.886 8.891L18.745 10.127A7 7 0 0 1 19 12A7 7 0 0 1 18.745 13.873L20.886 15.109A1 1 0 0 1 21.252 16.475L20.502 17.775A1 1 0 0 1 19.136 18.141L16.995 16.904A7 7 0 0 1 13.75 18.778L13.75 21.25A1 1 0 0 1 12.75 22.25L11.25 22.25A1 1 0 0 1 10.25 21.25L10.25 18.778A7 7 0 0 1 7.005 16.904L4.864 18.141A1 1 0 0 1 3.498 17.775L2.748 16.475A1 1 0 0 1 3.114 15.109L5.255 13.873A7 7 0 0 1 5 12A7 7 0 0 1 5.255 10.127L3.114 8.891A1 1 0 0 1 2.648 8.283A1 1 0 0 1 2.748 7.525L3.498 6.225A1 1 0 0 1 4.105 5.76A1 1 0 0 1 4.864 5.859L7.005 7.096A7 7 0 0 1 10.25 5.222L10.25 2.75A1 1 0 0 1 11.25 1.75Z " +
        "M15 12a3 3 0 1 0 -6 0a3 3 0 1 0 6 0Z");

    public static Geometry Empty { get; } = StreamGeometry.Parse(
        "M8 2H16a3 3 0 0 1 3 3V19a3 3 0 0 1 -3 3H8a3 3 0 0 1 -3 -3V5a3 3 0 0 1 3 -3Z " +
        "M9 8 3 3 3-3M9 13l3 3 3-3");

    public static Geometry Help { get; } = StreamGeometry.Parse(
        "M22 12a10 10 0 1 0 -20 0a10 10 0 1 0 20 0Z " +
        "M9.25 9.25a2.85 2.85 0 0 1 5.5 1c0 1.9-2.75 2.4-2.75 4.25");

    public static Geometry Ready { get; } = StreamGeometry.Parse(
        "M21 12a9 9 0 1 0 -18 0a9 9 0 1 0 18 0Z");

    public static Geometry Success { get; } = StreamGeometry.Parse(
        "M22 12a10 10 0 1 0 -20 0a10 10 0 1 0 20 0Z " +
        "M8 12.25 2.75 2.75L16 9.75");

    public static Geometry Failure { get; } = StreamGeometry.Parse(
        "M22 12a10 10 0 1 0 -20 0a10 10 0 1 0 20 0Z " +
        "M9 9 6 6M15 9l-6 6");

    public static Geometry Warning { get; } = StreamGeometry.Parse(
        "M10.27 3.95 2.4 17.6a2 2 0 0 0 1.73 3h15.74a2 2 0 0 0 1.73-3L13.73 3.95a2 2 0 0 0-3.46 0z " +
        "M12 9v4.5");

    public static Geometry Loading { get; } = StreamGeometry.Parse(
        "M21 12a9 9 0 1 1-6.2-8.55");
}
