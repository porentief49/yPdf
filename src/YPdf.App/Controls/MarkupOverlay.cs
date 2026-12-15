using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using YPdf.App.Services;
using YPdf.Core.Model;

namespace YPdf.App.Controls;

/// <summary>
/// Renders <see cref="PageMarkup"/> items scaled to the control's bounds. Used both in output thumbnails and in the
/// Page Editor canvas.
/// </summary>
public sealed class MarkupOverlay : Control {
    private static readonly Dictionary<(int Width, int Height, int Length, int Hash), WriteableBitmap> _signatureBitmapCache = new();
    private static readonly Color _accentColor = Color.Parse("#7C74FF");
    private static readonly Pen _selectionPen = new(new SolidColorBrush(_accentColor), 1.5, new DashStyle([4, 3], 0));
    private static readonly Pen _handleBorderPen = new(new SolidColorBrush(_accentColor), 1.5);
    private static readonly IBrush _handleFill = Brushes.White;

    public static readonly StyledProperty<ImmutableArray<PageMarkup>> MarkupsProperty =
        AvaloniaProperty.Register<MarkupOverlay, ImmutableArray<PageMarkup>>(nameof(Markups), ImmutableArray<PageMarkup>.Empty);

    public static readonly StyledProperty<double> PageWidthPointsProperty =
        AvaloniaProperty.Register<MarkupOverlay, double>(nameof(PageWidthPoints), 595.0);

    public static readonly StyledProperty<Guid?> SelectedMarkupIdProperty =
        AvaloniaProperty.Register<MarkupOverlay, Guid?>(nameof(SelectedMarkupId));

    public static readonly StyledProperty<Guid?> EditingMarkupIdProperty =
        AvaloniaProperty.Register<MarkupOverlay, Guid?>(nameof(EditingMarkupId));

    static MarkupOverlay() {
        AffectsRender<MarkupOverlay>(MarkupsProperty, PageWidthPointsProperty, SelectedMarkupIdProperty, EditingMarkupIdProperty);
    }

    public MarkupOverlay() {
        IsHitTestVisible = false;
    }

    public ImmutableArray<PageMarkup> Markups {
        get => GetValue(MarkupsProperty);
        set => SetValue(MarkupsProperty, value);
    }

    public double PageWidthPoints {
        get => GetValue(PageWidthPointsProperty);
        set => SetValue(PageWidthPointsProperty, value);
    }

    public Guid? SelectedMarkupId {
        get => GetValue(SelectedMarkupIdProperty);
        set => SetValue(SelectedMarkupIdProperty, value);
    }

    public Guid? EditingMarkupId {
        get => GetValue(EditingMarkupIdProperty);
        set => SetValue(EditingMarkupIdProperty, value);
    }

    public override void Render(DrawingContext context) {
        ImmutableArray<PageMarkup> markups = Markups;
        if (markups.IsDefaultOrEmpty || Bounds.Width <= 0 || Bounds.Height <= 0) {
            return;
        }

        double w = Bounds.Width;
        double h = Bounds.Height;
        double scale = w / Math.Max(1.0, PageWidthPoints);

        foreach (PageMarkup markup in markups) {
            RenderMarkup(context, markup, w, h, scale);
        }

        if (SelectedMarkupId is Guid selectedId) {
            PageMarkup? selected = markups.FirstOrDefault(m => m.Id == selectedId);
            if (selected is not null) {
                RenderSelection(context, selected, w, h);
            }
        }
    }

    private void RenderMarkup(DrawingContext context, PageMarkup markup, double w, double h, double scale) {
        IBrush? fill = (markup.FillColor >> 24) != 0 ? new SolidColorBrush(Color.FromUInt32(markup.FillColor)) : null;
        IBrush ink = new SolidColorBrush(Color.FromUInt32(markup.InkColor));
        double strokePx = Math.Max(0.75, markup.StrokeWidth * scale);
        Pen pen = new(ink, strokePx, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        switch (markup.Kind) {
            case MarkupKind.Box: {
                    Rect rect = new(markup.X * w, markup.Y * h, Math.Max(1, markup.Width * w), Math.Max(1, markup.Height * h));
                    context.DrawRectangle(fill, pen, rect);
                    break;
                }
            case MarkupKind.Ellipse: {
                    double rx = Math.Max(0.5, markup.Width * w * 0.5);
                    double ry = Math.Max(0.5, markup.Height * h * 0.5);
                    Point center = new((markup.X * w) + rx, (markup.Y * h) + ry);
                    context.DrawEllipse(fill, pen, center, rx, ry);
                    break;
                }
            case MarkupKind.Line:
            case MarkupKind.Arrow: {
                    if (markup.Points.Length < 2) {
                        break;
                    }

                    Point p1 = new(markup.Points[0].X * w, markup.Points[0].Y * h);
                    Point p2 = new(markup.Points[^1].X * w, markup.Points[^1].Y * h);
                    context.DrawLine(pen, p1, p2);
                    if (markup.Kind == MarkupKind.Arrow) {
                        DrawArrowHead(context, pen, p1, p2, strokePx);
                    }

                    break;
                }
            case MarkupKind.Freehand: {
                    if (markup.Points.Length < 2) {
                        break;
                    }

                    StreamGeometry geometry = new();
                    using (StreamGeometryContext ctx = geometry.Open()) {
                        ctx.BeginFigure(new Point(markup.Points[0].X * w, markup.Points[0].Y * h), false);
                        for (int i = 1; i < markup.Points.Length; i++) {
                            ctx.LineTo(new Point(markup.Points[i].X * w, markup.Points[i].Y * h));
                        }

                        ctx.EndFigure(false);
                    }

                    context.DrawGeometry(null, pen, geometry);
                    break;
                }
            case MarkupKind.Text: {
                    if (EditingMarkupId == markup.Id) {
                        break;
                    }

                    Rect rect = new(markup.X * w, markup.Y * h, Math.Max(4, markup.Width * w), Math.Max(4, markup.Height * h));
                    using (PushRotation(context, markup.TextRotation, rect.Center)) {
                        if (fill is not null) {
                            context.DrawRectangle(fill, null, rect);
                        }

                        if (!string.IsNullOrEmpty(markup.Text)) {
                            double fontSize = Math.Max(2.0, markup.FontSize * scale);
                            Typeface typeface = new(
                                ResolveDisplayFont(markup.FontFamily),
                                markup.IsItalic ? FontStyle.Italic : FontStyle.Normal,
                                markup.IsBold ? FontWeight.Bold : FontWeight.Normal);
                            FormattedText formatted = new(
                                markup.Text,
                                CultureInfo.CurrentUICulture,
                                FlowDirection.LeftToRight,
                                typeface,
                                fontSize,
                                ink) {
                                MaxTextWidth = Math.Max(1.0, rect.Width - (4 * scale)),
                            };
                            if (markup.IsUnderline) {
                                formatted.SetTextDecorations(TextDecorations.Underline);
                            }

                            context.DrawText(formatted, new Point(rect.X + (2 * scale), rect.Y + (2 * scale)));
                        }
                    }

                    break;
                }
            case MarkupKind.Signature: {
                    if (markup.ImageWidth <= 0 || markup.ImageHeight <= 0 || markup.ImagePixels.IsDefaultOrEmpty) {
                        break;
                    }

                    Rect rect = new(markup.X * w, markup.Y * h, Math.Max(4, markup.Width * w), Math.Max(4, markup.Height * h));
                    WriteableBitmap bitmap = GetOrCreateSignatureBitmap(markup);
                    using (PushRotation(context, markup.ImageRotation, rect.Center)) {
                        context.DrawImage(bitmap, new Rect(0, 0, markup.ImageWidth, markup.ImageHeight), rect);
                    }

                    break;
                }
        }
    }

    private static WriteableBitmap GetOrCreateSignatureBitmap(PageMarkup markup) {
        int hash = ComputePixelSampleHash(markup.ImagePixels);
        (int ImageWidth, int ImageHeight, int Length, int hash) key = (
            markup.ImageWidth,
            markup.ImageHeight,
            markup.ImagePixels.Length,
            hash);
        if (!_signatureBitmapCache.TryGetValue(key, out WriteableBitmap? bitmap)) {
            if (_signatureBitmapCache.Count > 16) {
                _signatureBitmapCache.Clear();
            }

            bitmap = SignatureStore.CreateBitmap(markup.ImageWidth, markup.ImageHeight, markup.ImagePixels);
            _signatureBitmapCache[key] = bitmap;
        }

        return bitmap;
    }

    private static int ComputePixelSampleHash(ImmutableArray<byte> pixels) {
        HashCode hash = new();
        int step = Math.Max(1, pixels.Length / 64);
        for (int i = 0; i < pixels.Length; i += step) {
            hash.Add(pixels[i]);
        }

        return hash.ToHashCode();
    }

    private static void DrawArrowHead(DrawingContext context, Pen pen, Point p1, Point p2, double strokePx) {
        double dx = p2.X - p1.X;
        double dy = p2.Y - p1.Y;
        double len = Math.Sqrt((dx * dx) + (dy * dy));
        if (len < 1.0) {
            return;
        }

        double ux = dx / len;
        double uy = dy / len;
        double headLen = Math.Max(6.0, strokePx * 3.5);
        double headHalfWidth = headLen * 0.42;
        double bx = p2.X - (ux * headLen);
        double by = p2.Y - (uy * headLen);
        Point left = new(bx - (uy * headHalfWidth), by + (ux * headHalfWidth));
        Point right = new(bx + (uy * headHalfWidth), by - (ux * headHalfWidth));
        context.DrawLine(pen, left, p2);
        context.DrawLine(pen, p2, right);
    }

    private static void RenderSelection(DrawingContext context, PageMarkup markup, double w, double h) {
        if (markup.Kind is MarkupKind.Line or MarkupKind.Arrow) {
            if (markup.Points.Length < 2) {
                return;
            }

            Point p1 = new(markup.Points[0].X * w, markup.Points[0].Y * h);
            Point p2 = new(markup.Points[^1].X * w, markup.Points[^1].Y * h);
            DrawHandle(context, p1);
            DrawHandle(context, p2);
            return;
        }

        Rect rect = GetBounds(markup, w, h);
        context.DrawRectangle(null, _selectionPen, rect);

        if (markup.Kind == MarkupKind.Freehand) {
            return;
        }

        double mx = rect.X + (rect.Width * 0.5);
        double my = rect.Y + (rect.Height * 0.5);
        DrawHandle(context, rect.TopLeft);
        DrawHandle(context, new Point(mx, rect.Top));
        DrawHandle(context, rect.TopRight);
        DrawHandle(context, new Point(rect.Right, my));
        DrawHandle(context, rect.BottomRight);
        DrawHandle(context, new Point(mx, rect.Bottom));
        DrawHandle(context, rect.BottomLeft);
        DrawHandle(context, new Point(rect.Left, my));
    }

    private static void DrawHandle(DrawingContext context, Point center) {
        Rect handle = new(center.X - 4, center.Y - 4, 8, 8);
        context.DrawRectangle(_handleFill, _handleBorderPen, handle, 1.5, 1.5);
    }

    public static Rect GetBounds(PageMarkup markup, double w, double h) {
        if (markup.Kind is MarkupKind.Line or MarkupKind.Arrow or MarkupKind.Freehand) {
            if (markup.Points.IsDefaultOrEmpty) {
                return default;
            }

            double minX = markup.Points.Min(p => p.X) * w;
            double minY = markup.Points.Min(p => p.Y) * h;
            double maxX = markup.Points.Max(p => p.X) * w;
            double maxY = markup.Points.Max(p => p.Y) * h;
            return new Rect(minX, minY, Math.Max(4, maxX - minX), Math.Max(4, maxY - minY));
        }

        return new Rect(markup.X * w, markup.Y * h, Math.Max(4, markup.Width * w), Math.Max(4, markup.Height * h));
    }

    public static FontFamily ResolveDisplayFont(string pdfFontFamily) => pdfFontFamily switch {
        "Times-Roman" => new FontFamily("Times New Roman"),
        "Courier" => new FontFamily("Courier New"),
        _ => new FontFamily("Arial"),
    };

    private static DrawingContext.PushedState PushRotation(DrawingContext context, int degrees, Point center) {
        if ((degrees % 360) == 0) {
            return default;
        }

        double rad = degrees * Math.PI / 180.0;
        Matrix matrix = Matrix.CreateTranslation(-center.X, -center.Y)
            * Matrix.CreateRotation(rad)
            * Matrix.CreateTranslation(center.X, center.Y);
        return context.PushTransform(matrix);
    }
}
