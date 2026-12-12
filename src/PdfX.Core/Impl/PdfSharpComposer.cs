using PdfSharp.Pdf;
using PdfX.Core.Model;
using PdfX.Core.Services;

namespace PdfX.Core.Impl;

/// <summary>Builds the output PDF with PDFsharp by importing the referenced pages.</summary>
public sealed class PdfSharpComposer : IPdfComposer {
    public Task ComposeAsync(IReadOnlyList<PageRef> pages, Func<Guid, SourceDocument> resolve, string targetPath,
        IProgress<double>? progress, CancellationToken cancellationToken) =>
        Task.Run(() => Compose(pages, resolve, targetPath, progress, cancellationToken), cancellationToken);

    private static void Compose(IReadOnlyList<PageRef> pages, Func<Guid, SourceDocument> resolve, string targetPath,
        IProgress<double>? progress, CancellationToken cancellationToken) {
        if (pages.Count == 0) {
            throw new InvalidOperationException("There are no pages to save.");
        }

        PdfSharpReader.EnsureLicense();
        Dictionary<Guid, PdfDocument> sources = new();
        string fullTarget = Path.GetFullPath(targetPath);
        string folder = Path.GetDirectoryName(fullTarget)!;
        string temporary = Path.Combine(folder, $"~pdf-x-{Guid.NewGuid():N}.tmp");
        try {
            using PdfDocument output = new();
            output.Info.Creator = "pdf-x";
            for (int i = 0; i < pages.Count; i++) {
                cancellationToken.ThrowIfCancellationRequested();
                PageRef page = pages[i];
                if (!sources.TryGetValue(page.SourceId, out PdfDocument? source)) {
                    SourceDocument document = resolve(page.SourceId);
                    source = PdfSharpReader.OpenForImport(document.Content, document.Password);
                    sources[page.SourceId] = source;
                }

                PdfPage added = output.AddPage(source.Pages[page.PageIndex]);
                if (page.Rotation != 0) {
                    added.Rotate = PageRef.NormalizeRotation(added.Rotate + page.Rotation);
                }

                progress?.Report((i + 1) / (double)(pages.Count + 1));
            }

            output.Save(temporary);
            File.Move(temporary, fullTarget, overwrite: true);
            progress?.Report(1.0);
        } finally {
            foreach (PdfDocument source in sources.Values) {
                source.Dispose();
            }

            if (File.Exists(temporary)) {
                File.Delete(temporary);
            }
        }
    }
}
