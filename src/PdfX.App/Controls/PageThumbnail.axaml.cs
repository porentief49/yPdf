using Avalonia;
using Avalonia.Controls;
using PdfX.App.ViewModels;

namespace PdfX.App.Controls;

/// <summary>
/// A page as drawn in the output and in source cards. Tells its view model when it is on screen (realized), so
/// thumbnails are only rendered for visible pages and released when the container is recycled.
/// </summary>
public partial class PageThumbnail : UserControl {
    private PageViewModel? _realized;
    private bool _attached;

    public PageThumbnail() {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e) {
        base.OnDataContextChanged(e);
        UpdateRealization();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        UpdateRealization();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        UpdateRealization();
    }

    private void UpdateRealization() {
        PageViewModel? wanted = _attached ? DataContext as PageViewModel : null;
        if (wanted == _realized) {
            return;
        }

        _realized?.Unrealize();
        _realized = wanted;
        _realized?.Realize();
    }
}
