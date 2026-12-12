using PdfSharp;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PdfX.Core.Impl;

/// <summary>Opens PDFs with PDFsharp for importing pages. All PDFsharp use goes through <see cref="EnsureLicense"/>.</summary>
public static class PdfSharpReader {
    private static readonly Lazy<bool> _license = new(() => {
        PdfSharpLicense.SetAgplLicense();
        return true;
    });

    /// <summary>PDFsharp 6.5+ is AGPL-3.0 licensed and refuses to work until a license is set; pdf-x uses the AGPL.</summary>
    public static void EnsureLicense() => _ = _license.Value;

    public static PdfDocument OpenForImport(byte[] content, string? password) {
        EnsureLicense();
        MemoryStream stream = new(content, writable: false);
        return password is null
            ? PdfReader.Open(stream, PdfDocumentOpenMode.Import)
            : PdfReader.Open(stream, password, PdfDocumentOpenMode.Import);
    }
}
