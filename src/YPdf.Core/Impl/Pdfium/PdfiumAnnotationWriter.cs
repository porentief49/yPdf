using System.Globalization;
using System.Text;
using YPdf.Core.Model;

namespace YPdf.Core.Impl.Pdfium;

/// <summary>Writes <see cref="PageMarkup"/> items as standard PDF annotations with appearance streams on a PDFium page.</summary>
internal static class PdfiumAnnotationWriter {
    private const double _kappa = 0.5522847498;

    public static void WriteAnnotations(IntPtr page, IReadOnlyList<PageMarkup> markups, int sourceRotation) {
        if (markups.Count == 0) {
            return;
        }

        if (PdfiumNative.PageGetCropBox(page, out float left, out float bottom, out float right, out float top) == 0 &&
            PdfiumNative.PageGetMediaBox(page, out left, out bottom, out right, out top) == 0) {
            left = 0;
            bottom = 0;
            right = PdfiumNative.GetPageWidthF(page);
            top = PdfiumNative.GetPageHeightF(page);
        }

        float boxWidth = Math.Max(1f, right - left);
        float boxHeight = Math.Max(1f, top - bottom);

        foreach (PageMarkup markup in markups) {
            switch (markup.Kind) {
                case MarkupKind.Text:
                    WriteFreeText(page, markup, left, bottom, boxWidth, boxHeight, sourceRotation);
                    break;
                case MarkupKind.Line:
                case MarkupKind.Arrow:
                    WriteLine(page, markup, left, bottom, boxWidth, boxHeight, sourceRotation, markup.Kind == MarkupKind.Arrow);
                    break;
                case MarkupKind.Box:
                    WriteBox(page, markup, left, bottom, boxWidth, boxHeight, sourceRotation);
                    break;
                case MarkupKind.Ellipse:
                    WriteEllipse(page, markup, left, bottom, boxWidth, boxHeight, sourceRotation);
                    break;
                case MarkupKind.Freehand:
                    WriteInk(page, markup, left, bottom, boxWidth, boxHeight, sourceRotation);
                    break;
            }
        }
    }

    private static void WriteFreeText(IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation) {
        if (string.IsNullOrEmpty(markup.Text)) {
            return;
        }

        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotFreeText);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            PdfiumNative.RectF rect = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, 2f);
            PdfiumNative.AnnotSetRect(annot, ref rect);
            PdfiumNative.AnnotSetBorder(annot, 0f, 0f, 0f);

            (uint r, uint g, uint b, uint a) = UnpackColor(markup.InkColor);
            PdfiumNative.AnnotSetColor(annot, PdfiumNative.AnnotColorTypeColor, r, g, b, a);
            if (HasAlpha(markup.FillColor)) {
                (uint fr, uint fg, uint fb, uint fa) = UnpackColor(markup.FillColor);
                PdfiumNative.AnnotSetColor(annot, PdfiumNative.AnnotColorTypeInterior, fr, fg, fb, fa);
            }

            string da = string.Format(CultureInfo.InvariantCulture, "/Helv {0:0.##} Tf {1:0.###} {2:0.###} {3:0.###} rg",
                markup.FontSize, r / 255.0, g / 255.0, b / 255.0);
            PdfiumNative.AnnotSetStringValue(annot, "DA", da);
            PdfiumNative.AnnotSetStringValue(annot, "Contents", markup.Text);
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static void WriteLine(IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation, bool isArrow) {
        if (markup.Points.Length < 2) {
            return;
        }

        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotLine);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            PdfiumNative.PointF p1 = MapPoint(markup.Points[0].X, markup.Points[0].Y, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation);
            PdfiumNative.PointF p2 = MapPoint(markup.Points[^1].X, markup.Points[^1].Y, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation);
            float pad = (float)Math.Max(markup.StrokeWidth, isArrow ? markup.StrokeWidth * 4.5 + 4 : 4);
            PdfiumNative.RectF rect = new() {
                Left = Math.Min(p1.X, p2.X) - pad,
                Bottom = Math.Min(p1.Y, p2.Y) - pad,
                Right = Math.Max(p1.X, p2.X) + pad,
                Top = Math.Max(p1.Y, p2.Y) + pad,
            };
            PdfiumNative.AnnotSetRect(annot, ref rect);
            SetStroke(annot, markup.InkColor, markup.StrokeWidth);

            StringBuilder ap = new();
            ap.Append("q 1 J 1 j ");
            AppendStrokeColor(ap, markup.InkColor);
            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} w {1:0.##} {2:0.##} m {3:0.##} {4:0.##} l S ",
                markup.StrokeWidth, p1.X, p1.Y, p2.X, p2.Y);

            if (isArrow) {
                double dx = p2.X - p1.X;
                double dy = p2.Y - p1.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len > 0.5) {
                    double ux = dx / len;
                    double uy = dy / len;
                    double headLen = Math.Max(8.0, markup.StrokeWidth * 3.5);
                    double headHalfWidth = headLen * 0.42;
                    double bx = p2.X - ux * headLen;
                    double by = p2.Y - uy * headLen;
                    double lx = bx - uy * headHalfWidth;
                    double ly = by + ux * headHalfWidth;
                    double rx = bx + uy * headHalfWidth;
                    double ry = by - ux * headHalfWidth;
                    ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} m {2:0.##} {3:0.##} l {4:0.##} {5:0.##} l S ",
                        lx, ly, p2.X, p2.Y, rx, ry);
                }
            }

            ap.Append('Q');
            PdfiumNative.AnnotSetAP(annot, PdfiumNative.AnnotAppearanceNormal, ap.ToString());
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static void WriteBox(IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation) {
        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotSquare);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            float pad = (float)Math.Max(1.0, markup.StrokeWidth / 2.0);
            PdfiumNative.RectF rect = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, pad);
            PdfiumNative.AnnotSetRect(annot, ref rect);
            SetStroke(annot, markup.InkColor, markup.StrokeWidth);
            bool hasFill = HasAlpha(markup.FillColor);
            if (hasFill) {
                (uint fr, uint fg, uint fb, uint fa) = UnpackColor(markup.FillColor);
                PdfiumNative.AnnotSetColor(annot, PdfiumNative.AnnotColorTypeInterior, fr, fg, fb, fa);
            }

            PdfiumNative.RectF inner = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, 0f);
            float w = Math.Max(0.5f, inner.Right - inner.Left);
            float h = Math.Max(0.5f, inner.Top - inner.Bottom);
            StringBuilder ap = new();
            ap.Append("q ");
            AppendStrokeColor(ap, markup.InkColor);
            if (hasFill) {
                AppendFillColor(ap, markup.FillColor);
            }

            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} w {1:0.##} {2:0.##} {3:0.##} {4:0.##} re {5} Q",
                markup.StrokeWidth, inner.Left, inner.Bottom, w, h, hasFill ? "B" : "S");
            PdfiumNative.AnnotSetAP(annot, PdfiumNative.AnnotAppearanceNormal, ap.ToString());
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static void WriteEllipse(IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation) {
        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotCircle);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            float pad = (float)Math.Max(1.0, markup.StrokeWidth / 2.0);
            PdfiumNative.RectF rect = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, pad);
            PdfiumNative.AnnotSetRect(annot, ref rect);
            SetStroke(annot, markup.InkColor, markup.StrokeWidth);
            bool hasFill = HasAlpha(markup.FillColor);
            if (hasFill) {
                (uint fr, uint fg, uint fb, uint fa) = UnpackColor(markup.FillColor);
                PdfiumNative.AnnotSetColor(annot, PdfiumNative.AnnotColorTypeInterior, fr, fg, fb, fa);
            }

            PdfiumNative.RectF inner = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, 0f);
            double cx = (inner.Left + inner.Right) * 0.5;
            double cy = (inner.Bottom + inner.Top) * 0.5;
            double rx = Math.Max(0.25, (inner.Right - inner.Left) * 0.5);
            double ry = Math.Max(0.25, (inner.Top - inner.Bottom) * 0.5);
            double ox = rx * _kappa;
            double oy = ry * _kappa;

            StringBuilder ap = new();
            ap.Append("q ");
            AppendStrokeColor(ap, markup.InkColor);
            if (hasFill) {
                AppendFillColor(ap, markup.FillColor);
            }

            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} w ", markup.StrokeWidth);
            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} m ", cx + rx, cy);
            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} {2:0.##} {3:0.##} {4:0.##} {5:0.##} c ",
                cx + rx, cy + oy, cx + ox, cy + ry, cx, cy + ry);
            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} {2:0.##} {3:0.##} {4:0.##} {5:0.##} c ",
                cx - ox, cy + ry, cx - rx, cy + oy, cx - rx, cy);
            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} {2:0.##} {3:0.##} {4:0.##} {5:0.##} c ",
                cx - rx, cy - oy, cx - ox, cy - ry, cx, cy - ry);
            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} {2:0.##} {3:0.##} {4:0.##} {5:0.##} c ",
                cx + ox, cy - ry, cx + rx, cy - oy, cx + rx, cy);
            ap.AppendFormat(CultureInfo.InvariantCulture, "{0} Q", hasFill ? "B" : "S");
            PdfiumNative.AnnotSetAP(annot, PdfiumNative.AnnotAppearanceNormal, ap.ToString());
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static void WriteInk(IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation) {
        if (markup.Points.Length < 2) {
            return;
        }

        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotInk);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            PdfiumNative.PointF[] points = new PdfiumNative.PointF[markup.Points.Length];
            float minX = float.MaxValue;
            float minY = float.MaxValue;
            float maxX = float.MinValue;
            float maxY = float.MinValue;
            for (int i = 0; i < markup.Points.Length; i++) {
                PdfiumNative.PointF pt = MapPoint(markup.Points[i].X, markup.Points[i].Y, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation);
                points[i] = pt;
                minX = Math.Min(minX, pt.X);
                minY = Math.Min(minY, pt.Y);
                maxX = Math.Max(maxX, pt.X);
                maxY = Math.Max(maxY, pt.Y);
            }

            float pad = (float)Math.Max(2.0, markup.StrokeWidth);
            PdfiumNative.RectF rect = new() {
                Left = minX - pad,
                Bottom = minY - pad,
                Right = maxX + pad,
                Top = maxY + pad,
            };
            PdfiumNative.AnnotSetRect(annot, ref rect);
            PdfiumNative.AnnotAddInkStroke(annot, points, (nuint)points.Length);
            SetStroke(annot, markup.InkColor, markup.StrokeWidth);

            StringBuilder ap = new();
            ap.Append("q 1 J 1 j ");
            AppendStrokeColor(ap, markup.InkColor);
            ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} w {1:0.##} {2:0.##} m ", markup.StrokeWidth, points[0].X, points[0].Y);
            for (int i = 1; i < points.Length; i++) {
                ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} l ", points[i].X, points[i].Y);
            }

            ap.Append("S Q");
            PdfiumNative.AnnotSetAP(annot, PdfiumNative.AnnotAppearanceNormal, ap.ToString());
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static void SetStroke(IntPtr annot, uint color, double strokeWidth) {
        (uint r, uint g, uint b, uint a) = UnpackColor(color);
        PdfiumNative.AnnotSetColor(annot, PdfiumNative.AnnotColorTypeColor, r, g, b, a);
        PdfiumNative.AnnotSetBorder(annot, 0f, 0f, (float)strokeWidth);
    }

    private static void AppendStrokeColor(StringBuilder ap, uint color) {
        (uint r, uint g, uint b, _) = UnpackColor(color);
        ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.###} {1:0.###} {2:0.###} RG ", r / 255.0, g / 255.0, b / 255.0);
    }

    private static void AppendFillColor(StringBuilder ap, uint color) {
        (uint r, uint g, uint b, _) = UnpackColor(color);
        ap.AppendFormat(CultureInfo.InvariantCulture, "{0:0.###} {1:0.###} {2:0.###} rg ", r / 255.0, g / 255.0, b / 255.0);
    }

    private static bool HasAlpha(uint argb) => (argb >> 24) != 0;

    private static (uint R, uint G, uint B, uint A) UnpackColor(uint argb) => (
        (argb >> 16) & 0xFF,
        (argb >> 8) & 0xFF,
        argb & 0xFF,
        (argb >> 24) & 0xFF);

    private static PdfiumNative.RectF MapRect(double nx, double ny, double nw, double nh, float boxLeft, float boxBottom,
        float boxWidth, float boxHeight, int sourceRotation, float pad) {
        PdfiumNative.PointF a = MapPoint(nx, ny, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation);
        PdfiumNative.PointF b = MapPoint(nx + nw, ny + nh, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation);
        return new PdfiumNative.RectF {
            Left = Math.Min(a.X, b.X) - pad,
            Bottom = Math.Min(a.Y, b.Y) - pad,
            Right = Math.Max(a.X, b.X) + pad,
            Top = Math.Max(a.Y, b.Y) + pad,
        };
    }

    private static PdfiumNative.PointF MapPoint(double nx, double ny, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation) {
        (double u, double v) = (sourceRotation & 3) switch {
            1 => (ny, nx),
            2 => (1.0 - nx, ny),
            3 => (1.0 - ny, 1.0 - nx),
            _ => (nx, 1.0 - ny),
        };
        return new PdfiumNative.PointF {
            X = (float)(boxLeft + u * boxWidth),
            Y = (float)(boxBottom + v * boxHeight),
        };
    }
}
