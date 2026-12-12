using PdfSharp.Pdf;
using PdfX.Core.Impl.Pdfium;
using PdfX.Core.Model;
using PdfX.Core.Services;

namespace PdfX.Core.Impl;

/// <summary>
/// Loads a PDF into memory, measures its pages with PDFium (on the PDFium worker) and checks that PDFsharp can import
/// its pages, so a source that cannot be saved is rejected when it is added and not only when saving.
/// </summary>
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
        Task<IReadOnlyList<PageSize>> measure = PdfiumWorker.Shared.InvokeAsync(PdfiumWorker.PriorityLoad, worker => {
            IntPtr handle = worker.GetDocument(id, content, request.Password);
            return worker.GetPageSizes(handle);
        }, cancellationToken);

        IReadOnlyList<PageSize> sizes = await measure.ConfigureAwait(false);
        if (sizes.Count == 0) {
            throw new PdfLoadException("The PDF has no pages.");
        }

        await Task.Run(() => CheckImport(content, request.Password), cancellationToken).ConfigureAwait(false);

        string displayName = request.DisplayName ?? Path.GetFileName(request.Path);
        string? folder = request.IsTemporaryCopy ? null : Path.GetDirectoryName(Path.GetFullPath(request.Path)) + Path.DirectorySeparatorChar;
        return new SourceDocument(request.Path, displayName, folder, request.IsTemporaryCopy, content, request.Password, sizes, id);
    }

    private static void CheckImport(byte[] content, string? password) {
        try {
            using PdfDocument document = PdfSharpReader.OpenForImport(content, password);
        } catch (PdfLoadException) {
            throw;
        } catch (Exception exception) {
            throw new PdfLoadException("The PDF is damaged or uses features pdf-x cannot copy: " + exception.Message, exception);
        }
    }
}
