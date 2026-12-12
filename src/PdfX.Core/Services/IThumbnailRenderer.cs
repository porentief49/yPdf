using PdfX.Core.Model;

namespace PdfX.Core.Services;

/// <summary>A rendered page: 32-bit BGRA pixels, premultiplied alpha, no padding between rows.</summary>
public sealed class PageImage {
    public PageImage(int width, int height, byte[] pixels) {
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    public int Stride => Width * 4;

    public byte[] Pixels { get; }

    public long ByteSize => Pixels.LongLength;
}

public interface IThumbnailRenderer {
    /// <summary>
    /// Renders a page so that its longest edge is <paramref name="tier"/> pixels (see <see cref="ThumbnailTier"/>).
    /// Requests are processed one at a time, visible pages first; cancelled requests are dropped before they run.
    /// </summary>
    Task<PageImage> RenderAsync(SourceDocument document, int pageIndex, int tier, RenderPriority priority,
        CancellationToken cancellationToken);
}

public enum RenderPriority {
    Visible = 1,
    Prefetch = 2,
}
