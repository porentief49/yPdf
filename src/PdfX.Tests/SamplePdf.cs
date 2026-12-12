using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfX.Core.Impl;

namespace PdfX.Tests;

/// <summary>Creates small sample PDFs in code. Each page gets a distinct size so tests can recognise it after saving.</summary>
internal static class SamplePdf {
    public static string Create(string folder, string name, params (double Width, double Height)[] pages) =>
        Create(folder, name, null, null, pages);

    public static string Create(string folder, string name, string? userPassword, string? ownerPassword,
        params (double Width, double Height)[] pages) {
        PdfSharpReader.EnsureLicense();
        string path = Path.Combine(folder, name);
        using PdfDocument document = new();
        foreach ((double width, double height) in pages) {
            PdfPage page = document.AddPage();
            page.Width = XUnit.FromPoint(width);
            page.Height = XUnit.FromPoint(height);
            using XGraphics graphics = XGraphics.FromPdfPage(page);
            graphics.DrawRectangle(XBrushes.Black, 10, 10, width / 2, height / 4);
        }

        if (userPassword is not null) {
            document.SecuritySettings.UserPassword = userPassword;
        }

        if (ownerPassword is not null) {
            document.SecuritySettings.OwnerPassword = ownerPassword;
            document.SecuritySettings.PermitModifyDocument = false;
            document.SecuritySettings.PermitExtractContent = false;
        }

        document.Save(path);
        return path;
    }
}

/// <summary>A temporary folder that is deleted after the test.</summary>
internal sealed class TempFolder : IDisposable {
    public TempFolder() {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pdf-x-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose() {
        try {
            Directory.Delete(Path, recursive: true);
        } catch (IOException) {
        }
    }
}
