using YPdf.Core.Impl.Pdfium;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.Core.Impl;

/// <summary>Loads a PDF into memory and measures its pages with PDFium (on the PDFium worker).</summary>
public sealed class PdfLoader : IPdfLoader {
    public async Task<SourceDocument> LoadAsync(PdfLoadRequest request, CancellationToken cancellationToken) {
        byte[] content;
        try {
            content = await File.ReadAllBytesAsync(request.Path, cancellationToken).ConfigureAwait(false);
        } catch (FileNotFoundException exception) {
            throw new PdfLoadException("The file was not found.", exception);
        } catch (DirectoryNotFoundException exception) {
            throw new PdfLoadException("The file was not found.", exception);
        } catch (IOException exception) {
            throw new PdfLoadException("The file could not be read: " + exception.Message, exception);
        } catch (UnauthorizedAccessException exception) {
            throw new PdfLoadException("Access to the file was denied.", exception);
        }

        Guid id = Guid.NewGuid();
        IReadOnlyList<PageSize> sizes = await PdfiumWorker.Shared.InvokeAsync(PdfiumWorker.PriorityLoad, worker => {
            IntPtr handle = worker.GetDocument(id, content, request.Password);
            return worker.GetPageSizes(handle);
        }, cancellationToken).ConfigureAwait(false);

        if (sizes.Count == 0) {
            throw new PdfLoadException("The PDF has no pages.");
        }

        string displayName = request.DisplayName ?? Path.GetFileName(request.Path);
        string? folder = request.IsTemporaryCopy ? null : Path.GetDirectoryName(Path.GetFullPath(request.Path)) + Path.DirectorySeparatorChar;
        return new SourceDocument(request.Path, displayName, folder, request.IsTemporaryCopy, content, request.Password, sizes, id,
            content);
    }
}
