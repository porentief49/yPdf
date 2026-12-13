using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using YPdf.App.Platform.Windows;
using YPdf.App.Services;
using YPdf.App.ViewModels;
using YPdf.App.Views;
using YPdf.Core.Impl;

namespace YPdf.App;

public partial class App : Application {
    public override void Initialize() {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted() {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
            if (OperatingSystem.IsWindows()) {
                VirtualFileDropReader.CleanUp(includeCurrentSession: false);
                desktop.Exit += (_, _) => {
                    if (OperatingSystem.IsWindows()) {
                        VirtualFileDropReader.CleanUp(includeCurrentSession: true);
                    }
                };
            }

            AppSettings settings = SettingsStore.Load();
            MainViewModel viewModel = new(new PdfLoader(), new PdfSharpComposer(), new PdfiumThumbnailRenderer(), settings);
            MainWindow window = new(settings) { DataContext = viewModel };
            viewModel.View = window;
            desktop.MainWindow = window;

            // PDFs passed on the command line are added as sources.
            List<FileToAdd> files = (desktop.Args ?? [])
                .Where(a => a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && File.Exists(a))
                .Select(a => new FileToAdd(Path.GetFullPath(a)))
                .ToList();
            if (files.Count > 0) {
                window.Opened += async (_, _) => await viewModel.AddFilesAsync(files, null);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
