using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using YPdf.App.Controls;
using YPdf.App.ViewModels;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.App.Views;

public partial class PageEditorWindow : Window {
    private enum DragMode {
        None,
        Create,
        Move,
        ResizeRect,
        MoveEndpoint,
    }

    private enum HandleKind {
        TopLeft,
        Top,
        TopRight,
        Right,
        BottomRight,
        Bottom,
        BottomLeft,
        Left,
        StartPoint,
        EndPoint,
    }

    private readonly IThumbnailRenderer? _renderer;
    private readonly CancellationTokenSource _renderCts = new();
    private double _pageWidth;
    private double _pageHeight;

    private DragMode _dragMode;
    private HandleKind _activeHandle;
    private Point _dragStartView;
    private ImmutableArray<PageMarkup> _snapshotBeforeDrag;
    private PageMarkup? _activeMarkup;
    private List<NormalizedPoint>? _freehandPoints;
    private TextBox? _inlineEditor;
    private Border? _signatureGhost;
    private Services.SignatureImage? _signatureGhostSource;

    public PageEditorWindow() {
        InitializeComponent();
    }

    public PageEditorWindow(PageEditorViewModel viewModel, IThumbnailRenderer renderer, Window owner) : this() {
        DataContext = viewModel;
        _renderer = renderer;

        SizeToWorkArea(viewModel, owner);

        InteractionCanvas.PointerPressed += OnCanvasPointerPressed;
        InteractionCanvas.PointerMoved += OnCanvasPointerMoved;
        InteractionCanvas.PointerReleased += OnCanvasPointerReleased;
        InteractionCanvas.PointerExited += (_, _) => HideSignatureGhost();
        viewModel.PropertyChanged += (_, args) => {
            if (args.PropertyName == nameof(PageEditorViewModel.ActiveTool) &&
                viewModel.ActiveTool != EditorTool.Signature) {
                HideSignatureGhost();
            }
        };
        KeyDown += OnEditorKeyDown;
        Opened += (_, _) => _ = LoadPageImageAsync(viewModel);
        Closed += (_, _) => _renderCts.Cancel();
    }

    private PageEditorViewModel? _viewModel => DataContext as PageEditorViewModel;

    private void SizeToWorkArea(PageEditorViewModel vm, Window owner) {
        Screen? screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        PixelRect work = screen?.WorkingArea ?? new PixelRect(0, 0, 1280, 800);
        double scaling = owner.DesktopScaling;
        double maxCanvasW = Math.Max(320, (work.Width / scaling * 0.90) - 24);
        double maxCanvasH = Math.Max(320, (work.Height / scaling * 0.90) - 60);

        double aspect = vm.DisplayWidthPoints / Math.Max(1.0, vm.DisplayHeightPoints);
        double w = maxCanvasW;
        double h = w / aspect;
        if (h > maxCanvasH) {
            h = maxCanvasH;
            w = h * aspect;
        }

        _pageWidth = Math.Round(w);
        _pageHeight = Math.Round(h);

        PageSurface.Width = _pageWidth;
        PageSurface.Height = _pageHeight;
        InteractionCanvas.Width = _pageWidth;
        InteractionCanvas.Height = _pageHeight;
        UnrotatedSurface.Width = vm.IsSideways ? _pageHeight : _pageWidth;
        UnrotatedSurface.Height = vm.IsSideways ? _pageWidth : _pageHeight;

        Width = Math.Max(560, _pageWidth + 24);
        Height = _pageHeight + 60;
    }

    private async Task LoadPageImageAsync(PageEditorViewModel vm) {
        if (_renderer is null) {
            return;
        }

        try {
            int longest = Math.Clamp((int)Math.Ceiling(Math.Max(_pageWidth, _pageHeight) * DesktopScaling), 1024, 2400);
            PageImage rendered = await _renderer.RenderAsync(vm.Document, vm.PageIndex, longest, RenderPriority.Visible, _renderCts.Token);
            if (_renderCts.IsCancellationRequested) {
                return;
            }

            vm.PageImage = new WriteableBitmap(
                new PixelSize(rendered.Width, rendered.Height),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
            using ILockedFramebuffer locked = ((WriteableBitmap)vm.PageImage).Lock();
            System.Runtime.InteropServices.Marshal.Copy(rendered.Pixels, 0, locked.Address, rendered.Pixels.Length);
        } catch (OperationCanceledException) {
        } catch (PdfLoadException) {
        }
    }

    private void OnDoneClick(object? sender, RoutedEventArgs e) {
        CommitInlineEditor();
        Close();
    }

    private void OnInkSwatchClick(object? sender, RoutedEventArgs e) {
        if (sender is Button { DataContext: ColorSwatch swatch } btn && _viewModel is PageEditorViewModel vm) {
            vm.SetInkCommand.Execute(swatch.Argb);
            CloseParentFlyout(btn);
        }
    }

    private void OnFillSwatchClick(object? sender, RoutedEventArgs e) {
        if (sender is Button { DataContext: ColorSwatch swatch } btn && _viewModel is PageEditorViewModel vm) {
            vm.SetFillCommand.Execute(swatch.Argb);
            CloseParentFlyout(btn);
        }
    }

    private void OnStrokeWidthClick(object? sender, RoutedEventArgs e) {
        if (sender is Button { DataContext: double width } btn && _viewModel is PageEditorViewModel vm) {
            vm.SetStrokeWidthCommand.Execute(width);
            CloseParentFlyout(btn);
        }
    }

    private void OnFontFamilyClick(object? sender, RoutedEventArgs e) {
        if (sender is Button { DataContext: string family } btn && _viewModel is PageEditorViewModel vm) {
            vm.SetFontFamilyCommand.Execute(family);
            CloseParentFlyout(btn);
        }
    }

    private void OnFontSizeClick(object? sender, RoutedEventArgs e) {
        if (sender is Button { DataContext: double size } btn && _viewModel is PageEditorViewModel vm) {
            vm.SetFontSizeCommand.Execute(size);
            CloseParentFlyout(btn);
        }
    }

    private static void CloseParentFlyout(Control control) {
        FlyoutPresenter? presenter = control.FindAncestorOfType<FlyoutPresenter>();
        if (presenter?.Parent is Popup popup) {
            popup.IsOpen = false;
        }
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e) {
        if (_viewModel is not PageEditorViewModel vm) {
            return;
        }

        if (_inlineEditor is not null) {
            if (e.Key == Key.Escape) {
                CommitInlineEditor();
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.Escape) {
            if (vm.ActiveTool == EditorTool.Signature) {
                vm.ActiveTool = EditorTool.Select;
                HideSignatureGhost();
            } else {
                Close();
            }

            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) {
            if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Shift)) {
                vm.RedoCommand.Execute(null);
                e.Handled = true;
            } else if (e.Key == Key.Z) {
                vm.UndoCommand.Execute(null);
                e.Handled = true;
            } else if (e.Key == Key.Y) {
                vm.RedoCommand.Execute(null);
                e.Handled = true;
            }

            return;
        }

        switch (e.Key) {
            case Key.Delete:
            case Key.Back:
                vm.DeleteSelected();
                e.Handled = true;
                break;
            case Key.V:
                vm.ActiveTool = EditorTool.Select;
                e.Handled = true;
                break;
            case Key.T:
                vm.ActiveTool = EditorTool.Text;
                e.Handled = true;
                break;
            case Key.L:
                vm.ActiveTool = EditorTool.Line;
                e.Handled = true;
                break;
            case Key.A:
                vm.ActiveTool = EditorTool.Arrow;
                e.Handled = true;
                break;
            case Key.R:
                vm.ActiveTool = EditorTool.Box;
                e.Handled = true;
                break;
            case Key.E:
                vm.ActiveTool = EditorTool.Ellipse;
                e.Handled = true;
                break;
            case Key.P:
                vm.ActiveTool = EditorTool.Freehand;
                e.Handled = true;
                break;
            case Key.S:
                if (vm.HasSignature) {
                    vm.ActiveTool = EditorTool.Signature;
                } else {
                    _ = PickSignatureFileAsync(vm);
                }

                e.Handled = true;
                break;
        }
    }

    private async void OnSignatureToolClick(object? sender, RoutedEventArgs e) {
        if (_viewModel is not PageEditorViewModel vm) {
            return;
        }

        if (vm.HasSignature) {
            vm.ActiveTool = EditorTool.Signature;
        } else {
            await PickSignatureFileAsync(vm);
        }
    }

    private async void OnChangeSignatureClick(object? sender, RoutedEventArgs e) {
        if (_viewModel is PageEditorViewModel vm) {
            await PickSignatureFileAsync(vm);
        }
    }

    private async Task PickSignatureFileAsync(PageEditorViewModel vm) {
        IReadOnlyList<IStorageFile> picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
            Title = "Choose signature image",
            AllowMultiple = false,
            FileTypeFilter = [
                new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp"] },
            ],
        });

        string? path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) {
            vm.ImportSignature(path);
        }
    }

    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e) {
        if (_viewModel is not PageEditorViewModel vm || !e.GetCurrentPoint(InteractionCanvas).Properties.IsLeftButtonPressed) {
            return;
        }

        CommitInlineEditor();
        Point pos = ClampToCanvas(e.GetPosition(InteractionCanvas));
        _dragStartView = pos;
        _snapshotBeforeDrag = vm.Markups;

        if (vm.ActiveTool == EditorTool.Text) {
            CreateAndEditText(vm, pos);
            e.Handled = true;
            return;
        }

        if (vm.ActiveTool == EditorTool.Signature) {
            PlaceSignature(vm, pos);
            e.Handled = true;
            return;
        }

        if (vm.ActiveTool == EditorTool.Select) {
            if (vm.SelectedMarkupId is Guid selectedId &&
                vm.Markups.FirstOrDefault(m => m.Id == selectedId) is PageMarkup selected &&
                HitTestHandle(selected, pos, vm.Rotation, out HandleKind handle)) {
                _activeMarkup = selected;
                _activeHandle = handle;
                _dragMode = handle is HandleKind.StartPoint or HandleKind.EndPoint ? DragMode.MoveEndpoint : DragMode.ResizeRect;
                e.Pointer.Capture(InteractionCanvas);
                e.Handled = true;
                return;
            }

            PageMarkup? hit = HitTestMarkup(vm.Markups, pos, vm.Rotation);
            vm.SelectMarkup(hit?.Id);
            if (hit is not null) {
                if (e.ClickCount >= 2 && hit.Kind == MarkupKind.Text) {
                    BeginInlineEdit(vm, hit);
                } else {
                    _activeMarkup = hit;
                    _dragMode = DragMode.Move;
                    e.Pointer.Capture(InteractionCanvas);
                }
            }

            e.Handled = true;
            return;
        }

        // Create new shape/line/freehand
        NormalizedPoint uStart = ViewToUnrotated(pos, vm.Rotation);
        PageMarkup created = vm.ActiveTool switch {
            EditorTool.Line => NewLine(vm, MarkupKind.Line, uStart, uStart),
            EditorTool.Arrow => NewLine(vm, MarkupKind.Arrow, uStart, uStart),
            EditorTool.Box => NewRect(vm, MarkupKind.Box, uStart, uStart),
            EditorTool.Ellipse => NewRect(vm, MarkupKind.Ellipse, uStart, uStart),
            EditorTool.Freehand => NewFreehand(vm, uStart),
            _ => throw new InvalidOperationException(),
        };

        if (vm.ActiveTool == EditorTool.Freehand) {
            _freehandPoints = [uStart];
        }

        _activeMarkup = created;
        _dragMode = DragMode.Create;
        vm.Markups = vm.Markups.Add(created);
        vm.SelectMarkup(created.Id);
        e.Pointer.Capture(InteractionCanvas);
        e.Handled = true;
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e) {
        if (_viewModel is not PageEditorViewModel vm) {
            return;
        }

        Point pos = ClampToCanvas(e.GetPosition(InteractionCanvas));
        if (_dragMode == DragMode.None) {
            if (vm.ActiveTool == EditorTool.Signature) {
                UpdateSignatureGhost(vm, pos);
            }

            return;
        }

        if (_activeMarkup is null) {
            return;
        }

        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        switch (_dragMode) {
            case DragMode.Create:
                UpdateCreatedMarkup(vm, pos, shift);
                break;
            case DragMode.Move:
                MoveActiveMarkup(vm, pos - _dragStartView);
                break;
            case DragMode.MoveEndpoint:
                MoveEndpoint(vm, pos, shift);
                break;
            case DragMode.ResizeRect:
                ResizeRect(vm, pos, shift);
                break;
        }
    }

    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e) {
        if (_viewModel is not PageEditorViewModel vm || _dragMode == DragMode.None) {
            return;
        }

        e.Pointer.Capture(null);
        if (_dragMode == DragMode.Create && _activeMarkup is not null) {
            // Discard accidental tiny clicks for shapes/lines.
            PageMarkup? current = vm.Markups.FirstOrDefault(m => m.Id == _activeMarkup.Id);
            if (current is not null && IsTooSmall(current)) {
                vm.Markups = _snapshotBeforeDrag;
                vm.SelectMarkup(null);
            } else {
                vm.PushUndoSnapshot(_snapshotBeforeDrag);
                if (vm.ActiveTool != EditorTool.Freehand) {
                    vm.ActiveTool = EditorTool.Select;
                }
            }
        } else {
            vm.PushUndoSnapshot(_snapshotBeforeDrag);
        }

        _dragMode = DragMode.None;
        _activeMarkup = null;
        _freehandPoints = null;
    }

    private void CreateAndEditText(PageEditorViewModel vm, Point viewPos) {
        double boxW = Math.Min(220, Math.Max(120, _pageWidth * 0.35));
        double boxH = Math.Max(32, vm.FontSize * (_pageWidth / Math.Max(1.0, vm.DisplayWidthPoints)) * 1.6 + 8);
        double left = Math.Clamp(viewPos.X, 0, Math.Max(0, _pageWidth - boxW));
        double top = Math.Clamp(viewPos.Y, 0, Math.Max(0, _pageHeight - boxH));

        NormalizedPoint u1 = ViewToUnrotated(new Point(left, top), vm.Rotation);
        NormalizedPoint u2 = ViewToUnrotated(new Point(left + boxW, top + boxH), vm.Rotation);
        PageMarkup markup = new() {
            Kind = MarkupKind.Text,
            X = Math.Min(u1.X, u2.X),
            Y = Math.Min(u1.Y, u2.Y),
            Width = Math.Abs(u2.X - u1.X),
            Height = Math.Abs(u2.Y - u1.Y),
            InkColor = vm.InkColor,
            FillColor = vm.FillColor,
            FontFamily = vm.FontFamily,
            FontSize = vm.FontSize,
            IsBold = vm.IsBold,
            IsItalic = vm.IsItalic,
            IsUnderline = vm.IsUnderline,
            Text = string.Empty,
            TextRotation = PageRef.NormalizeRotation(-vm.Rotation),
        };

        vm.Markups = vm.Markups.Add(markup);
        vm.SelectMarkup(markup.Id);
        vm.ActiveTool = EditorTool.Select;
        BeginInlineEdit(vm, markup, _snapshotBeforeDrag);
    }

    private void PlaceSignature(PageEditorViewModel vm, Point viewPos) {
        HideSignatureGhost();
        Services.SignatureImage? sig = vm.CurrentSignature;
        if (sig is null || sig.Width <= 0 || sig.Height <= 0) {
            _ = PickSignatureFileAsync(vm);
            return;
        }

        Rect bounds = GetSignatureBounds(vm, sig, viewPos);
        NormalizedPoint u1 = ViewToUnrotated(new Point(bounds.X, bounds.Y), vm.Rotation);
        NormalizedPoint u2 = ViewToUnrotated(new Point(bounds.Right, bounds.Bottom), vm.Rotation);
        PageMarkup markup = new() {
            Kind = MarkupKind.Signature,
            X = Math.Min(u1.X, u2.X),
            Y = Math.Min(u1.Y, u2.Y),
            Width = Math.Abs(u2.X - u1.X),
            Height = Math.Abs(u2.Y - u1.Y),
            ImageWidth = sig.Width,
            ImageHeight = sig.Height,
            ImagePixels = sig.BgraPixels,
            ImageRotation = Core.Model.PageRef.NormalizeRotation(-vm.Rotation),
        };

        vm.LastSignatureWidth = bounds.Width / Math.Max(1.0, _pageWidth);
        vm.Markups = vm.Markups.Add(markup);
        vm.SelectMarkup(markup.Id);
        vm.ActiveTool = EditorTool.Select;
        vm.PushUndoSnapshot(_snapshotBeforeDrag);
    }

    private Rect GetSignatureBounds(PageEditorViewModel vm, Services.SignatureImage sig, Point viewPos) {
        double sigAspect = (double)sig.Width / sig.Height;
        double viewW = Math.Clamp(vm.LastSignatureWidth * _pageWidth, 24, _pageWidth * 0.9);
        double viewH = viewW / sigAspect;
        if (viewH > _pageHeight * 0.9) {
            viewH = _pageHeight * 0.9;
            viewW = viewH * sigAspect;
        }

        double left = Math.Clamp(viewPos.X - (viewW / 2), 0, Math.Max(0, _pageWidth - viewW));
        double top = Math.Clamp(viewPos.Y - (viewH / 2), 0, Math.Max(0, _pageHeight - viewH));
        return new Rect(left, top, viewW, viewH);
    }

    private void UpdateSignatureGhost(PageEditorViewModel vm, Point viewPos) {
        Services.SignatureImage? sig = vm.CurrentSignature;
        if (sig is null || sig.Width <= 0 || sig.Height <= 0) {
            HideSignatureGhost();
            return;
        }

        if (_signatureGhost is null || !ReferenceEquals(_signatureGhostSource, sig)) {
            if (_signatureGhost is not null) {
                InteractionCanvas.Children.Remove(_signatureGhost);
            }

            Image img = new() {
                Source = Services.SignatureStore.CreateBitmap(sig.Width, sig.Height, sig.BgraPixels),
                Stretch = Stretch.Fill,
                Opacity = 0.55,
            };
            _signatureGhost = new Border {
                BorderBrush = new SolidColorBrush(Color.Parse("#7C74FF")),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(24, 124, 116, 255)),
                IsHitTestVisible = false,
                Child = img,
            };
            _signatureGhostSource = sig;
            InteractionCanvas.Children.Add(_signatureGhost);
        }

        Rect bounds = GetSignatureBounds(vm, sig, viewPos);
        _signatureGhost.Width = bounds.Width;
        _signatureGhost.Height = bounds.Height;
        _signatureGhost.IsVisible = true;
        Canvas.SetLeft(_signatureGhost, bounds.X);
        Canvas.SetTop(_signatureGhost, bounds.Y);
    }

    private void HideSignatureGhost() {
        if (_signatureGhost is not null) {
            _signatureGhost.IsVisible = false;
        }
    }

    private void BeginInlineEdit(PageEditorViewModel vm, PageMarkup markup, ImmutableArray<PageMarkup>? undoSnapshot = null) {
        ImmutableArray<PageMarkup> snapshot = undoSnapshot ?? vm.Markups;
        Rect viewRect = UnrotatedRectToView(markup, vm.Rotation);
        double scale = _pageWidth / Math.Max(1.0, vm.DisplayWidthPoints);

        TextBox box = new() {
            Text = markup.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = MarkupOverlay.ResolveDisplayFont(markup.FontFamily),
            FontSize = Math.Max(10, markup.FontSize * scale),
            FontWeight = markup.IsBold ? FontWeight.Bold : FontWeight.Normal,
            FontStyle = markup.IsItalic ? FontStyle.Italic : FontStyle.Normal,
            Foreground = new SolidColorBrush(Color.FromUInt32(markup.InkColor)),
            Background = (markup.FillColor >> 24) != 0
                ? new SolidColorBrush(Color.FromUInt32(markup.FillColor))
                : new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.Parse("#7C74FF")),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(2),
            Width = Math.Max(60, viewRect.Width),
            MinHeight = Math.Max(28, viewRect.Height),
        };
        box.Classes.Add("inlineMarkup");

        Canvas.SetLeft(box, viewRect.X);
        Canvas.SetTop(box, viewRect.Y);
        InteractionCanvas.Children.Add(box);
        vm.EditingMarkupId = markup.Id;
        _inlineEditor = box;
        _snapshotBeforeDrag = snapshot;

        box.AttachedToVisualTree += (_, _) => {
            box.Focus();
            box.SelectAll();
        };
        box.LostFocus += (_, _) => CommitInlineEditor();
    }

    private void CommitInlineEditor() {
        if (_inlineEditor is not TextBox box || _viewModel is not PageEditorViewModel vm || vm.EditingMarkupId is not Guid id) {
            return;
        }

        string text = box.Text?.TrimEnd() ?? string.Empty;
        InteractionCanvas.Children.Remove(box);
        _inlineEditor = null;
        vm.EditingMarkupId = null;

        PageMarkup? existing = vm.Markups.FirstOrDefault(m => m.Id == id);
        if (existing is null) {
            return;
        }

        if (string.IsNullOrWhiteSpace(text)) {
            vm.Markups = _snapshotBeforeDrag;
            vm.SelectMarkup(null);
            return;
        }

        double scale = _pageWidth / Math.Max(1.0, vm.DisplayWidthPoints);
        double newH = Math.Max(box.Bounds.Height, existing.FontSize * scale * 1.6 + 8);
        Rect viewRect = UnrotatedRectToView(existing, vm.Rotation);
        NormalizedPoint u1 = ViewToUnrotated(new Point(viewRect.X, viewRect.Y), vm.Rotation);
        NormalizedPoint u2 = ViewToUnrotated(new Point(viewRect.X + Math.Max(viewRect.Width, box.Bounds.Width), viewRect.Y + newH), vm.Rotation);

        PageMarkup updated = existing with {
            Text = text,
            X = Math.Min(u1.X, u2.X),
            Y = Math.Min(u1.Y, u2.Y),
            Width = Math.Abs(u2.X - u1.X),
            Height = Math.Abs(u2.Y - u1.Y),
        };

        int idx = IndexOf(vm.Markups, id);
        if (idx >= 0) {
            vm.Markups = vm.Markups.SetItem(idx, updated);
            vm.PushUndoSnapshot(_snapshotBeforeDrag);
        }
    }

    private void UpdateCreatedMarkup(PageEditorViewModel vm, Point viewPos, bool shift) {
        if (_activeMarkup is null) {
            return;
        }

        Point end = viewPos;
        if (shift) {
            end = _activeMarkup.Kind switch {
                MarkupKind.Box or MarkupKind.Ellipse => ConstrainSquare(_dragStartView, viewPos),
                MarkupKind.Line or MarkupKind.Arrow => ConstrainAngle(_dragStartView, viewPos),
                _ => viewPos,
            };
        }

        PageMarkup updated;
        if (_activeMarkup.Kind == MarkupKind.Freehand && _freehandPoints is not null) {
            NormalizedPoint uPt = ViewToUnrotated(end, vm.Rotation);
            NormalizedPoint last = _freehandPoints[^1];
            if (Hypot((uPt.X - last.X) * _pageWidth, (uPt.Y - last.Y) * _pageHeight) >= 2.0) {
                _freehandPoints.Add(uPt);
            }

            updated = _activeMarkup with { Points = _freehandPoints.ToImmutableArray() };
        } else if (_activeMarkup.Kind is MarkupKind.Line or MarkupKind.Arrow) {
            NormalizedPoint u1 = ViewToUnrotated(_dragStartView, vm.Rotation);
            NormalizedPoint u2 = ViewToUnrotated(end, vm.Rotation);
            updated = _activeMarkup with { Points = [u1, u2] };
        } else {
            NormalizedPoint u1 = ViewToUnrotated(_dragStartView, vm.Rotation);
            NormalizedPoint u2 = ViewToUnrotated(end, vm.Rotation);
            updated = _activeMarkup with {
                X = Math.Min(u1.X, u2.X),
                Y = Math.Min(u1.Y, u2.Y),
                Width = Math.Abs(u2.X - u1.X),
                Height = Math.Abs(u2.Y - u1.Y),
            };
        }

        ReplaceLive(vm, updated);
    }

    private void MoveActiveMarkup(PageEditorViewModel vm, Vector viewDelta) {
        if (_activeMarkup is null) {
            return;
        }

        NormalizedPoint u0 = ViewToUnrotated(new Point(0, 0), vm.Rotation);
        NormalizedPoint uDeltaPt = ViewToUnrotated(new Point(viewDelta.X, viewDelta.Y), vm.Rotation);
        double dx = uDeltaPt.X - u0.X;
        double dy = uDeltaPt.Y - u0.Y;

        PageMarkup updated = _activeMarkup.Kind is MarkupKind.Line or MarkupKind.Arrow or MarkupKind.Freehand
            ? _activeMarkup with {
                Points = _activeMarkup.Points.Select(p => new NormalizedPoint(p.X + dx, p.Y + dy)).ToImmutableArray(),
            }
            : _activeMarkup with {
                X = _activeMarkup.X + dx,
                Y = _activeMarkup.Y + dy,
            };

        ReplaceLive(vm, updated);
    }

    private void MoveEndpoint(PageEditorViewModel vm, Point viewPos, bool shift) {
        if (_activeMarkup is null || _activeMarkup.Points.Length < 2) {
            return;
        }

        Point anchor = UnrotatedToView(
            _activeHandle == HandleKind.StartPoint ? _activeMarkup.Points[^1] : _activeMarkup.Points[0],
            vm.Rotation);
        Point moved = shift ? ConstrainAngle(anchor, viewPos) : viewPos;
        NormalizedPoint uMoved = ViewToUnrotated(moved, vm.Rotation);

        ImmutableArray<NormalizedPoint> next = _activeHandle == HandleKind.StartPoint
            ? [uMoved, _activeMarkup.Points[^1]]
            : [_activeMarkup.Points[0], uMoved];
        ReplaceLive(vm, _activeMarkup with { Points = next });
    }

    private void ResizeRect(PageEditorViewModel vm, Point viewPos, bool shift) {
        if (_activeMarkup is null) {
            return;
        }

        Rect rect = UnrotatedRectToView(_activeMarkup, vm.Rotation);
        double left = rect.X;
        double top = rect.Y;
        double right = rect.Right;
        double bottom = rect.Bottom;

        if (_activeHandle is HandleKind.TopLeft or HandleKind.Left or HandleKind.BottomLeft) {
            left = Math.Min(viewPos.X, right - 8);
        }

        if (_activeHandle is HandleKind.TopRight or HandleKind.Right or HandleKind.BottomRight) {
            right = Math.Max(viewPos.X, left + 8);
        }

        if (_activeHandle is HandleKind.TopLeft or HandleKind.Top or HandleKind.TopRight) {
            top = Math.Min(viewPos.Y, bottom - 8);
        }

        if (_activeHandle is HandleKind.BottomLeft or HandleKind.Bottom or HandleKind.BottomRight) {
            bottom = Math.Max(viewPos.Y, top + 8);
        }

        if (_activeMarkup.Kind == MarkupKind.Signature) {
            double aspect = rect.Width / Math.Max(1.0, rect.Height);
            if (_activeHandle is HandleKind.Top or HandleKind.Bottom) {
                double newH = Math.Max(8, bottom - top);
                double newW = newH * aspect;
                right = left + newW;
            } else {
                double newW = Math.Max(8, right - left);
                double newH = newW / aspect;
                if (_activeHandle is HandleKind.TopLeft or HandleKind.TopRight) {
                    top = bottom - newH;
                } else {
                    bottom = top + newH;
                }
            }

            vm.LastSignatureWidth = (right - left) / Math.Max(1.0, _pageWidth);
        } else if (shift && _activeMarkup.Kind is MarkupKind.Box or MarkupKind.Ellipse) {
            double size = Math.Max(right - left, bottom - top);
            right = left + size;
            bottom = top + size;
        }

        NormalizedPoint u1 = ViewToUnrotated(new Point(left, top), vm.Rotation);
        NormalizedPoint u2 = ViewToUnrotated(new Point(right, bottom), vm.Rotation);
        ReplaceLive(vm, _activeMarkup with {
            X = Math.Min(u1.X, u2.X),
            Y = Math.Min(u1.Y, u2.Y),
            Width = Math.Abs(u2.X - u1.X),
            Height = Math.Abs(u2.Y - u1.Y),
        });
    }

    private static void ReplaceLive(PageEditorViewModel vm, PageMarkup updated) {
        int idx = IndexOf(vm.Markups, updated.Id);
        if (idx >= 0) {
            vm.Markups = vm.Markups.SetItem(idx, updated);
        }
    }

    private static int IndexOf(ImmutableArray<PageMarkup> markups, Guid id) {
        for (int i = 0; i < markups.Length; i++) {
            if (markups[i].Id == id) {
                return i;
            }
        }

        return -1;
    }

    private bool IsTooSmall(PageMarkup markup) {
        if (markup.Kind == MarkupKind.Freehand) {
            return markup.Points.Length < 2;
        }

        if (markup.Kind is MarkupKind.Line or MarkupKind.Arrow) {
            Point p1 = UnrotatedToView(markup.Points[0], _viewModel?.Rotation ?? 0);
            Point p2 = UnrotatedToView(markup.Points[^1], _viewModel?.Rotation ?? 0);
            return Hypot(p2.X - p1.X, p2.Y - p1.Y) < 4;
        }

        Rect rect = UnrotatedRectToView(markup, _viewModel?.Rotation ?? 0);
        return rect.Width < 4 && rect.Height < 4;
    }

    private PageMarkup? HitTestMarkup(ImmutableArray<PageMarkup> markups, Point viewPos, int rotation) {
        for (int i = markups.Length - 1; i >= 0; i--) {
            PageMarkup m = markups[i];
            if (m.Kind is MarkupKind.Line or MarkupKind.Arrow) {
                Point p1 = UnrotatedToView(m.Points[0], rotation);
                Point p2 = UnrotatedToView(m.Points[^1], rotation);
                if (DistanceToSegment(viewPos, p1, p2) <= 8) {
                    return m;
                }
            } else if (m.Kind == MarkupKind.Freehand) {
                for (int j = 1; j < m.Points.Length; j++) {
                    Point a = UnrotatedToView(m.Points[j - 1], rotation);
                    Point b = UnrotatedToView(m.Points[j], rotation);
                    if (DistanceToSegment(viewPos, a, b) <= 8) {
                        return m;
                    }
                }
            } else {
                Rect r = UnrotatedRectToView(m, rotation).Inflate(5);
                if (r.Contains(viewPos)) {
                    return m;
                }
            }
        }

        return null;
    }

    private bool HitTestHandle(PageMarkup markup, Point viewPos, int rotation, out HandleKind handle) {
        handle = default;
        if (markup.Kind is MarkupKind.Line or MarkupKind.Arrow) {
            if (markup.Points.Length < 2) {
                return false;
            }

            Point p1 = UnrotatedToView(markup.Points[0], rotation);
            Point p2 = UnrotatedToView(markup.Points[^1], rotation);
            if (Hypot(viewPos.X - p1.X, viewPos.Y - p1.Y) <= 8) {
                handle = HandleKind.StartPoint;
                return true;
            }

            if (Hypot(viewPos.X - p2.X, viewPos.Y - p2.Y) <= 8) {
                handle = HandleKind.EndPoint;
                return true;
            }

            return false;
        }

        if (markup.Kind == MarkupKind.Freehand) {
            return false;
        }

        Rect r = UnrotatedRectToView(markup, rotation);
        double mx = r.X + (r.Width * 0.5);
        double my = r.Y + (r.Height * 0.5);
        (HandleKind Kind, Point Pt)[] handles = [
            (HandleKind.TopLeft, r.TopLeft),
            (HandleKind.Top, new Point(mx, r.Top)),
            (HandleKind.TopRight, r.TopRight),
            (HandleKind.Right, new Point(r.Right, my)),
            (HandleKind.BottomRight, r.BottomRight),
            (HandleKind.Bottom, new Point(mx, r.Bottom)),
            (HandleKind.BottomLeft, r.BottomLeft),
            (HandleKind.Left, new Point(r.Left, my)),
        ];

        foreach ((HandleKind kind, Point pt) in handles) {
            if (Math.Abs(viewPos.X - pt.X) <= 7 && Math.Abs(viewPos.Y - pt.Y) <= 7) {
                handle = kind;
                return true;
            }
        }

        return false;
    }

    private static double DistanceToSegment(Point p, Point a, Point b) {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double lenSq = (dx * dx) + (dy * dy);
        if (lenSq < 0.001) {
            return Hypot(p.X - a.X, p.Y - a.Y);
        }

        double t = Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / lenSq, 0, 1);
        return Hypot(p.X - (a.X + (t * dx)), p.Y - (a.Y + (t * dy)));
    }

    private static double Hypot(double dx, double dy) => Math.Sqrt((dx * dx) + (dy * dy));

    private Point ClampToCanvas(Point p) => new(Math.Clamp(p.X, 0, _pageWidth), Math.Clamp(p.Y, 0, _pageHeight));

    private static Point ConstrainSquare(Point start, Point current) {
        double dx = current.X - start.X;
        double dy = current.Y - start.Y;
        double size = Math.Max(Math.Abs(dx), Math.Abs(dy));
        return new Point(start.X + (Math.Sign(dx) * size), start.Y + (Math.Sign(dy) * size));
    }

    private static Point ConstrainAngle(Point start, Point current) {
        double dx = current.X - start.X;
        double dy = current.Y - start.Y;
        double len = Hypot(dx, dy);
        double angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4.0)) * (Math.PI / 4.0);
        return new Point(start.X + (len * Math.Cos(angle)), start.Y + (len * Math.Sin(angle)));
    }

    private NormalizedPoint ViewToUnrotated(Point viewPos, int rotation) {
        double vx = viewPos.X / Math.Max(1.0, _pageWidth);
        double vy = viewPos.Y / Math.Max(1.0, _pageHeight);
        return PageRef.NormalizeRotation(rotation) switch {
            90 => new NormalizedPoint(vy, 1.0 - vx),
            180 => new NormalizedPoint(1.0 - vx, 1.0 - vy),
            270 => new NormalizedPoint(1.0 - vy, vx),
            _ => new NormalizedPoint(vx, vy),
        };
    }

    private Point UnrotatedToView(NormalizedPoint u, int rotation) {
        (double vx, double vy) = PageRef.NormalizeRotation(rotation) switch {
            90 => (1.0 - u.Y, u.X),
            180 => (1.0 - u.X, 1.0 - u.Y),
            270 => (u.Y, 1.0 - u.X),
            _ => (u.X, u.Y),
        };
        return new Point(vx * _pageWidth, vy * _pageHeight);
    }

    private Rect UnrotatedRectToView(PageMarkup m, int rotation) {
        Point a = UnrotatedToView(new NormalizedPoint(m.X, m.Y), rotation);
        Point b = UnrotatedToView(new NormalizedPoint(m.X + m.Width, m.Y + m.Height), rotation);
        double x = Math.Min(a.X, b.X);
        double y = Math.Min(a.Y, b.Y);
        return new Rect(x, y, Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
    }

    private static PageMarkup NewLine(PageEditorViewModel vm, MarkupKind kind, NormalizedPoint p1, NormalizedPoint p2) => new() {
        Kind = kind,
        Points = [p1, p2],
        InkColor = vm.InkColor,
        StrokeWidth = vm.StrokeWidth,
    };

    private static PageMarkup NewRect(PageEditorViewModel vm, MarkupKind kind, NormalizedPoint p1, NormalizedPoint p2) => new() {
        Kind = kind,
        X = Math.Min(p1.X, p2.X),
        Y = Math.Min(p1.Y, p2.Y),
        Width = Math.Abs(p2.X - p1.X),
        Height = Math.Abs(p2.Y - p1.Y),
        InkColor = vm.InkColor,
        FillColor = vm.FillColor,
        StrokeWidth = vm.StrokeWidth,
    };

    private static PageMarkup NewFreehand(PageEditorViewModel vm, NormalizedPoint start) => new() {
        Kind = MarkupKind.Freehand,
        Points = [start],
        InkColor = vm.InkColor,
        StrokeWidth = vm.StrokeWidth,
    };
}
