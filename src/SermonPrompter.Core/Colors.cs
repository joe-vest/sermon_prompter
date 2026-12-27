using System.Globalization;

namespace SermonPrompter.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb Parse(string hex)
    {
        int v = int.Parse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>WCAG relative luminance, 0 (black) to 1 (white).</summary>
    public double Luminance
    {
        get
        {
            static double Channel(byte b)
            {
                double c = b / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(R) + 0.7152 * Channel(G) + 0.0722 * Channel(B);
        }
    }

    public static double Contrast(Rgb a, Rgb b)
    {
        double x = a.Luminance, y = b.Luminance;
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public Rgb Mix(Rgb other, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return new(Channel(R, other.R), Channel(G, other.G), Channel(B, other.B));
    }

    /// <summary>Hue 0-360, saturation and lightness 0-1.</summary>
    public (double H, double S, double L) ToHsl()
    {
        double r = R / 255.0, g = G / 255.0, b = B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), range = max - min, l = (max + min) / 2;
        if (range == 0) return (0, 0, l);
        double h = max == r ? (g - b) / range : max == g ? (b - r) / range + 2 : (r - g) / range + 4;
        return ((h * 60 + 360) % 360, range / (1 - Math.Abs(2 * l - 1)), l);
    }

    public static Rgb FromHsl(double h, double s, double l)
    {
        double a = s * Math.Min(l, 1 - l);
        byte Channel(double n)
        {
            double k = (n + h / 30) % 12;
            return (byte)Math.Round(255 * (l - a * Math.Clamp(Math.Min(k - 3, 9 - k), -1, 1)));
        }
        return new(Channel(0), Channel(8), Channel(4));
    }

    /// <summary>Matches any colour to the nearest supported highlight; greys give None.</summary>
    public HighlightColor NearestHighlight()
    {
        double max = Math.Max(R, Math.Max(G, B)), min = Math.Min(R, Math.Min(G, B)), range = max - min;
        if (max == 0 || range / max < 0.12) return HighlightColor.None;
        double hue = max == R ? 60 * ((G - B) / range) : max == G ? 60 * ((B - R) / range + 2) : 60 * ((R - G) / range + 4);
        if (hue < 0) hue += 360;
        return hue switch
        {
            >= 20 and < 72 => HighlightColor.Yellow,
            >= 72 and < 170 => HighlightColor.Green,
            >= 170 and < 260 => HighlightColor.Blue,
            _ => HighlightColor.Pink,
        };
    }
}

public sealed record ReadingTheme(string Name, string Background, string Text)
{
    public const double MinimumContrast = 4.5;

    public static readonly ReadingTheme[] Presets =
    [
        new("White", "#FFFFFF", "#111111"),
        new("Paper", "#FAF3E3", "#2B2620"),
        new("Sepia", "#E8D5B0", "#3B2A1A"),
        new("Light grey", "#D6D6D6", "#1A1A1A"),
        new("Dark grey", "#2E2E2E", "#E6E6E6"),
        new("Black", "#000000", "#F0F0F0"),
    ];

    public bool IsLowContrast => Rgb.Contrast(Rgb.Parse(Background), Rgb.Parse(Text)) < MinimumContrast;
}

/// <summary>Accent colours chosen to suit a background's lightness.</summary>
public sealed class AccentPalette
{
    private readonly Rgb _background, _text;

    public AccentPalette(ReadingTheme theme)
    {
        _background = Rgb.Parse(theme.Background);
        IsLight = _background.Luminance > 0.18;
        _text = Rgb.Parse(theme.Text);
    }

    public bool IsLight { get; }
    public Rgb SlideBackground => Rgb.Parse(IsLight ? "#B3261E" : "#FFB74D");
    public Rgb SlideText => Rgb.Parse(IsLight ? "#FFFFFF" : "#1A1200");
    public Rgb Guide => Rgb.Parse(IsLight ? "#8A4B08" : "#FFCC80");
    /// <summary>The page colour with a little of the guide colour mixed in.</summary>
    public Rgb GuideBand => _background.Mix(Guide, 0.16);
    public Rgb PaceNeutral => Rgb.Parse(IsLight ? "#6B6B6B" : "#9A9A9A");
    public Rgb PaceBehind => Rgb.Parse(IsLight ? "#A85800" : "#F0B050");
    public Rgb PaceAhead => Rgb.Parse(IsLight ? "#2A62A8" : "#7FB2EA");

    public Rgb Highlight(HighlightColor color) => Rgb.Parse(color switch
    {
        HighlightColor.Green => IsLight ? "#A5E8B0" : "#1F5C2E",
        HighlightColor.Pink => IsLight ? "#F8B4CC" : "#7A2448",
        HighlightColor.Blue => IsLight ? "#A9D8F5" : "#1D4E78",
        _ => IsLight ? "#FFEE58" : "#665200",
    });

    /// <summary>The theme's text colour, unless it would be hard to read on this highlight.</summary>
    public Rgb TextOn(Rgb background)
    {
        if (Rgb.Contrast(_text, background) >= ReadingTheme.MinimumContrast) return _text;
        Rgb black = new(0, 0, 0), white = new(255, 255, 255);
        return Rgb.Contrast(black, background) > Rgb.Contrast(white, background) ? black : white;
    }
}
