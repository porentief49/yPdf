using Avalonia;
using Avalonia.Controls;

namespace PdfX.App.Controls;

/// <summary>
/// Lays out its children left to right. The first child (the folder) shrinks when space is short; the others
/// (file name, page count and size) always get their full width.
/// </summary>
public class PathLinePanel : Panel {
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<PathLinePanel, double>(nameof(Spacing));

    public double Spacing {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) {
        double fixedWidth = 0;
        double height = 0;
        for (int i = 1; i < Children.Count; i++) {
            Children[i].Measure(new Size(double.PositiveInfinity, availableSize.Height));
            fixedWidth += Children[i].DesiredSize.Width;
            height = Math.Max(height, Children[i].DesiredSize.Height);
        }

        fixedWidth += Spacing;
        if (Children.Count > 0) {
            Children[0].Measure(new Size(Math.Max(0, availableSize.Width - fixedWidth), availableSize.Height));
            height = Math.Max(height, Children[0].DesiredSize.Height);
        }

        double total = fixedWidth + (Children.Count > 0 ? Children[0].DesiredSize.Width : 0);
        return new Size(double.IsInfinity(availableSize.Width) ? total : Math.Min(total, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize) {
        double x = 0;
        for (int i = 0; i < Children.Count; i++) {
            Control child = Children[i];
            if (i == Children.Count - 1 && Children.Count > 2) {
                x += Spacing;
            }

            child.Arrange(new Rect(x, 0, child.DesiredSize.Width, finalSize.Height));
            x += child.DesiredSize.Width;
        }

        return finalSize;
    }
}
