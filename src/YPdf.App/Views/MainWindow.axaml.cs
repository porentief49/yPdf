using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using YPdf.App.Behaviors;
using YPdf.App.Platform.Windows;
using YPdf.App.Services;
using YPdf.App.ViewModels;

namespace YPdf.App.Views;

public partial class MainWindow : Window, IMainView {
    private const double _compactWidth = 1160;

    private readonly AppSettings _settings;
    private readonly DragController _drag;

    public MainWindow() : this(new AppSettings()) {
    }

    public MainWindow(AppSettings settings) {
        _settings = settings;
        InitializeComponent();
        _drag = new DragController(this);
        RestoreBounds();

        AddHandler(PointerWheelChangedEvent, OnPointerWheel, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragEnterEvent, OnExternalDragOver);
        AddHandler(DragDrop.DragOverEvent, OnExternalDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => _drag.HideMarkers());
        AddHandler(DragDrop.DropEvent, OnExternalDrop);
        PreviewHost.PointerPressed += (_, e) => {
            ViewModel?.ClosePreviewCommand.Execute(null);
            e.Handled = true;
        };
        ScalingChanged += (_, _) => ViewModel?.SetRenderScaling(RenderScaling);
    }

    public MainViewModel? ViewModel => DataContext as MainViewModel;

    private async void OnAboutClick(object? sender, RoutedEventArgs e) {
        await new AboutWindow().ShowDialog(this);
    }

    internal Panel OutputAreaPanel => OutputArea;

    internal ScrollViewer OutputScrollViewer => OutputScroll;

    internal ItemsControl OutputItemsControl => OutputList;

    internal Canvas OutputOverlayCanvas => OutputOverlay;

    internal Border OutputMarkerBorder => OutputMarker;

    internal Panel SourcesAreaPanel => SourcesArea;

    internal Panel SourcesDropFeedbackPanel => SourcesDropFeedback;

    internal ScrollViewer SourcesScrollViewer => SourcesScroll;

    internal ItemsControl SourcesItemsControl => SourcesList;

    internal Canvas SourcesOverlayCanvas => SourcesOverlay;

    internal Border SourcesMarkerBorder => SourcesMarker;

    internal Canvas DragLayerCanvas => DragLayer;

    internal Panel GhostPanel => Ghost;

    internal Border GhostFrontBorder => GhostFront;

    internal Border GhostBackBorder => GhostBack;

    internal Image GhostFrontImageControl => GhostFrontImage;

    internal Image GhostBackImageControl => GhostBackImage;

    internal TextBlock GhostCountText => GhostCount;

    protected override void OnOpened(EventArgs e) {
        base.OnOpened(e);
        ViewModel?.SetRenderScaling(RenderScaling);
        if (_settings.WindowMaximized) {
            WindowState = WindowState.Maximized;
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e) {
        base.OnSizeChanged(e);
        if (ViewModel is MainViewModel vm) {
            vm.IsCompactToolbar = e.NewSize.Width < _compactWidth;
            vm.ViewportHeight = e.NewSize.Height;
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e) {
        if (ViewModel?.IsSaving == true) {
            e.Cancel = true;
            return;
        }

        base.OnClosing(e);
        _settings.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) {
            _settings.WindowX = Position.X;
            _settings.WindowY = Position.Y;
            _settings.WindowWidth = Width;
            _settings.WindowHeight = Height;
        }

        SettingsStore.Save(_settings);
    }

    private void RestoreBounds() {
        if (_settings.WindowWidth is double width && _settings.WindowHeight is double height &&
            _settings.WindowX is double x && _settings.WindowY is double y) {
            Width = Math.Max(MinWidth, width);
            Height = Math.Max(MinHeight, height);
            PixelPoint position = new((int)x, (int)y);
            bool onScreen = Screens.All.Any(s => s.WorkingArea.Contains(position + new PixelPoint(40, 20)));
            if (onScreen) {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = position;
            }
        }
    }

    // ---------------------------------------------------------------- input

    private void OnPointerWheel(object? sender, PointerWheelEventArgs e) {
        if (ViewModel is not MainViewModel vm || !e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Delta.Y == 0) {
            return;
        }

        e.Handled = true;
        double before = vm.Zoom;
        vm.ZoomBy(e.Delta.Y > 0 ? 1 : -1);
        if (Math.Abs(vm.Zoom - before) > 0.001) {
            KeepPointerAnchored(e, vm.Zoom / before);
        }
    }

    /// <summary>Zooms around the pointer: keeps the content under it in place in the strip and list it is over.</summary>
    private void KeepPointerAnchored(PointerEventArgs e, double ratio) {
        List<(ScrollViewer Viewer, bool Horizontal, double Pointer)> anchors = new();
        foreach (ScrollViewer viewer in ScrollViewersUnder(e)) {
            Point point = e.GetPosition(viewer);
            if (viewer.HorizontalScrollBarVisibility != Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled) {
                anchors.Add((viewer, true, point.X));
            } else {
                anchors.Add((viewer, false, point.Y));
            }
        }

        Dispatcher.UIThread.Post(() => {
            foreach ((ScrollViewer viewer, bool horizontal, double pointer) in anchors) {
                Vector offset = viewer.Offset;
                viewer.Offset = horizontal
                    ? offset.WithX(Math.Max(0, (offset.X + pointer) * ratio - pointer))
                    : offset.WithY(Math.Max(0, (offset.Y + pointer) * ratio - pointer));
            }
        }, DispatcherPriority.Background);
    }

    private IEnumerable<ScrollViewer> ScrollViewersUnder(PointerEventArgs e) {
        Visual? visual = e.Source as Visual;
        while (visual is not null) {
            if (visual is ScrollViewer viewer) {
                yield return viewer;
            }

            visual = visual.GetVisualParent();
        }
    }

    private void OnKeyDownTunnel(object? sender, KeyEventArgs e) {
        if (ViewModel is not MainViewModel vm) {
            return;
        }

        if (vm.IsSaving) {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape) {
            if (_drag.Cancel()) {
            } else if (vm.Preview is not null) {
                vm.ClosePreviewCommand.Execute(null);
            } else {
                vm.ClearSelection();
            }

            e.Handled = true;
        } else if (vm.Preview is not null && e.Key is Key.Left or Key.Right) {
            vm.NavigatePreview(e.Key == Key.Left ? -1 : 1);
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------- files dropped from other apps

    private void OnExternalDragOver(object? sender, DragEventArgs e) {
        if (ViewModel?.IsSaving == true || !HasFiles(e.DataTransfer)) {
            _drag.HideMarkers();
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        _drag.ShowExternalTarget(e.GetPosition(this));
    }

    private async void OnExternalDrop(object? sender, DragEventArgs e) {
        (int Gap, bool AfterCut)? gap = _drag.OutputGapForExternalDrop(e.GetPosition(this));
        _drag.HideMarkers();
        if (ViewModel is not MainViewModel vm || vm.IsSaving) {
            return;
        }

        List<FileToAdd> files = new();
        IStorageItem[]? items = e.DataTransfer.TryGetFiles();
        if (items is not null) {
            foreach (IStorageItem item in items) {
                if (item.TryGetLocalPath() is string path && path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && File.Exists(path)) {
                    files.Add(new FileToAdd(path));
                }
            }
        }

        // Explorer offers the same files as virtual files too; only Outlook-style drops without paths need that route.
        if (OperatingSystem.IsWindows() && (items is null || items.Length == 0)) {
            files.AddRange(VirtualFileDropReader.ReadPdfs(e.DataTransfer));
        }

        e.DragEffects = files.Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        if (files.Count == 0) {
            vm.ShowToast(ToastKind.Info, "There are no PDF files in this drop.");
            return;
        }

        await vm.AddFilesAsync(files, gap?.Gap, gap?.AfterCut ?? false);
    }

    private static bool HasFiles(IDataTransfer data) =>
        data.Contains(DataFormat.File) || (OperatingSystem.IsWindows() && VirtualFileDropReader.HasVirtualFiles(data));

    // ---------------------------------------------------------------- IMainView

    public async Task<IReadOnlyList<string>> PickPdfFilesAsync(string? startFolder) {
        FilePickerOpenOptions options = new() {
            Title = "Add PDFs",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("PDF files") { Patterns = ["*.pdf"] }],
        };
        if (startFolder is not null && Directory.Exists(startFolder)) {
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(startFolder);
        }

        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(options);
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    public async Task<string?> PickSavePathAsync(bool split) {
        FilePickerSaveOptions options = new() {
            Title = split ? "Choose base name for PDFs" : "Save PDF",
            SuggestedFileName = "output.pdf",
            DefaultExtension = "pdf",
            ShowOverwritePrompt = !split,
            FileTypeChoices = [new FilePickerFileType("PDF file") { Patterns = ["*.pdf"] }],
            SuggestedStartLocation = await StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Desktop),
        };
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(options);
        return file?.TryGetLocalPath();
    }

    public Task<bool> ConfirmReplaceFilesAsync(IReadOnlyList<string> paths) =>
        new ReplaceFilesDialog(paths).ShowDialog<bool>(this);

    public Task<string?> AskPasswordAsync(string fileName, bool wasWrongPassword) =>
        new PasswordDialog(fileName, wasWrongPassword).ShowDialog<string?>(this);

    public async Task<ImmutableArray<Core.Model.PageMarkup>?> EditPageAsync(Core.Model.OutputPage entry, Core.Model.SourceDocument document,
        Core.Services.IThumbnailRenderer renderer) {
        PageEditorViewModel editorVm = new(entry, document, _settings);
        PageEditorWindow dialog = new(editorVm, renderer, this);
        await dialog.ShowDialog(this);
        SettingsStore.Save(_settings);
        return editorVm.Markups;
    }

    public void ScrollIntoView(SourceCardViewModel card) {
        if (ViewModel is MainViewModel vm) {
            int index = vm.Sources.IndexOf(card);
            if (index >= 0) {
                SourcesList.ScrollIntoView(index);
            }
        }
    }
}
