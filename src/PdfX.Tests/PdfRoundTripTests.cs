using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfX.Core.Impl;
using PdfX.Core.Model;
using PdfX.Core.Services;

namespace PdfX.Tests;

public sealed class PdfRoundTripTests : IDisposable {
    private readonly TempFolder _folder = new();
    private readonly PdfLoader _loader = new();

    public void Dispose() => _folder.Dispose();

    private Task<SourceDocument> Load(string path, string? password = null) =>
        _loader.LoadAsync(new PdfLoadRequest(path, Password: password), CancellationToken.None);

    [Fact]
    public async Task Load_ReadsPageSizesAndKeepsNoLockOnTheFile() {
        string path = SamplePdf.Create(_folder.Path, "a.pdf", (300, 400), (500, 200));

        SourceDocument document = await Load(path);

        Assert.Equal([new PageSize(300, 400), new PageSize(500, 200)], document.PageSizes);
        Assert.Equal("a.pdf", document.DisplayName);
        Assert.Equal(_folder.Path + Path.DirectorySeparatorChar, document.Folder);
        File.Delete(path);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Load_MissingFile_Throws() {
        PdfLoadException exception = await Assert.ThrowsAsync<PdfLoadException>(() => Load(Path.Combine(_folder.Path, "missing.pdf")));

        Assert.Contains("not found", exception.Message);
    }

    [Fact]
    public async Task Load_BrokenFile_Throws() {
        string path = Path.Combine(_folder.Path, "broken.pdf");
        await File.WriteAllTextAsync(path, "this is not a pdf");

        await Assert.ThrowsAsync<PdfLoadException>(() => Load(path));
    }

    [Fact]
    public async Task Load_PasswordProtected_RequiresCorrectPassword() {
        string path = SamplePdf.Create(_folder.Path, "secret.pdf", "user", "owner", (300, 400));

        PdfPasswordRequiredException missing = await Assert.ThrowsAsync<PdfPasswordRequiredException>(() => Load(path));
        PdfPasswordRequiredException wrong = await Assert.ThrowsAsync<PdfPasswordRequiredException>(() => Load(path, "nope"));
        SourceDocument document = await Load(path, "owner");

        Assert.False(missing.WasWrongPassword);
        Assert.True(wrong.WasWrongPassword);
        Assert.Equal(1, document.PageCount);
    }

    [Fact]
    public async Task Load_ConcatenatedPdfs_IsRepairedAndComposes() {
        // Two complete PDFs glued together: the last startxref is relative to the second header, which PDFsharp rejects.
        string a = SamplePdf.Create(_folder.Path, "a.pdf", (300, 400));
        string b = SamplePdf.Create(_folder.Path, "b.pdf", (500, 200), (200, 500));
        string path = Path.Combine(_folder.Path, "joined.pdf");
        byte[] joined = [.. File.ReadAllBytes(a), .. File.ReadAllBytes(b)];
        await File.WriteAllBytesAsync(path, joined);
        Assert.ThrowsAny<Exception>(() => PdfSharpReader.OpenForImport(joined, null).Dispose());

        SourceDocument document = await Load(path);
        string target = Path.Combine(_folder.Path, "output.pdf");
        await new PdfSharpComposer().ComposeAsync(document.AllPages().ToList(), _ => document, target, null, CancellationToken.None);

        using PdfDocument saved = PdfReader.Open(target, PdfDocumentOpenMode.Import);
        Assert.Equal(document.PageSizes.Select(s => Math.Round(s.Width)), saved.Pages.Cast<PdfPage>().Select(p => Math.Round(p.MediaBox.Width)));
        Assert.Equal(joined.LongLength, document.FileSize);
    }

    [Fact]
    public async Task Render_ProducesWhitePageAtTierSize() {
        string path = SamplePdf.Create(_folder.Path, "a.pdf", (300, 600));
        SourceDocument document = await Load(path);

        PageImage image = await new PdfiumThumbnailRenderer().RenderAsync(document, 0, 256, RenderPriority.Visible, CancellationToken.None);

        Assert.Equal(128, image.Width);
        Assert.Equal(256, image.Height);
        int lastPixel = image.Pixels.Length - 4;
        Assert.Equal([255, 255, 255, 255], image.Pixels[lastPixel..]);
    }

    [Fact]
    public async Task Render_CancelledRequest_IsNotRendered() {
        string path = SamplePdf.Create(_folder.Path, "a.pdf", (300, 600));
        SourceDocument document = await Load(path);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new PdfiumThumbnailRenderer().RenderAsync(document, 0, 256, RenderPriority.Visible, cancellation.Token));
    }

    [Fact]
    public async Task Compose_WritesPagesInOrderWithRotationAndDuplicates() {
        SourceDocument a = await Load(SamplePdf.Create(_folder.Path, "a.pdf", (300, 400), (310, 410)));
        SourceDocument b = await Load(SamplePdf.Create(_folder.Path, "b.pdf", (500, 200)));
        Dictionary<Guid, SourceDocument> documents = new() { [a.Id] = a, [b.Id] = b };
        PageRef[] pages = [new(b.Id, 0), new(a.Id, 1, 90), new(a.Id, 0), new(a.Id, 1)];
        string target = Path.Combine(_folder.Path, "output.pdf");
        List<double> progress = new();

        await new PdfSharpComposer().ComposeAsync(pages, id => documents[id], target, new SyncProgress(progress), CancellationToken.None);

        using PdfDocument saved = PdfReader.Open(target, PdfDocumentOpenMode.Import);
        Assert.Equal(4, saved.PageCount);
        Assert.Equal([500.0, 310.0, 300.0, 310.0], saved.Pages.Cast<PdfPage>().Select(p => Math.Round(p.MediaBox.Width)));
        Assert.Equal([0, 90, 0, 0], saved.Pages.Cast<PdfPage>().Select(p => p.Rotate));
        Assert.Equal(1.0, progress[^1]);
        Assert.Single(Directory.GetFiles(_folder.Path, "*.tmp").Concat(Directory.GetFiles(_folder.Path, "output.pdf")));
    }

    [Fact]
    public async Task Compose_OverwritesALoadedSourceFile() {
        string path = SamplePdf.Create(_folder.Path, "a.pdf", (300, 400), (500, 200));
        SourceDocument a = await Load(path);

        await new PdfSharpComposer().ComposeAsync([new PageRef(a.Id, 1)], _ => a, path, null, CancellationToken.None);

        using PdfDocument saved = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        Assert.Equal(1, saved.PageCount);
    }

    [Fact]
    public async Task Compose_PasswordProtectedSource_Works() {
        SourceDocument a = await Load(SamplePdf.Create(_folder.Path, "secret.pdf", "user", "owner", (300, 400)), "owner");
        string target = Path.Combine(_folder.Path, "output.pdf");

        await new PdfSharpComposer().ComposeAsync([new PageRef(a.Id, 0)], _ => a, target, null, CancellationToken.None);

        Assert.True(File.Exists(target));
    }

    [Fact]
    public async Task LoadAndCompose_RestrictedPdfWithoutUserPassword_Works() {
        SourceDocument a = await Load(SamplePdf.Create(_folder.Path, "restricted.pdf", null, "owner", (300, 400)));
        string target = Path.Combine(_folder.Path, "output.pdf");

        await new PdfSharpComposer().ComposeAsync([new PageRef(a.Id, 0)], _ => a, target, null, CancellationToken.None);

        Assert.True(File.Exists(target));
    }

    private sealed class SyncProgress : IProgress<double> {
        private readonly List<double> _values;

        public SyncProgress(List<double> values) => _values = values;

        public void Report(double value) => _values.Add(value);
    }
}
