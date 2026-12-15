using System.Collections.Immutable;

namespace YPdf.Core.Model;

public enum MarkupKind {
    Text,
    Line,
    Arrow,
    Box,
    Ellipse,
    Freehand,
    Signature,
}

/// <summary>Normalized point in unrotated page space: (0, 0) is top-left and (1, 1) is bottom-right.</summary>
public readonly record struct NormalizedPoint(double X, double Y);

/// <summary>
/// One markup item attached to an <see cref="OutputPage"/>. Coordinates are normalized (0..1) in the unrotated page's
/// coordinate space so rotating the page rotates its markups automatically.
/// </summary>
public sealed record PageMarkup {
    public const uint DefaultInkColor = 0xFF000000;
    public const uint DefaultFillColor = 0x00000000;
    public const double DefaultStrokeWidth = 2.0;
    public const string DefaultFontFamily = "Helvetica";
    public const double DefaultFontSize = 14.0;

    public Guid Id { get; init; } = Guid.NewGuid();

    public MarkupKind Kind { get; init; }

    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }

    public ImmutableArray<NormalizedPoint> Points { get; init; } = ImmutableArray<NormalizedPoint>.Empty;

    public uint InkColor { get; init; } = DefaultInkColor;

    public uint FillColor { get; init; } = DefaultFillColor;

    public double StrokeWidth { get; init; } = DefaultStrokeWidth;

    public string FontFamily { get; init; } = DefaultFontFamily;

    public double FontSize { get; init; } = DefaultFontSize;

    public string Text { get; init; } = string.Empty;

    /// <summary>Clockwise rotation (0, 90, 180, 270) applied to <see cref="MarkupKind.Text"/> in unrotated page space.</summary>
    public int TextRotation { get; init; }

    public bool IsBold { get; init; }

    public bool IsItalic { get; init; }

    public bool IsUnderline { get; init; }

    public int ImageWidth { get; init; }

    public int ImageHeight { get; init; }

    public ImmutableArray<byte> ImagePixels { get; init; } = ImmutableArray<byte>.Empty;

    /// <summary>Clockwise rotation (0, 90, 180, 270) applied to <see cref="MarkupKind.Signature"/> in unrotated page space.</summary>
    public int ImageRotation { get; init; }

    public bool Equals(PageMarkup? other) {
        if (other is null) {
            return false;
        }

        if (ReferenceEquals(this, other)) {
            return true;
        }

        return Id == other.Id
            && Kind == other.Kind
            && X.Equals(other.X)
            && Y.Equals(other.Y)
            && Width.Equals(other.Width)
            && Height.Equals(other.Height)
            && Points.SequenceEqual(other.Points)
            && InkColor == other.InkColor
            && FillColor == other.FillColor
            && StrokeWidth.Equals(other.StrokeWidth)
            && FontFamily == other.FontFamily
            && FontSize.Equals(other.FontSize)
            && Text == other.Text
            && TextRotation == other.TextRotation
            && IsBold == other.IsBold
            && IsItalic == other.IsItalic
            && IsUnderline == other.IsUnderline
            && ImageWidth == other.ImageWidth
            && ImageHeight == other.ImageHeight
            && ImagePixels.SequenceEqual(other.ImagePixels)
            && ImageRotation == other.ImageRotation;
    }

    public override int GetHashCode() {
        HashCode hash = new();
        hash.Add(Id);
        hash.Add(Kind);
        hash.Add(X);
        hash.Add(Y);
        hash.Add(Width);
        hash.Add(Height);
        hash.Add(Points.Length);
        foreach (NormalizedPoint point in Points) {
            hash.Add(point);
        }

        hash.Add(InkColor);
        hash.Add(FillColor);
        hash.Add(StrokeWidth);
        hash.Add(FontFamily);
        hash.Add(FontSize);
        hash.Add(Text);
        hash.Add(TextRotation);
        hash.Add(IsBold);
        hash.Add(IsItalic);
        hash.Add(IsUnderline);
        hash.Add(ImageWidth);
        hash.Add(ImageHeight);
        hash.Add(ImagePixels.Length);
        hash.Add(ImageRotation);
        return hash.ToHashCode();
    }
}
