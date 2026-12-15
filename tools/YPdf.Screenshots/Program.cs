using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using YPdf.App.Controls;
using YPdf.App.Services;
using YPdf.App.ViewModels;
using YPdf.App.Views;
using YPdf.Core.Impl;
using YPdf.Core.Model;

namespace YPdf.Screenshots;

internal static class Program {
    private static readonly Color _windowBorderColor = Color.Parse("#3D4352");
    private static string _mediaDir = string.Empty;
    private static bool _interactive;

    [STAThread]
    public static int Main(string[] args) {
        _interactive = args.Any(a => string.Equals(a, "--interactive", StringComparison.OrdinalIgnoreCase));
        string? outputArg = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        _mediaDir = outputArg is not null
            ? Path.GetFullPath(outputArg)
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "media"));

        Directory.CreateDirectory(_mediaDir);

        AppBuilder.Configure<ScreenshotApp>()
            .UsePlatformDetect()
            .StartWithClassicDesktopLifetime(args);

        return 0;
    }

    private sealed class ScreenshotApp : App.App {
        public override void OnFrameworkInitializationCompleted() {
            RequestedThemeVariant = ThemeVariant.Dark;

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
                AppSettings settings = new() {
                    WindowWidth = 960,
                    WindowHeight = 640,
                    Zoom = 1.0,
                };

                PdfLoader loader = new();
                PdfiumComposer composer = new();
                PdfiumThumbnailRenderer renderer = new();
                MainViewModel vm = new(loader, composer, renderer, settings);
                MainWindow window = new(settings) {
                    DataContext = vm,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Width = 960,
                    Height = 640,
                };
                vm.View = window;
                desktop.MainWindow = window;

                window.Opened += async (_, _) => {
                    try {
                        await CaptureAllAsync(window, vm, renderer, desktop);
                    } catch (Exception ex) {
                        Console.Error.WriteLine(ex);
                        desktop.Shutdown(1);
                    }
                };
            }
        }
    }

    private static async Task CaptureAllAsync(
        MainWindow window,
        MainViewModel vm,
        PdfiumThumbnailRenderer renderer,
        IClassicDesktopStyleApplicationLifetime desktop) {
        string tempFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),
            "yPdf-demo");
        try {
            IReadOnlyList<string> pdfPaths = DemoPdfFactory.CreateDemoPdfs(tempFolder);
            List<FileToAdd> files = pdfPaths.Select(p => new FileToAdd(p)).ToList();
            await vm.AddFilesAsync(files, null);

            // Build a mixed output so each source color scheme is clearly visible
            SourceCardViewModel q3 = vm.Sources[0];
            SourceCardViewModel appendix = vm.Sources[1];
            SourceCardViewModel specs = vm.Sources[2];

            List<PageViewModel> initialPages = [
                q3.Pages[0],
                q3.Pages[1],
                appendix.Pages[0],
                specs.Pages[0],
                q3.Pages[3],
                appendix.Pages[1],
                specs.Pages[2],
                q3.Pages[4],
            ];
            vm.DropPagesOnOutput(initialPages, 0, copy: true);

            await WaitForThumbnailsAsync(vm);
            await SettleUiAsync();

            // 1. Complete main window screenshot (960x640) with full window border
            List<OutputPageViewModel> output = vm.OutputPages.ToList();
            vm.ClickPage(output[1], control: false, shift: false);
            await SettleUiAsync();

            if (_interactive) {
                TaskCompletionSource closed = new();
                window.Closed += (_, _) => closed.TrySetResult();
                await closed.Task;
                return;
            }

            SaveVisualWithBorder(window, Path.Combine(_mediaDir, "screenshot.png"), allEdges: true);

            // 2. Compose & arrange crop: rotate page 3 (90 deg), show hover buttons on page 2,
            //    and include top & left window borders + toolbar + output strip + first source card
            vm.RotatePage(output[2], 90);
            vm.ClickPage(output[1], control: false, shift: false);
            ShowHoverActionsForPage(window, output[1]);
            await SettleUiAsync();
            SaveCroppedVisualWithBorder(
                window,
                Path.Combine(_mediaDir, "compose-and-arrange.png"),
                new PixelRect(0, 0, 656, 425),
                topLeftBorder: true);

            // 3. Page Editor screenshot: place markups in the top-left of the page and crop to top-left
            OutputPageViewModel targetOutput = output[0];
            SourceDocument doc = q3.Document!;
            ImmutableArray<PageMarkup> sampleMarkups = [
                new PageMarkup {
                    Kind = MarkupKind.Box,
                    X = 0.06,
                    Y = 0.20,
                    Width = 0.29,
                    Height = 0.095,
                    InkColor = 0xFF7C74FF,
                    FillColor = 0x287C74FF,
                    StrokeWidth = 2.0,
                },
                new PageMarkup {
                    Kind = MarkupKind.Text,
                    X = 0.18,
                    Y = 0.13,
                    Width = 0.22,
                    Height = 0.042,
                    InkColor = 0xFF000000,
                    FillColor = 0xDDFFFF00,
                    FontFamily = "Helvetica",
                    FontSize = 14.0,
                    IsBold = true,
                    Text = "Verify Q3 totals",
                },
                new PageMarkup {
                    Kind = MarkupKind.Arrow,
                    InkColor = 0xFFFF3B30,
                    StrokeWidth = 2.5,
                    Points = [
                        new NormalizedPoint(0.26, 0.175),
                        new NormalizedPoint(0.22, 0.215),
                    ],
                },
                new PageMarkup {
                    Kind = MarkupKind.Freehand,
                    InkColor = 0xFF0000FF,
                    StrokeWidth = 2.5,
                    Points = [
                        new NormalizedPoint(0.08, 0.265),
                        new NormalizedPoint(0.15, 0.260),
                        new NormalizedPoint(0.22, 0.265),
                        new NormalizedPoint(0.29, 0.260),
                    ],
                },
            ];

            PageRef pageRef = new(doc.Id, targetOutput.PageIndex, targetOutput.Rotation);
            OutputPage entryWithMarkups = new(targetOutput.Id, pageRef, sampleMarkups);
            PageEditorViewModel editorVm = new(entryWithMarkups, doc);
            PageEditorWindow editor = new(editorVm, renderer, window);
            editor.Show(window);

            await WaitForEditorImageAsync(editorVm);
            await SettleUiAsync();
            int editorCropWidth = Math.Min((int)Math.Ceiling(editor.Bounds.Width), 540);
            int editorCropHeight = Math.Min((int)Math.Ceiling(editor.Bounds.Height), 580);
            SaveCroppedVisualWithBorder(
                editor,
                Path.Combine(_mediaDir, "page-editor.png"),
                new PixelRect(0, 0, editorCropWidth, editorCropHeight),
                topLeftBorder: true);

            editor.Close();
        } finally {
            try {
                if (Directory.Exists(tempFolder)) {
                    Directory.Delete(tempFolder, recursive: true);
                }
            } catch (IOException) {
            }

            desktop.Shutdown(0);
        }
    }

    private static void ShowHoverActionsForPage(MainWindow window, OutputPageViewModel target) {
        foreach (PageThumbnail thumb in window.GetVisualDescendants().OfType<PageThumbnail>()) {
            if (!ReferenceEquals(thumb.DataContext, target)) {
                continue;
            }

            StackPanel? actions = thumb.GetVisualDescendants()
                .OfType<StackPanel>()
                .FirstOrDefault(p => p.Classes.Contains("pageActions"));
            if (actions is not null) {
                actions.Opacity = 1.0;
            }

            break;
        }
    }

    private static async Task WaitForThumbnailsAsync(MainViewModel vm) {
        for (int attempt = 0; attempt < 100; attempt++) {
            bool allReady = vm.OutputPages.All(p => p.Thumbnail is not null)
                && vm.Sources.All(s => s.Pages.All(p => p.Thumbnail is not null));
            if (allReady) {
                return;
            }

            await Task.Delay(50);
        }
    }

    private static async Task WaitForEditorImageAsync(PageEditorViewModel editorVm) {
        for (int attempt = 0; attempt < 100; attempt++) {
            if (editorVm.PageImage is not null) {
                return;
            }

            await Task.Delay(50);
        }
    }

    private static async Task SettleUiAsync() {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
        await Task.Delay(120);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
    }

    private static void SaveVisualWithBorder(Control control, string path, bool allEdges) {
        PixelSize size = new((int)Math.Ceiling(control.Bounds.Width), (int)Math.Ceiling(control.Bounds.Height));
        using RenderTargetBitmap rtb = new(size, new Vector(96, 96));
        rtb.Render(control);

        if (!allEdges) {
            rtb.Save(path);
            return;
        }

        using RenderTargetBitmap framed = new(size, new Vector(96, 96));
        using (DrawingContext ctx = framed.CreateDrawingContext()) {
            ctx.DrawImage(rtb, new Rect(0, 0, size.Width, size.Height));
            Pen pen = new(new SolidColorBrush(_windowBorderColor), 1.5);
            ctx.DrawRectangle(null, pen, new Rect(0.75, 0.75, size.Width - 1.5, size.Height - 1.5));
        }

        framed.Save(path);
    }

    private static void SaveCroppedVisualWithBorder(Control control, string path, PixelRect crop, bool topLeftBorder) {
        PixelSize size = new((int)Math.Ceiling(control.Bounds.Width), (int)Math.Ceiling(control.Bounds.Height));
        using RenderTargetBitmap rtb = new(size, new Vector(96, 96));
        rtb.Render(control);

        int x = Math.Clamp(crop.X, 0, size.Width - 1);
        int y = Math.Clamp(crop.Y, 0, size.Height - 1);
        int w = Math.Min(crop.Width, size.Width - x);
        int h = Math.Min(crop.Height, size.Height - y);

        CroppedBitmap cropped = new(rtb, new PixelRect(x, y, w, h));
        using RenderTargetBitmap outBitmap = new(new PixelSize(w, h), new Vector(96, 96));
        using (DrawingContext ctx = outBitmap.CreateDrawingContext()) {
            ctx.DrawImage(cropped, new Rect(0, 0, w, h));
            if (topLeftBorder) {
                Pen pen = new(new SolidColorBrush(_windowBorderColor), 1.5);
                ctx.DrawLine(pen, new Point(0.75, 0), new Point(0.75, h));
                ctx.DrawLine(pen, new Point(0, 0.75), new Point(w, 0.75));
            }
        }

        outBitmap.Save(path);
    }
}
