using YPdf.Core.Impl.Pdfium;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.Core.Impl;

/// <summary>Builds the output PDF with PDFium by importing the referenced pages on the PDFium worker.</summary>
public sealed class PdfiumComposer : IPdfComposer {
    public Task ComposeAsync(IReadOnlyList<OutputPage> pages, Func<Guid, SourceDocument> resolve, string targetPath,
        IProgress<double>? progress, CancellationToken cancellationToken) =>
        PdfiumWorker.Shared.InvokeAsync(PdfiumWorker.PriorityLoad, worker => {
            worker.Compose(pages, resolve, targetPath, progress, cancellationToken);
            return true;
        }, cancellationToken);
}
