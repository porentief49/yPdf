using System.Globalization;
using System.Text;

namespace YPdf.Tests;

/// <summary>Creates small sample PDFs in code. Each page gets a distinct size so tests can recognise it after saving.</summary>
internal static class SamplePdf {
    // Minimal 1-page (300x400) encrypted PDFs generated once so tests have no PDFsharp dependency.
    private const string _userOwnerBase64 =
        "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";

    private const string _ownerOnlyBase64 =
        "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";

    public static string Create(string folder, string name, params (double Width, double Height)[] pages) {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, BuildPdf(pages));
        return path;
    }

    public static string CreateEncryptedUserOwner(string folder, string name) {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, Convert.FromBase64String(_userOwnerBase64));
        return path;
    }

    public static string CreateEncryptedOwnerOnly(string folder, string name) {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, Convert.FromBase64String(_ownerOnlyBase64));
        return path;
    }

    private static byte[] BuildPdf((double Width, double Height)[] pages) {
        List<string> objects = [];
        objects.Add("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n");
        string kids = string.Join(" ", Enumerable.Range(0, pages.Length).Select(i => $"{3 + (i * 2)} 0 R"));
        objects.Add($"2 0 obj << /Type /Pages /Kids [{kids}] /Count {pages.Length} >> endobj\n");
        for (int i = 0; i < pages.Length; i++) {
            int pId = 3 + (i * 2);
            int cId = 4 + (i * 2);
            (double w, double h) = pages[i];
            string content = string.Format(CultureInfo.InvariantCulture, "0 0 0 rg 10 10 {0} {1} re f", w / 2, h / 4);
            string mediaBox = string.Format(CultureInfo.InvariantCulture, "[0 0 {0} {1}]", w, h);
            objects.Add($"{pId} 0 obj << /Type /Page /Parent 2 0 R /MediaBox {mediaBox} /Contents {cId} 0 R >> endobj\n");
            objects.Add($"{cId} 0 obj << /Length {content.Length} >> stream\n{content}\nendstream endobj\n");
        }

        using MemoryStream ms = new();
        void WriteAscii(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        WriteAscii("%PDF-1.4\n");
        List<long> offsets = [0];
        foreach (string obj in objects) {
            offsets.Add(ms.Position);
            WriteAscii(obj);
        }

        long xrefPos = ms.Position;
        WriteAscii($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) {
            WriteAscii(string.Format(CultureInfo.InvariantCulture, "{0:D10} 00000 n \n", offsets[i]));
        }

        WriteAscii($"trailer << /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
        return ms.ToArray();
    }
}

/// <summary>A temporary folder that is deleted after the test.</summary>
internal sealed class TempFolder : IDisposable {
    public TempFolder() {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "yPdf-tests", Guid.NewGuid().ToString("N"));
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
