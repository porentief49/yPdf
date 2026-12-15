using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using YPdf.Core.Model;

namespace YPdf.Core.Impl.Pdfium;

/// <summary>Writes <see cref="PageMarkup"/> items as standard PDF annotations with appearance streams on a PDFium page.</summary>
internal static class PdfiumAnnotationWriter {
    private const double _kappa = 0.5522847498;

    public static void WriteAnnotations(IntPtr document, IntPtr page, IReadOnlyList<PageMarkup> markups, int sourceRotation) {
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
                    WriteFreeText(document, page, markup, left, bottom, boxWidth, boxHeight, sourceRotation);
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
                case MarkupKind.Signature:
                    WriteSignature(document, page, markup, left, bottom, boxWidth, boxHeight, sourceRotation);
                    break;
            }
        }
    }

    private static void WriteSignature(IntPtr document, IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth,
        float boxHeight, int sourceRotation) {
        if (markup.ImageWidth <= 0 || markup.ImageHeight <= 0 || markup.ImagePixels.IsDefaultOrEmpty) {
            return;
        }

        int expectedBytes = markup.ImageWidth * markup.ImageHeight * 4;
        if (markup.ImagePixels.Length < expectedBytes) {
            return;
        }

        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotStamp);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            PdfiumNative.RectF inner = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, 0f);
            PdfiumNative.AnnotSetRect(annot, ref inner);

            IntPtr imgObj = PdfiumNative.PageObjNewImageObj(document);
            if (imgObj == IntPtr.Zero) {
                return;
            }

            byte[] buffer = markup.ImagePixels.ToArray();
            GCHandle handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            IntPtr bitmap = IntPtr.Zero;
            bool attached = false;
            try {
                bitmap = PdfiumNative.BitmapCreateEx(
                    markup.ImageWidth,
                    markup.ImageHeight,
                    PdfiumNative.BitmapBgra,
                    handle.AddrOfPinnedObject(),
                    markup.ImageWidth * 4);
                if (bitmap == IntPtr.Zero || PdfiumNative.ImageObjSetBitmap(IntPtr.Zero, 0, imgObj, bitmap) == 0) {
                    return;
                }

                double w = Math.Max(1.0, inner.Right - inner.Left);
                double h = Math.Max(1.0, inner.Top - inner.Bottom);
                double x = inner.Left;
                double y = inner.Bottom;
                int totalRotation = PageRef.NormalizeRotation(sourceRotation + markup.ImageRotation);
                (double a, double b, double c, double d, double e, double f) = totalRotation switch {
                    90 => (0.0, -h, w, 0.0, x, y + h),
                    180 => (-w, 0.0, 0.0, -h, x + w, y + h),
                    270 => (0.0, h, -w, 0.0, x + w, y),
                    _ => (w, 0.0, 0.0, h, x, y),
                };
                PdfiumNative.ImageObjSetMatrix(imgObj, a, b, c, d, e, f);
                if (PdfiumNative.AnnotAppendObject(annot, imgObj) != 0) {
                    attached = true;
                }
            } finally {
                if (bitmap != IntPtr.Zero) {
                    PdfiumNative.BitmapDestroy(bitmap);
                }

                handle.Free();
                if (!attached) {
                    PdfiumNative.PageObjDestroy(imgObj);
                }
            }
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static void WriteFreeText(IntPtr document, IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth,
        float boxHeight, int sourceRotation) {
        if (string.IsNullOrEmpty(markup.Text)) {
            return;
        }

        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotStamp);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            PdfiumNative.RectF inner = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, 0f);
            PdfiumNative.AnnotSetRect(annot, ref inner);
            PdfiumNative.AnnotSetStringValue(annot, "Contents", markup.Text);

            if (HasAlpha(markup.FillColor)) {
                IntPtr fillPath = CreateBoxPath(inner);
                if (fillPath != IntPtr.Zero) {
                    (uint fr, uint fg, uint fb, uint fa) = UnpackColor(markup.FillColor);
                    PdfiumNative.PageObjSetFillColor(fillPath, fr, fg, fb, fa);
                    PdfiumNative.PathSetDrawMode(fillPath, PdfiumNative.FillModeAlternate, 0);
                    if (PdfiumNative.AnnotAppendObject(annot, fillPath) == 0) {
                        PdfiumNative.PageObjDestroy(fillPath);
                    }
                }
            }

            string pdfFont = ResolvePdfFont(markup.FontFamily, markup.IsBold, markup.IsItalic);

            (uint r, uint g, uint b, uint a) = UnpackColor(markup.InkColor);
            float fontSize = (float)markup.FontSize;
            float lineHeight = fontSize * 1.28f;
            float ascent = fontSize * 0.88f;
            float maxTextWidth = Math.Max(10f, inner.Right - inner.Left - 4f);
            List<string> lines = WrapLines(document, pdfFont, fontSize, markup.Text, maxTextWidth);

            for (int i = 0; i < lines.Count; i++) {
                if (string.IsNullOrEmpty(lines[i])) {
                    continue;
                }

                IntPtr textObj = PdfiumNative.PageObjNewTextObj(document, pdfFont, fontSize);
                if (textObj == IntPtr.Zero) {
                    continue;
                }

                PdfiumNative.TextSetText(textObj, lines[i]);
                PdfiumNative.PageObjSetFillColor(textObj, r, g, b, a);
                float x = inner.Left + 2f;
                float y = inner.Top - 2f - ascent - (i * lineHeight);
                PdfiumNative.PageObjTransform(textObj, 1, 0, 0, 1, x, y);
                if (PdfiumNative.AnnotAppendObject(annot, textObj) == 0) {
                    PdfiumNative.PageObjDestroy(textObj);
                }

                if (markup.IsUnderline) {
                    float lineWidth = MeasureTextWidth(document, pdfFont, fontSize, lines[i]);
                    if (lineWidth > 0.5f) {
                        float underlineY = y - (fontSize * 0.12f);
                        IntPtr underline = PdfiumNative.PageObjCreateNewPath(x, underlineY);
                        if (underline != IntPtr.Zero) {
                            PdfiumNative.PathLineTo(underline, x + lineWidth, underlineY);
                            PdfiumNative.PageObjSetStrokeColor(underline, r, g, b, a);
                            PdfiumNative.PageObjSetStrokeWidth(underline, Math.Max(0.5f, fontSize * 0.07f));
                            PdfiumNative.PathSetDrawMode(underline, PdfiumNative.FillModeNone, 1);
                            if (PdfiumNative.AnnotAppendObject(annot, underline) == 0) {
                                PdfiumNative.PageObjDestroy(underline);
                            }
                        }
                    }
                }
            }
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static string ResolvePdfFont(string fontFamily, bool isBold, bool isItalic) {
        return fontFamily switch {
            "Courier" or "Courier New" or "Consolas" => (isBold, isItalic) switch {
                (true, true) => "Courier-BoldOblique",
                (true, false) => "Courier-Bold",
                (false, true) => "Courier-Oblique",
                _ => "Courier",
            },
            "Times-Roman" or "Times New Roman" => (isBold, isItalic) switch {
                (true, true) => "Times-BoldItalic",
                (true, false) => "Times-Bold",
                (false, true) => "Times-Italic",
                _ => "Times-Roman",
            },
            _ => (isBold, isItalic) switch {
                (true, true) => "Helvetica-BoldOblique",
                (true, false) => "Helvetica-Bold",
                (false, true) => "Helvetica-Oblique",
                _ => "Helvetica",
            },
        };
    }

    private static List<string> WrapLines(IntPtr document, string pdfFont, float fontSize, string text, float maxWidth) {
        List<string> result = new();

        foreach (string rawLine in text.Replace("\r\n", "\n").Split('\n')) {
            if (string.IsNullOrEmpty(rawLine) || MeasureTextWidth(document, pdfFont, fontSize, rawLine) <= maxWidth) {
                result.Add(rawLine);
                continue;
            }

            string[] words = rawLine.Split(' ');
            StringBuilder current = new();
            foreach (string word in words) {
                string candidate = current.Length > 0 ? $"{current} {word}" : word;
                if (current.Length > 0 && MeasureTextWidth(document, pdfFont, fontSize, candidate) > maxWidth) {
                    result.Add(current.ToString());
                    current.Clear();
                }

                if (current.Length > 0) {
                    current.Append(' ');
                }

                current.Append(word);
            }

            result.Add(current.ToString());
        }

        return result;
    }

    private static float MeasureTextWidth(IntPtr document, string pdfFont, float fontSize, string text) {
        IntPtr probe = PdfiumNative.PageObjNewTextObj(document, pdfFont, fontSize);
        if (probe == IntPtr.Zero) {
            return text.Length * fontSize * 0.5f;
        }

        try {
            PdfiumNative.TextSetText(probe, text);
            return PdfiumNative.PageObjGetBounds(probe, out float left, out _, out float right, out _) != 0
                ? Math.Max(0f, right - left)
                : text.Length * fontSize * 0.5f;
        } finally {
            PdfiumNative.PageObjDestroy(probe);
        }
    }

    private static void WriteLine(IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation, bool isArrow) {
        if (markup.Points.Length < 2) {
            return;
        }

        // Use INK annotation so PDFium's FPDFAnnot_AppendObject builds a standard /AP stream with full alpha/stroke support.
        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotInk);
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
            PdfiumNative.AnnotAddInkStroke(annot, [p1, p2], 2);
            SetStroke(annot, markup.InkColor, markup.StrokeWidth);

            IntPtr linePath = PdfiumNative.PageObjCreateNewPath(p1.X, p1.Y);
            if (linePath != IntPtr.Zero) {
                PdfiumNative.PathLineTo(linePath, p2.X, p2.Y);
                if (isArrow) {
                    double dx = p2.X - p1.X;
                    double dy = p2.Y - p1.Y;
                    double len = Math.Sqrt((dx * dx) + (dy * dy));
                    if (len > 0.5) {
                        double ux = dx / len;
                        double uy = dy / len;
                        double headLen = Math.Max(8.0, markup.StrokeWidth * 3.5);
                        double headHalfWidth = headLen * 0.42;
                        double bx = p2.X - (ux * headLen);
                        double by = p2.Y - (uy * headLen);
                        float lx = (float)(bx - (uy * headHalfWidth));
                        float ly = (float)(by + (ux * headHalfWidth));
                        float rx = (float)(bx + (uy * headHalfWidth));
                        float ry = (float)(by - (ux * headHalfWidth));
                        PdfiumNative.PathMoveTo(linePath, lx, ly);
                        PdfiumNative.PathLineTo(linePath, p2.X, p2.Y);
                        PdfiumNative.PathLineTo(linePath, rx, ry);
                    }
                }

                (uint sr, uint sg, uint sb, uint sa) = UnpackColor(markup.InkColor);
                PdfiumNative.PageObjSetStrokeColor(linePath, sr, sg, sb, sa);
                PdfiumNative.PageObjSetStrokeWidth(linePath, (float)markup.StrokeWidth);
                PdfiumNative.PageObjSetLineCap(linePath, PdfiumNative.LineCapRound);
                PdfiumNative.PageObjSetLineJoin(linePath, PdfiumNative.LineJoinRound);
                PdfiumNative.PathSetDrawMode(linePath, PdfiumNative.FillModeNone, 1);
                if (PdfiumNative.AnnotAppendObject(annot, linePath) == 0) {
                    PdfiumNative.PageObjDestroy(linePath);
                }
            }
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static void WriteBox(IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation) {
        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotStamp);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            float pad = (float)Math.Max(1.0, markup.StrokeWidth / 2.0);
            PdfiumNative.RectF rect = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, pad);
            PdfiumNative.AnnotSetRect(annot, ref rect);

            PdfiumNative.RectF inner = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, 0f);
            IntPtr fillPath = CreateBoxPath(inner);
            IntPtr strokePath = CreateBoxPath(inner);
            AppendFillAndStroke(annot, fillPath, strokePath, markup.InkColor, markup.FillColor, markup.StrokeWidth);
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static void WriteEllipse(IntPtr page, PageMarkup markup, float boxLeft, float boxBottom, float boxWidth, float boxHeight,
        int sourceRotation) {
        IntPtr annot = PdfiumNative.PageCreateAnnot(page, PdfiumNative.AnnotStamp);
        if (annot == IntPtr.Zero) {
            return;
        }

        try {
            PdfiumNative.AnnotSetFlags(annot, PdfiumNative.AnnotFlagPrint);
            float pad = (float)Math.Max(1.0, markup.StrokeWidth / 2.0);
            PdfiumNative.RectF rect = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, pad);
            PdfiumNative.AnnotSetRect(annot, ref rect);

            PdfiumNative.RectF inner = MapRect(markup.X, markup.Y, markup.Width, markup.Height, boxLeft, boxBottom, boxWidth, boxHeight, sourceRotation, 0f);
            IntPtr fillPath = CreateEllipsePath(inner);
            IntPtr strokePath = CreateEllipsePath(inner);
            AppendFillAndStroke(annot, fillPath, strokePath, markup.InkColor, markup.FillColor, markup.StrokeWidth);
        } finally {
            PdfiumNative.PageCloseAnnot(annot);
        }
    }

    private static IntPtr CreateBoxPath(PdfiumNative.RectF inner) {
        IntPtr path = PdfiumNative.PageObjCreateNewPath(inner.Left, inner.Bottom);
        if (path != IntPtr.Zero) {
            PdfiumNative.PathLineTo(path, inner.Right, inner.Bottom);
            PdfiumNative.PathLineTo(path, inner.Right, inner.Top);
            PdfiumNative.PathLineTo(path, inner.Left, inner.Top);
            PdfiumNative.PathClose(path);
        }

        return path;
    }

    private static IntPtr CreateEllipsePath(PdfiumNative.RectF inner) {
        float cx = (inner.Left + inner.Right) * 0.5f;
        float cy = (inner.Bottom + inner.Top) * 0.5f;
        float rx = Math.Max(0.25f, (inner.Right - inner.Left) * 0.5f);
        float ry = Math.Max(0.25f, (inner.Top - inner.Bottom) * 0.5f);
        float ox = (float)(rx * _kappa);
        float oy = (float)(ry * _kappa);

        IntPtr path = PdfiumNative.PageObjCreateNewPath(cx + rx, cy);
        if (path != IntPtr.Zero) {
            PdfiumNative.PathBezierTo(path, cx + rx, cy + oy, cx + ox, cy + ry, cx, cy + ry);
            PdfiumNative.PathBezierTo(path, cx - ox, cy + ry, cx - rx, cy + oy, cx - rx, cy);
            PdfiumNative.PathBezierTo(path, cx - rx, cy - oy, cx - ox, cy - ry, cx, cy - ry);
            PdfiumNative.PathBezierTo(path, cx + ox, cy - ry, cx + rx, cy - oy, cx + rx, cy);
            PdfiumNative.PathClose(path);
        }

        return path;
    }

    private static void AppendFillAndStroke(IntPtr annot, IntPtr fillPath, IntPtr strokePath, uint inkColor, uint fillColor, double strokeWidth) {
        if (HasAlpha(fillColor) && fillPath != IntPtr.Zero) {
            (uint fr, uint fg, uint fb, uint fa) = UnpackColor(fillColor);
            PdfiumNative.PageObjSetFillColor(fillPath, fr, fg, fb, fa);
            PdfiumNative.PathSetDrawMode(fillPath, PdfiumNative.FillModeAlternate, 0);
            if (PdfiumNative.AnnotAppendObject(annot, fillPath) == 0) {
                PdfiumNative.PageObjDestroy(fillPath);
            }
        } else if (fillPath != IntPtr.Zero) {
            PdfiumNative.PageObjDestroy(fillPath);
        }

        if (strokePath != IntPtr.Zero) {
            (uint sr, uint sg, uint sb, uint sa) = UnpackColor(inkColor);
            PdfiumNative.PageObjSetStrokeColor(strokePath, sr, sg, sb, sa);
            PdfiumNative.PageObjSetStrokeWidth(strokePath, (float)strokeWidth);
            PdfiumNative.PageObjSetLineCap(strokePath, PdfiumNative.LineCapRound);
            PdfiumNative.PageObjSetLineJoin(strokePath, PdfiumNative.LineJoinRound);
            PdfiumNative.PathSetDrawMode(strokePath, PdfiumNative.FillModeNone, 1);
            if (PdfiumNative.AnnotAppendObject(annot, strokePath) == 0) {
                PdfiumNative.PageObjDestroy(strokePath);
            }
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

            IntPtr inkPath = PdfiumNative.PageObjCreateNewPath(points[0].X, points[0].Y);
            if (inkPath != IntPtr.Zero) {
                for (int i = 1; i < points.Length; i++) {
                    PdfiumNative.PathLineTo(inkPath, points[i].X, points[i].Y);
                }

                (uint sr, uint sg, uint sb, uint sa) = UnpackColor(markup.InkColor);
                PdfiumNative.PageObjSetStrokeColor(inkPath, sr, sg, sb, sa);
                PdfiumNative.PageObjSetStrokeWidth(inkPath, (float)markup.StrokeWidth);
                PdfiumNative.PageObjSetLineCap(inkPath, PdfiumNative.LineCapRound);
                PdfiumNative.PageObjSetLineJoin(inkPath, PdfiumNative.LineJoinRound);
                PdfiumNative.PathSetDrawMode(inkPath, PdfiumNative.FillModeNone, 1);
                if (PdfiumNative.AnnotAppendObject(annot, inkPath) == 0) {
                    PdfiumNative.PageObjDestroy(inkPath);
                }
            }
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
