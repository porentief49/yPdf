using PdfSharp.Pdf;
using PdfX.Core.Impl.Pdfium;
using PdfX.Core.Model;
using PdfX.Core.Services;

namespace PdfX.Core.Impl;

/// <summary>
/// Loads a PDF into memory, measures its pages with PDFium (on the PDFium worker) and checks that PDFsharp can import
/// its pages, so a source that cannot be saved is rejected when it is added and not only when saving. Files PDFsharp
/// rejects but PDFium can open (damaged cross-reference data, concatenated files, …) are repaired via PDFium.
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

        byte[] fileContent = content;
        string? password = request.Password;
        string? importError = await Task.Run(() => TryImport(content, password, sizes.Count), cancellationToken).ConfigureAwait(false);
        if (importError is not null) {
            // PDFsharp is strict where PDFium (like Acrobat) repairs. Use PDFium's clean copy of the pages for thumbnails
            // and saving, so both always see the same pages. The copy is not encrypted.
            byte[] repaired = await PdfiumWorker.Shared.InvokeAsync(PdfiumWorker.PriorityLoad, worker => {
                byte[] copy = worker.RewritePages(worker.GetDocument(id, content, password));
                worker.Close(id);
                return copy;
            }, cancellationToken).ConfigureAwait(false);
            if (await Task.Run(() => TryImport(repaired, null, sizes.Count), cancellationToken).ConfigureAwait(false) is not null) {
                throw new PdfLoadException("The PDF is damaged or uses features pdf-x cannot copy: " + importError);
            }

            content = repaired;
            password = null;
        }

        string displayName = request.DisplayName ?? Path.GetFileName(request.Path);
        string? folder = request.IsTemporaryCopy ? null : Path.GetDirectoryName(Path.GetFullPath(request.Path)) + Path.DirectorySeparatorChar;
        return new SourceDocument(request.Path, displayName, folder, request.IsTemporaryCopy, content, password, sizes, id,
            fileContent);
    }

    /// <summary>Returns null if PDFsharp can import the pages (and sees as many as PDFium), otherwise the reason.</summary>
    private static string? TryImport(byte[] content, string? password, int expectedPages) {
        try {
            using PdfDocument document = PdfSharpReader.OpenForImport(content, password);
            return document.PageCount == expectedPages
                ? null
                : $"PDFsharp reads {document.PageCount} pages, PDFium {expectedPages}.";
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            return exception.Message;
        }
    }
}
