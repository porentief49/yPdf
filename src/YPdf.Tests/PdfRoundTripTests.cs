using System.Collections.Immutable;
using YPdf.Core.Impl;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.Tests;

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
        string path = SamplePdf.CreateEncryptedUserOwner(_folder.Path, "secret.pdf");

        PdfPasswordRequiredException missing = await Assert.ThrowsAsync<PdfPasswordRequiredException>(() => Load(path));
        PdfPasswordRequiredException wrong = await Assert.ThrowsAsync<PdfPasswordRequiredException>(() => Load(path, "nope"));
        SourceDocument document = await Load(path, "owner");

        Assert.False(missing.WasWrongPassword);
        Assert.True(wrong.WasWrongPassword);
        Assert.Equal(1, document.PageCount);
    }

    [Fact]
    public async Task Load_ConcatenatedPdfs_LoadsAndComposes() {
        // Two complete PDFs glued together: PDFium repairs the cross-reference data on open.
        string a = SamplePdf.Create(_folder.Path, "a.pdf", (300, 400));
        string b = SamplePdf.Create(_folder.Path, "b.pdf", (500, 200), (200, 500));
        string path = Path.Combine(_folder.Path, "joined.pdf");
        byte[] joined = [.. File.ReadAllBytes(a), .. File.ReadAllBytes(b)];
        await File.WriteAllBytesAsync(path, joined);

        SourceDocument document = await Load(path);
        string target = Path.Combine(_folder.Path, "output.pdf");
        await new PdfiumComposer().ComposeAsync(document.AllPages().Select(OutputPage.Create).ToList(), _ => document, target, null,
            CancellationToken.None);

        SourceDocument saved = await Load(target);
        Assert.Equal(document.PageSizes, saved.PageSizes);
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
        OutputPage[] pages = [
            OutputPage.Create(new PageRef(b.Id, 0)),
            OutputPage.Create(new PageRef(a.Id, 1, 90)),
            OutputPage.Create(new PageRef(a.Id, 0)),
            OutputPage.Create(new PageRef(a.Id, 1)),
        ];
        string target = Path.Combine(_folder.Path, "output.pdf");
        List<double> progress = new();

        await new PdfiumComposer().ComposeAsync(pages, id => documents[id], target, new SyncProgress(progress), CancellationToken.None);

        SourceDocument saved = await Load(target);
        Assert.Equal(4, saved.PageCount);
        // Page 2 (index 1 of a.pdf, 310x410) is rotated 90 degrees, so its measured size is 410x310.
        Assert.Equal([new PageSize(500, 200), new PageSize(410, 310), new PageSize(300, 400), new PageSize(310, 410)], saved.PageSizes);
        Assert.Equal(1.0, progress[^1]);
        Assert.Single(Directory.GetFiles(_folder.Path, "*.tmp").Concat(Directory.GetFiles(_folder.Path, "output.pdf")));
    }

    [Fact]
    public async Task Compose_OverwritesALoadedSourceFile() {
        string path = SamplePdf.Create(_folder.Path, "a.pdf", (300, 400), (500, 200));
        SourceDocument a = await Load(path);

        await new PdfiumComposer().ComposeAsync([OutputPage.Create(new PageRef(a.Id, 1))], _ => a, path, null, CancellationToken.None);

        SourceDocument saved = await Load(path);
        Assert.Equal([new PageSize(500, 200)], saved.PageSizes);
    }

    [Fact]
    public async Task Compose_PasswordProtectedSource_Works() {
        SourceDocument a = await Load(SamplePdf.CreateEncryptedUserOwner(_folder.Path, "secret.pdf"), "owner");
        string target = Path.Combine(_folder.Path, "output.pdf");

        await new PdfiumComposer().ComposeAsync([OutputPage.Create(new PageRef(a.Id, 0))], _ => a, target, null, CancellationToken.None);

        Assert.True(File.Exists(target));
    }

    [Fact]
    public async Task LoadAndCompose_RestrictedPdfWithoutUserPassword_Works() {
        SourceDocument a = await Load(SamplePdf.CreateEncryptedOwnerOnly(_folder.Path, "restricted.pdf"));
        string target = Path.Combine(_folder.Path, "output.pdf");

        await new PdfiumComposer().ComposeAsync([OutputPage.Create(new PageRef(a.Id, 0))], _ => a, target, null, CancellationToken.None);

        Assert.True(File.Exists(target));
    }

    [Fact]
    public async Task Compose_WritesMarkupsAsVisibleAnnotations() {
        SourceDocument a = await Load(SamplePdf.Create(_folder.Path, "a.pdf", (300, 400)));
        OutputPage page = OutputPage.Create(new PageRef(a.Id, 0)) with {
            Markups = [
                new PageMarkup {
                    Kind = MarkupKind.Box,
                    X = 0.1, Y = 0.1, Width = 0.3, Height = 0.2,
                    InkColor = 0xFFFF0000, StrokeWidth = 4,
                },
                new PageMarkup {
                    Kind = MarkupKind.Ellipse,
                    X = 0.5, Y = 0.1, Width = 0.3, Height = 0.2,
                    InkColor = 0xFF0000FF, FillColor = 0xFFFFFF00, StrokeWidth = 2,
                },
                new PageMarkup {
                    Kind = MarkupKind.Line,
                    Points = [new(0.1, 0.4), new(0.8, 0.4)],
                    InkColor = 0xFF000000, StrokeWidth = 3,
                },
                new PageMarkup {
                    Kind = MarkupKind.Arrow,
                    Points = [new(0.1, 0.5), new(0.8, 0.6)],
                    InkColor = 0xFF008000, StrokeWidth = 3,
                },
                new PageMarkup {
                    Kind = MarkupKind.Freehand,
                    Points = [new(0.1, 0.7), new(0.3, 0.75), new(0.5, 0.72)],
                    InkColor = 0xFF000000, StrokeWidth = 2,
                },
                new PageMarkup {
                    Kind = MarkupKind.Text,
                    X = 0.1, Y = 0.82, Width = 0.6, Height = 0.1,
                    InkColor = 0xFF000000, FontSize = 14, Text = "Hello yPdf",
                },
            ],
        };
        string target = Path.Combine(_folder.Path, "annotated.pdf");

        await new PdfiumComposer().ComposeAsync([page], _ => a, target, null, CancellationToken.None);

        SourceDocument saved = await Load(target);
        PageImage rendered = await new PdfiumThumbnailRenderer().RenderAsync(saved, 0, 400, RenderPriority.Visible, CancellationToken.None);
        bool hasNonWhitePixel = false;
        for (int i = 0; i < rendered.Pixels.Length; i += 4) {
            if (rendered.Pixels[i] != 255 || rendered.Pixels[i + 1] != 255 || rendered.Pixels[i + 2] != 255) {
                hasNonWhitePixel = true;
                break;
            }
        }

        Assert.True(hasNonWhitePixel);
    }

    [Fact]
    public async Task Compose_WritesSignatureStampAsVisibleAnnotation() {
        SourceDocument a = await Load(SamplePdf.Create(_folder.Path, "a.pdf", (300, 400)));
        // 2x2 BGRA signature: top-left blue pixel (B=255, G=0, R=0, A=255), rest transparent
        ImmutableArray<byte> pixels = [
            255, 0, 0, 255, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0,
        ];
        OutputPage page = OutputPage.Create(new PageRef(a.Id, 0)) with {
            Markups = [
                new PageMarkup {
                    Kind = MarkupKind.Signature,
                    X = 0.2,
                    Y = 0.2,
                    Width = 0.5,
                    Height = 0.5,
                    ImageWidth = 2,
                    ImageHeight = 2,
                    ImagePixels = pixels,
                },
            ],
        };
        string target = Path.Combine(_folder.Path, "signed.pdf");

        await new PdfiumComposer().ComposeAsync([page], _ => a, target, null, CancellationToken.None);

        SourceDocument saved = await Load(target);
        PageImage rendered = await new PdfiumThumbnailRenderer().RenderAsync(saved, 0, 400, RenderPriority.Visible, CancellationToken.None);
        bool hasBluePixel = false;
        for (int i = 0; i < rendered.Pixels.Length; i += 4) {
            if (rendered.Pixels[i] > 180 && rendered.Pixels[i + 2] < 80) {
                hasBluePixel = true;
                break;
            }
        }

        Assert.True(hasBluePixel);
    }

    [Fact]
    public async Task Compose_WritesFreeTextAsVisibleAnnotation() {
        SourceDocument a = await Load(SamplePdf.Create(_folder.Path, "a.pdf", (300, 400)));
        OutputPage page = OutputPage.Create(new PageRef(a.Id, 0)) with {
            Markups = [
                new PageMarkup {
                    Kind = MarkupKind.Text,
                    X = 0.1, Y = 0.2, Width = 0.6, Height = 0.15,
                    InkColor = 0xFF0000FF, FillColor = 0x40FFFF00, FontSize = 18,
                    IsBold = true, IsItalic = true, IsUnderline = true,
                    Text = "Hello FreeText",
                },
            ],
        };
        string target = Path.Combine(_folder.Path, "freetext.pdf");

        await new PdfiumComposer().ComposeAsync([page], _ => a, target, null, CancellationToken.None);

        SourceDocument saved = await Load(target);
        PageImage rendered = await new PdfiumThumbnailRenderer().RenderAsync(saved, 0, 400, RenderPriority.Visible, CancellationToken.None);
        bool hasOpaqueBlueText = false;
        bool hasSemiTransparentYellowFill = false;
        for (int i = 0; i < rendered.Pixels.Length; i += 4) {
            byte b = rendered.Pixels[i];
            byte g = rendered.Pixels[i + 1];
            byte r = rendered.Pixels[i + 2];
            if (b > 200 && r < 50 && g < 50) {
                hasOpaqueBlueText = true;
            }

            if (r == 255 && g == 255 && b is >= 150 and <= 220) {
                hasSemiTransparentYellowFill = true;
            }
        }

        Assert.True(hasOpaqueBlueText);
        Assert.True(hasSemiTransparentYellowFill);
    }

    [Fact]
    public async Task Compose_SemiTransparentEllipseFill_BlendsWithWhiteBackground() {
        SourceDocument a = await Load(SamplePdf.Create(_folder.Path, "a.pdf", (300, 400)));
        OutputPage page = OutputPage.Create(new PageRef(a.Id, 0)) with {
            Markups = [
                new PageMarkup {
                    Kind = MarkupKind.Ellipse,
                    X = 0.2, Y = 0.2, Width = 0.6, Height = 0.6,
                    InkColor = 0xFFFF0000, FillColor = 0x40FFFF00, StrokeWidth = 6,
                },
            ],
        };
        string target = Path.Combine(_folder.Path, "semi.pdf");

        await new PdfiumComposer().ComposeAsync([page], _ => a, target, null, CancellationToken.None);

        SourceDocument saved = await Load(target);
        PageImage rendered = await new PdfiumThumbnailRenderer().RenderAsync(saved, 0, 400, RenderPriority.Visible, CancellationToken.None);
        int centerIdx = (((rendered.Height / 2) * rendered.Width) + (rendered.Width / 2)) * 4;
        byte b = rendered.Pixels[centerIdx];
        byte g = rendered.Pixels[centerIdx + 1];
        byte r = rendered.Pixels[centerIdx + 2];
        // ~25% yellow over white: R=255, G=255, B~191.
        Assert.Equal(255, r);
        Assert.Equal(255, g);
        Assert.InRange(b, 150, 220);

        // Top edge of the ellipse (y = 0.2) should have an opaque red stroke (G < 50, B < 50).
        int minGreen = 255;
        for (int dy = -6; dy <= 6; dy++) {
            int idx = (((int)(rendered.Height * 0.2) + dy) * rendered.Width + (rendered.Width / 2)) * 4;
            if (rendered.Pixels[idx + 2] > 200) {
                minGreen = Math.Min(minGreen, rendered.Pixels[idx + 1]);
            }
        }

        Assert.InRange(minGreen, 0, 50);
    }

    [Fact]
    public async Task Compose_LineAndArrow_RenderVisibly() {
        SourceDocument a = await Load(SamplePdf.Create(_folder.Path, "a.pdf", (300, 400)));
        OutputPage page = OutputPage.Create(new PageRef(a.Id, 0)) with {
            Markups = [
                new PageMarkup {
                    Kind = MarkupKind.Line,
                    Points = [new(0.1, 0.3), new(0.9, 0.3)],
                    InkColor = 0xFFFF0000, StrokeWidth = 6,
                },
                new PageMarkup {
                    Kind = MarkupKind.Arrow,
                    Points = [new(0.1, 0.7), new(0.9, 0.7)],
                    InkColor = 0xFF0000FF, StrokeWidth = 6,
                },
            ],
        };
        string target = Path.Combine(_folder.Path, "lines.pdf");

        await new PdfiumComposer().ComposeAsync([page], _ => a, target, null, CancellationToken.None);

        SourceDocument saved = await Load(target);
        PageImage rendered = await new PdfiumThumbnailRenderer().RenderAsync(saved, 0, 400, RenderPriority.Visible, CancellationToken.None);
        int lineIdx = (((int)(rendered.Height * 0.3) * rendered.Width) + (rendered.Width / 2)) * 4;
        int arrowIdx = (((int)(rendered.Height * 0.7) * rendered.Width) + (rendered.Width / 2)) * 4;
        Assert.True(rendered.Pixels[lineIdx + 2] > 200 && rendered.Pixels[lineIdx + 1] < 50);
        Assert.True(rendered.Pixels[arrowIdx] > 200 && rendered.Pixels[arrowIdx + 1] < 50);
    }

    private sealed class SyncProgress : IProgress<double> {
        private readonly List<double> _values;

        public SyncProgress(List<double> values) => _values = values;

        public void Report(double value) => _values.Add(value);
    }
}
