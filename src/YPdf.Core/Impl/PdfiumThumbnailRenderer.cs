using YPdf.Core.Impl.Pdfium;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.Core.Impl;

/// <summary>Renders thumbnails with PDFium on the single <see cref="PdfiumWorker"/> thread.</summary>
public sealed class PdfiumThumbnailRenderer : IThumbnailRenderer {
    public Task<PageImage> RenderAsync(SourceDocument document, int pageIndex, int tier, RenderPriority priority,
        CancellationToken cancellationToken) =>
        PdfiumWorker.Shared.InvokeAsync((int)priority, worker => {
            IntPtr handle = worker.GetDocument(document.Id, document.Content, document.Password);
            return worker.RenderPage(handle, pageIndex, tier);
        }, cancellationToken);
}
