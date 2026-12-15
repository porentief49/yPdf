using System.Collections.Immutable;
using YPdf.App.Services;
using YPdf.App.ViewModels;
using YPdf.Core.Impl;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.Tests;

public sealed class SplitPdfExporterTests : IDisposable {
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "yPdf-split-test-" + Guid.NewGuid().ToString("N"));

    public SplitPdfExporterTests() {
        Directory.CreateDirectory(_folder);
    }

    [Theory]
    [InlineData(9, "report.v2_1.pdf", "report.v2_9.pdf")]
    [InlineData(10, "report.v2_01.pdf", "report.v2_10.pdf")]
    [InlineData(99, "report.v2_01.pdf", "report.v2_99.pdf")]
    [InlineData(100, "report.v2_001.pdf", "report.v2_100.pdf")]
    public void Prepare_PadsNamesAndPartitionsPages(int count, string first, string last) {
        Session session = CreateSession(count);
        session.CutAll();
        IReadOnlyList<SplitPdfExporter.Target> targets =
            SplitPdfExporter.Prepare(session.State, session.GetDocument, Path.Combine(_folder, "report.v2.PDF"));

        Assert.Equal(count, targets.Count);
        Assert.Equal(first, Path.GetFileName(targets[0].Path));
        Assert.Equal(last, Path.GetFileName(targets[^1].Path));
        Assert.Equal(Enumerable.Range(0, count), targets.Select(t => Assert.Single(t.Pages).Page.PageIndex));
    }

    [Fact]
    public void Prepare_RejectsOutputMatchingSource() {
        Session session = new();
        SourceDocument source = Document(Path.Combine(_folder, "report_1.pdf"), 2);
        session.AddSources([source], [source], 0);
        session.ToggleCut(1);
        Assert.Throws<IOException>(() => SplitPdfExporter.Prepare(session.State, session.GetDocument, Path.Combine(_folder, "report.pdf")));
    }

    [Fact]
    public async Task Save_WritesSegmentsAndReplacesConfirmedFiles() {
        Session session = CreateSession(3);
        session.ToggleCut(1);
        string first = Path.Combine(_folder, "report_1.pdf");
        await File.WriteAllTextAsync(first, "old");
        IReadOnlyList<SplitPdfExporter.Target> targets = SplitPdfExporter.Prepare(session.State, session.GetDocument, Path.Combine(_folder, "report.pdf"));

        await new SplitPdfExporter(new FakeComposer()).SaveAsync(targets, session.GetDocument, null, CancellationToken.None);

        Assert.Equal("0", await File.ReadAllTextAsync(first));
        Assert.Equal("1,2", await File.ReadAllTextAsync(Path.Combine(_folder, "report_2.pdf")));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public async Task Save_RealPdfsPreservesPageOrderRotationAndCopies() {
        PdfLoader loader = new();
        string aPath = SamplePdf.Create(_folder, "a.pdf", (300, 400), (310, 410));
        string bPath = SamplePdf.Create(_folder, "b.pdf", (500, 200));
        SourceDocument a = await loader.LoadAsync(new PdfLoadRequest(aPath), CancellationToken.None);
        SourceDocument b = await loader.LoadAsync(new PdfLoadRequest(bPath), CancellationToken.None);
        Session session = new();
        session.AddSources([a, b], [a, b], 0);
        Guid second = session.State.Output[1].Id;
        session.SetPageMarkups(second, [
            new PageMarkup {
                Kind = MarkupKind.Box,
                X = 0.1, Y = 0.1, Width = 0.3, Height = 0.2,
                InkColor = 0xFFFF0000, StrokeWidth = 4,
            },
        ]);
        session.RotatePages([second], 90);
        session.CopyPages([second], 3);
        session.ToggleCut(2);
        IReadOnlyList<SplitPdfExporter.Target> targets = SplitPdfExporter.Prepare(session.State, session.GetDocument, Path.Combine(_folder, "out.pdf"));

        await new SplitPdfExporter(new PdfiumComposer()).SaveAsync(targets, session.GetDocument, null, CancellationToken.None);

        SourceDocument first = await loader.LoadAsync(new PdfLoadRequest(targets[0].Path), CancellationToken.None);
        SourceDocument secondFile = await loader.LoadAsync(new PdfLoadRequest(targets[1].Path), CancellationToken.None);
        Assert.Equal([new PageSize(300, 400), new PageSize(410, 310)], first.PageSizes);
        Assert.Equal([new PageSize(500, 200), new PageSize(410, 310)], secondFile.PageSizes);
        PdfiumThumbnailRenderer renderer = new();
        foreach (SourceDocument document in new[] { first, secondFile }) {
            PageImage image = await renderer.RenderAsync(document, 1, 400, RenderPriority.Visible, CancellationToken.None);
            Assert.Contains(Enumerable.Range(0, image.Pixels.Length / 4), i =>
                image.Pixels[i * 4 + 2] > 180 && image.Pixels[i * 4 + 1] < 80 && image.Pixels[i * 4] < 80);
        }
    }

    [Fact]
    public async Task Save_CompositionFailureLeavesExistingFilesUntouched() {
        Session session = CreateSession(2);
        session.CutAll();
        string first = Path.Combine(_folder, "report_1.pdf");
        await File.WriteAllTextAsync(first, "old");
        IReadOnlyList<SplitPdfExporter.Target> targets = SplitPdfExporter.Prepare(session.State, session.GetDocument, Path.Combine(_folder, "report.pdf"));

        await Assert.ThrowsAsync<IOException>(() =>
            new SplitPdfExporter(new FakeComposer(failAt: 2)).SaveAsync(targets, session.GetDocument, null, CancellationToken.None));

        Assert.Equal("old", await File.ReadAllTextAsync(first));
        Assert.False(File.Exists(targets[1].Path));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public async Task Save_ChangedTargetAbortsAndRestoresEarlierReplacement() {
        Session session = CreateSession(2);
        session.CutAll();
        string first = Path.Combine(_folder, "report_1.pdf");
        string second = Path.Combine(_folder, "report_2.pdf");
        await File.WriteAllTextAsync(first, "original 1");
        await File.WriteAllTextAsync(second, "original 2");
        IReadOnlyList<SplitPdfExporter.Target> targets = SplitPdfExporter.Prepare(session.State, session.GetDocument, Path.Combine(_folder, "report.pdf"));
        await File.WriteAllTextAsync(second, "changed");

        IOException error = await Assert.ThrowsAsync<IOException>(() =>
            new SplitPdfExporter(new FakeComposer()).SaveAsync(targets, session.GetDocument, null, CancellationToken.None));

        Assert.Contains("changed", error.Message);
        Assert.Equal("original 1", await File.ReadAllTextAsync(first));
        Assert.Equal("changed", await File.ReadAllTextAsync(second));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public async Task Save_NewConflictingTargetIsNotOverwritten() {
        Session session = CreateSession(2);
        session.CutAll();
        IReadOnlyList<SplitPdfExporter.Target> targets = SplitPdfExporter.Prepare(session.State, session.GetDocument, Path.Combine(_folder, "report.pdf"));
        await File.WriteAllTextAsync(targets[1].Path, "created later");

        await Assert.ThrowsAsync<IOException>(() =>
            new SplitPdfExporter(new FakeComposer()).SaveAsync(targets, session.GetDocument, null, CancellationToken.None));

        Assert.False(File.Exists(targets[0].Path));
        Assert.Equal("created later", await File.ReadAllTextAsync(targets[1].Path));
    }

    [Fact]
    public async Task SaveCommand_DeclinedReplacementRetainsCutsAndFiles() {
        FakeView view = new(Path.Combine(_folder, "report.pdf"), replace: false);
        MainViewModel vm = new(new PdfLoader(), new FakeComposer(), new PdfiumThumbnailRenderer(), new AppSettings()) { View = view };
        SourceDocument source = Document(Path.Combine(_folder, "source.pdf"), 2);
        vm.Session.AddSources([source], [source], 0);
        vm.Session.CutAll();
        string existing = Path.Combine(_folder, "report_1.pdf");
        await File.WriteAllTextAsync(existing, "old");

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.True(view.WasSplit);
        Assert.Equal([existing], view.Conflicts);
        Assert.Equal("old", await File.ReadAllTextAsync(existing));
        Assert.False(File.Exists(Path.Combine(_folder, "report_2.pdf")));
        Assert.Equal([1], vm.Session.State.Cuts.ToArray());
        Assert.False(vm.IsSaving);
    }

    [Fact]
    public async Task SaveCommand_SplitsOutputAndKeepsCutsForNextSave() {
        FakeView view = new(Path.Combine(_folder, "report.pdf"), replace: true);
        MainViewModel vm = new(new PdfLoader(), new FakeComposer(), new PdfiumThumbnailRenderer(), new AppSettings()) { View = view };
        SourceDocument source = Document(Path.Combine(_folder, "source.pdf"), 3);
        vm.Session.AddSources([source], [source], 0);
        vm.Session.CutAll();
        vm.Session.ToggleCut(2);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.True(view.WasSplit);
        Assert.Equal("0", await File.ReadAllTextAsync(Path.Combine(_folder, "report_1.pdf")));
        Assert.Equal("1,2", await File.ReadAllTextAsync(Path.Combine(_folder, "report_2.pdf")));
        Assert.Equal([1], vm.Session.State.Cuts.ToArray());
        Assert.Equal("3 pages · 2 PDFs", vm.PageCountText);
        Assert.Equal("Save 2 PDFs…", vm.SaveButtonText);
        Assert.False(vm.Toast!.CanOpen);
    }

    [Fact]
    public void ToggleCutAllCommand_SwitchesBetweenCutAllAndUncutAll() {
        MainViewModel vm = new(new PdfLoader(), new FakeComposer(), new PdfiumThumbnailRenderer(), new AppSettings());
        SourceDocument source = Document(Path.Combine(_folder, "source.pdf"), 3);
        vm.Session.AddSources([source], [source], 0);

        Assert.True(vm.ToggleCutAllCommand.CanExecute(null));
        Assert.Equal("Cut all", vm.CutAllButtonText);

        vm.ToggleCutAllCommand.Execute(null);
        Assert.Equal([1, 2], vm.Session.State.Cuts.ToArray());
        Assert.Equal("Uncut all", vm.CutAllButtonText);
        Assert.Equal("Remove all cuts", vm.CutAllTooltip);

        vm.ToggleCutAllCommand.Execute(null);
        Assert.Empty(vm.Session.State.Cuts);
        Assert.Equal("Cut all", vm.CutAllButtonText);
        Assert.Equal("Cut between all pages", vm.CutAllTooltip);
    }

    private Session CreateSession(int count) {
        Session session = new();
        SourceDocument source = Document(Path.Combine(_folder, "source.pdf"), count);
        session.AddSources([source], [source], 0);
        return session;
    }

    private static SourceDocument Document(string path, int pages) =>
        new(path, Path.GetFileName(path), Path.GetDirectoryName(path), false, [1], null,
            Enumerable.Repeat(new PageSize(595, 842), pages).ToList());

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private sealed class FakeComposer(int failAt = 0) : IPdfComposer {
        private int _calls;

        public async Task ComposeAsync(IReadOnlyList<OutputPage> pages, Func<Guid, SourceDocument> resolve, string targetPath,
            IProgress<double>? progress, CancellationToken cancellationToken) {
            if (++_calls == failAt) {
                throw new IOException("Composition failed.");
            }

            await File.WriteAllTextAsync(targetPath, string.Join(",", pages.Select(p => p.Page.PageIndex)), cancellationToken);
        }
    }

    private sealed class FakeView(string? path, bool replace) : IMainView {
        public bool WasSplit { get; private set; }

        public IReadOnlyList<string> Conflicts { get; private set; } = Array.Empty<string>();

        public Task<string?> PickSavePathAsync(bool split) {
            WasSplit = split;
            return Task.FromResult(path);
        }

        public Task<bool> ConfirmReplaceFilesAsync(IReadOnlyList<string> paths) {
            Conflicts = paths;
            return Task.FromResult(replace);
        }

        public Task<IReadOnlyList<string>> PickPdfFilesAsync(string? startFolder) => throw new NotSupportedException();

        public Task<string?> AskPasswordAsync(string fileName, bool wasWrongPassword) => throw new NotSupportedException();

        public Task<ImmutableArray<PageMarkup>?> EditPageAsync(OutputPage entry, SourceDocument document, IThumbnailRenderer renderer) =>
            throw new NotSupportedException();

        public void ScrollIntoView(SourceCardViewModel card) => throw new NotSupportedException();
    }
}
