using System.Globalization;
using System.Text;

namespace YPdf.Screenshots;

internal static class DemoPdfFactory {
    private enum LayoutStyle {
        Report,
        Sidebar,
        Diagram,
    }

    public static IReadOnlyList<string> CreateDemoPdfs(string folder) {
        Directory.CreateDirectory(folder);

        string q3 = Path.Combine(folder, "Q3-Report.pdf");
        File.WriteAllBytes(q3, BuildDocument(
            "Q3 Financial Report",
            5,
            (0.90, 0.42, 0.10),
            (0.99, 0.94, 0.88),
            LayoutStyle.Report));

        string appendix = Path.Combine(folder, "Appendix.pdf");
        File.WriteAllBytes(appendix, BuildDocument(
            "Appendix",
            4,
            (0.08, 0.60, 0.45),
            (0.89, 0.97, 0.94),
            LayoutStyle.Sidebar));

        string specs = Path.Combine(folder, "Specs-v2.pdf");
        File.WriteAllBytes(specs, BuildDocument(
            "Technical Specification",
            6,
            (0.42, 0.32, 0.90),
            (0.93, 0.91, 0.99),
            LayoutStyle.Diagram));

        return [q3, appendix, specs];
    }

    private static byte[] BuildDocument(
        string title,
        int pageCount,
        (double R, double G, double B) primaryColor,
        (double R, double G, double B) tintColor,
        LayoutStyle style) {
        List<string> objects = [];
        objects.Add("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n");
        objects.Add("3 0 obj << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >> endobj\n");

        List<int> pageIds = [];
        int nextId = 4;
        for (int i = 0; i < pageCount; i++) {
            int pageId = nextId++;
            int contentId = nextId++;
            pageIds.Add(pageId);

            string content = BuildPageContent(title, i + 1, primaryColor, tintColor, style);
            objects.Add(
                $"{pageId} 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {contentId} 0 R >> endobj\n");
            objects.Add($"{contentId} 0 obj << /Length {content.Length} >> stream\n{content}\nendstream endobj\n");
        }

        string kids = string.Join(" ", pageIds.Select(id => $"{id} 0 R"));
        objects.Insert(1, $"2 0 obj << /Type /Pages /Kids [{kids}] /Count {pageCount} >> endobj\n");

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

    private static string BuildPageContent(
        string title,
        int pageNumber,
        (double R, double G, double B) primary,
        (double R, double G, double B) tint,
        LayoutStyle style) {
        StringBuilder sb = new();
        CultureInfo inv = CultureInfo.InvariantCulture;

        switch (style) {
            case LayoutStyle.Report:
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 0 770 595 72 re f\n", tint.R, tint.G, tint.B);
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 48 770 499 8 re f\n", primary.R, primary.G, primary.B);
                sb.Append("BT /F1 18 Tf 0.14 0.12 0.10 rg 48 800 Td (")
                    .Append(EscapePdfString($"{title} - Page {pageNumber}"))
                    .Append(") Tj ET\n");
                WriteLines(sb, inv, 48, 720, 499, 7, primary);
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 48 110 499 220 re f\n", tint.R, tint.G, tint.B);
                for (int bar = 0; bar < 5; bar++) {
                    double h = 55 + ((bar * 31 + pageNumber * 23) % 130);
                    double x = 80 + bar * 92;
                    sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg {3:F1} 130 52 {4:F1} re f\n", primary.R, primary.G, primary.B, x, h);
                }

                break;

            case LayoutStyle.Sidebar:
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 0 0 155 842 re f\n", tint.R, tint.G, tint.B);
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 0 780 155 62 re f\n", primary.R, primary.G, primary.B);
                sb.Append("BT /F1 18 Tf 0.10 0.16 0.14 rg 182 795 Td (")
                    .Append(EscapePdfString($"{title} - Page {pageNumber}"))
                    .Append(") Tj ET\n");
                WriteLines(sb, inv, 182, 740, 365, 6, primary);
                WriteLines(sb, inv, 182, 490, 365, 6, primary);
                break;

            case LayoutStyle.Diagram:
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 48 740 499 56 re f\n", primary.R, primary.G, primary.B);
                sb.Append("BT /F1 18 Tf 1 1 1 rg 66 762 Td (")
                    .Append(EscapePdfString($"{title} - Page {pageNumber}"))
                    .Append(") Tj ET\n");
                WriteLines(sb, inv, 48, 690, 499, 5, primary);
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 48 160 235 280 re f\n", tint.R, tint.G, tint.B);
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 312 160 235 280 re f\n", tint.R, tint.G, tint.B);
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 78 360 175 40 re f\n", primary.R, primary.G, primary.B);
                sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg 342 260 175 40 re f\n", primary.R, primary.G, primary.B);
                break;
        }

        return sb.ToString();
    }

    private static void WriteLines(
        StringBuilder sb,
        CultureInfo inv,
        double x,
        double startY,
        double maxW,
        int count,
        (double R, double G, double B) primary) {
        sb.AppendFormat(inv, "{0:F2} {1:F2} {2:F2} rg {3:F1} {4:F1} 170 12 re f\n", primary.R, primary.G, primary.B, x, startY);
        double y = startY - 26;
        for (int i = 0; i < count; i++) {
            double w = i == count - 1 ? maxW * 0.62 : maxW - ((i * 29) % 55);
            sb.AppendFormat(inv, "0.83 0.85 0.89 rg {0:F1} {1:F1} {2:F1} 9 re f\n", x, y, w);
            y -= 20;
        }
    }

    private static string EscapePdfString(string text) =>
        text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
}
