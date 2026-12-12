using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace PdfX.App.Controls;

/// <summary>Single-line text that is shortened in the middle with "…" when it does not fit (used for folder paths).</summary>
public class MiddleTrimmedText : Control {
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<MiddleTrimmedText, string?>(nameof(Text));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<MiddleTrimmedText>();

    public static readonly StyledProperty<double> FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner<MiddleTrimmedText>();

    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner<MiddleTrimmedText>();

    private TextLayout? _layout;

    static MiddleTrimmedText() {
        // The text layout (including its brush) is built during measure, so a colour change also needs a new measure.
        AffectsMeasure<MiddleTrimmedText>(TextProperty, FontSizeProperty, FontFamilyProperty, ForegroundProperty);
    }

    public string? Text {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public IBrush? Foreground {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double FontSize {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public FontFamily FontFamily {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) {
        string text = Text ?? string.Empty;
        _layout = Create(text);
        if (_layout.WidthIncludingTrailingWhitespace > availableSize.Width && text.Length > 2) {
            int low = 0;
            int high = text.Length;
            TextLayout best = Create("…");
            while (low <= high) {
                int keep = (low + high) / 2;
                int head = (keep + 1) / 2;
                TextLayout candidate = Create(text[..head] + "…" + text[(text.Length - (keep - head))..]);
                if (candidate.WidthIncludingTrailingWhitespace <= availableSize.Width) {
                    best = candidate;
                    low = keep + 1;
                } else {
                    high = keep - 1;
                }
            }

            _layout = best;
        }

        return new Size(Math.Min(_layout.WidthIncludingTrailingWhitespace, availableSize.Width), _layout.Height);
    }

    public override void Render(DrawingContext context) {
        _layout?.Draw(context, new Point(0, (Bounds.Height - _layout.Height) / 2));
    }

    private TextLayout Create(string text) =>
        new(text, new Typeface(FontFamily), FontSize, Foreground);
}
