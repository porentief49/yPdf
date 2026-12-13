using Avalonia;
using Avalonia.Controls;

namespace YPdf.App.Controls;

/// <summary>A horizontal scroll viewer that tells whether there is more content to the right (for the edge fade).</summary>
public class StripScrollViewer : ScrollViewer {
    public static readonly DirectProperty<StripScrollViewer, bool> CanScrollRightProperty =
        AvaloniaProperty.RegisterDirect<StripScrollViewer, bool>(nameof(CanScrollRight), o => o.CanScrollRight);

    private bool _canScrollRight;

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public bool CanScrollRight {
        get => _canScrollRight;
        private set => SetAndRaise(CanScrollRightProperty, ref _canScrollRight, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if (change.Property == OffsetProperty || change.Property == ExtentProperty || change.Property == ViewportProperty) {
            CanScrollRight = Offset.X + Viewport.Width < Extent.Width - 1;
        }
    }
}
