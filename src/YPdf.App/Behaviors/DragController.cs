using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using YPdf.App.Controls;
using YPdf.App.ViewModels;
using YPdf.App.Views;

namespace YPdf.App.Behaviors;

/// <summary>
/// Clicks, selection and dragging of pages and source cards inside the window (doc/ui-design.md §3). Internal drags use
/// pointer capture, not OLE drag and drop: they never leave the window, and this keeps the ghost, the insertion markers,
/// auto-scrolling and Esc fully under control. Files dragged in from other apps use Avalonia's DragDrop (see MainWindow).
/// </summary>
internal sealed class DragController {
    private const double _dragThreshold = 4;
    private const double _outputGap = 28;
    private const double _cardGap = 12;
    private const double _autoScrollZone = 48;

    private readonly MainWindow _window;
    private readonly DispatcherTimer _autoScroll;

    private Point _pressPoint;
    private PageViewModel? _pressedPage;
    private SourceCardViewModel? _pressedCard;
    private bool _deferredClick;
    private bool _dragging;
    private IPointer? _pointer;
    private Point _lastPoint;
    private IReadOnlyList<PageViewModel> _draggedPages = Array.Empty<PageViewModel>();
    private SourceCardViewModel? _draggedCard;

    public DragController(MainWindow window) {
        _window = window;
        _window.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Bubble);
        _window.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        _window.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        _window.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => Cancel(), RoutingStrategies.Bubble);
        _autoScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _autoScroll.Tick += (_, _) => AutoScroll();
    }

    private MainViewModel? _viewModel => _window.ViewModel;

    // ---------------------------------------------------------------- pointer handling

    private void OnPressed(object? sender, PointerPressedEventArgs e) {
        if (_viewModel is not MainViewModel vm || vm.IsSaving || vm.Preview is not null || !e.GetCurrentPoint(_window).Properties.IsLeftButtonPressed) {
            return;
        }

        Visual? source = e.Source as Visual;
        if (source?.FindAncestorOfType<Button>(includeSelf: true) is not null) {
            return;
        }

        _pressPoint = e.GetPosition(_window);
        PageThumbnail? thumbnail = source?.FindAncestorOfType<PageThumbnail>(includeSelf: true);
        if (thumbnail?.DataContext is PageViewModel page) {
            if (e.ClickCount == 2) {
                vm.OpenPreview(page);
                e.Handled = true;
                return;
            }

            bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            _pressedPage = page;
            _deferredClick = page.IsSelected && !shift;
            if (!_deferredClick) {
                vm.ClickPage(page, control, shift);
            }

            _pointer = e.Pointer;
            e.Handled = true;
            return;
        }

        Border? title = source?.FindAncestorOfType<Border>(includeSelf: true);
        while (title is not null && !title.Classes.Contains("cardTitle")) {
            title = title.FindAncestorOfType<Border>();
        }

        if (title?.DataContext is SourceCardViewModel card && !card.IsLoading) {
            _pressedCard = card;
            _pointer = e.Pointer;
            e.Handled = true;
            return;
        }

        if (source?.FindAncestorOfType<Avalonia.Controls.Primitives.ScrollBar>(includeSelf: true) is null) {
            vm.ClearSelection();
        }
    }

    private void OnMoved(object? sender, PointerEventArgs e) {
        if (_viewModel?.IsSaving == true) {
            Cancel();
            return;
        }

        if (_pointer is null || e.Pointer != _pointer) {
            return;
        }

        Point point = e.GetPosition(_window);
        _lastPoint = point;
        if (!_dragging) {
            if (Math.Abs(point.X - _pressPoint.X) < _dragThreshold && Math.Abs(point.Y - _pressPoint.Y) < _dragThreshold) {
                return;
            }

            StartDrag(e);
        }

        if (_dragging) {
            UpdateDrag(point);
        }
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e) {
        if (_viewModel?.IsSaving == true) {
            Cancel();
            return;
        }

        if (_pointer is null || e.Pointer != _pointer) {
            return;
        }

        if (_dragging) {
            Drop(e.GetPosition(_window), e.KeyModifiers.HasFlag(KeyModifiers.Control));
        } else if (_deferredClick && _pressedPage is not null && _viewModel is MainViewModel vm) {
            vm.ClickPage(_pressedPage, e.KeyModifiers.HasFlag(KeyModifiers.Control), false);
        }

        Reset();
    }

    /// <summary>Cancels a running drag. Returns true if there was one.</summary>
    public bool Cancel() {
        bool wasDragging = _dragging;
        Reset();
        return wasDragging;
    }

    private void Reset() {
        _dragging = false;
        _deferredClick = false;
        _pressedPage = null;
        _pressedCard = null;
        _draggedCard = null;
        _draggedPages = Array.Empty<PageViewModel>();
        _autoScroll.Stop();
        _window.GhostPanel.IsVisible = false;
        HideMarkers();
        if (_pointer is not null) {
            IPointer pointer = _pointer;
            _pointer = null;
            if (pointer.Captured is not null) {
                pointer.Capture(null);
            }
        }
    }

    // ---------------------------------------------------------------- dragging

    private void StartDrag(PointerEventArgs e) {
        if (_viewModel is not MainViewModel vm) {
            return;
        }

        if (_pressedPage is not null) {
            if (!_pressedPage.IsSelected) {
                vm.ClickPage(_pressedPage, false, false);
            }

            _draggedPages = vm.SelectedPages;
            if (_draggedPages.Count == 0) {
                return;
            }

            ShowGhost(_draggedPages, _draggedPages.Count);
        } else if (_pressedCard is not null) {
            _draggedCard = _pressedCard;
            ShowGhost(_pressedCard.Pages.Take(2).ToList(), _pressedCard.Pages.Count);
        } else {
            return;
        }

        _deferredClick = false;
        _dragging = true;
        e.Pointer.Capture(_window);
        _autoScroll.Start();
    }

    private void UpdateDrag(Point point) {
        double halfW = (_window.GhostPanel.Bounds.Width > 0 ? _window.GhostPanel.Bounds.Width : _window.GhostFrontBorder.Width) / 2;
        double halfH = (_window.GhostPanel.Bounds.Height > 0 ? _window.GhostPanel.Bounds.Height : _window.GhostFrontBorder.Height) / 2;
        Canvas.SetLeft(_window.GhostPanel, point.X - halfW);
        Canvas.SetTop(_window.GhostPanel, point.Y - halfH);
        HideMarkers();
        if (IsOver(_window.OutputAreaPanel, point)) {
            ShowOutputMarker(OutputGap(point));
        } else if (_draggedCard is not null && IsOver(_window.SourcesAreaPanel, point)) {
            ShowSourcesMarker(SourcesGap(point));
        }
    }

    private void Drop(Point point, bool control) {
        if (_viewModel is not MainViewModel vm) {
            return;
        }

        if (IsOver(_window.OutputAreaPanel, point)) {
            (int gap, bool afterCut) = OutputGap(point);
            if (_draggedCard is not null) {
                vm.DropCardOnOutput(_draggedCard, gap, afterCut);
            } else {
                vm.DropPagesOnOutput(_draggedPages, gap, control, afterCut);
            }
        } else if (_draggedCard is not null && IsOver(_window.SourcesAreaPanel, point)) {
            vm.MoveCard(_draggedCard, SourcesGap(point));
        }
    }

    private void ShowGhost(IReadOnlyList<PageViewModel> pages, int count) {
        const double height = 92;
        PageViewModel first = pages[0];
        _window.GhostFrontBorder.Width = height * first.ThumbWidth / first.ThumbHeight;
        _window.GhostFrontBorder.Height = height;
        _window.GhostFrontImageControl.Source = first.Thumbnail;
        _window.GhostBackBorder.IsVisible = pages.Count > 1;
        if (pages.Count > 1) {
            PageViewModel second = pages[1];
            _window.GhostBackBorder.Width = height * second.ThumbWidth / second.ThumbHeight;
            _window.GhostBackBorder.Height = height;
            _window.GhostBackImageControl.Source = second.Thumbnail;
        }

        _window.GhostCountText.Text = count.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _window.GhostPanel.IsVisible = true;
    }

    private void AutoScroll() {
        if (!_dragging) {
            return;
        }

        if (IsOver(_window.OutputAreaPanel, _lastPoint)) {
            Scroll(_window.OutputScrollViewer, _lastPoint, horizontal: true);
        } else if (IsOver(_window.SourcesAreaPanel, _lastPoint)) {
            Scroll(_window.SourcesScrollViewer, _lastPoint, horizontal: false);
        } else {
            return;
        }

        UpdateDrag(_lastPoint);
    }

    private void Scroll(ScrollViewer viewer, Point windowPoint, bool horizontal) {
        Point point = _window.TranslatePoint(windowPoint, viewer) ?? default;
        double position = horizontal ? point.X : point.Y;
        double length = horizontal ? viewer.Bounds.Width : viewer.Bounds.Height;
        double speed = 0;
        if (position < _autoScrollZone) {
            speed = -(_autoScrollZone - position) / _autoScrollZone * 18;
        } else if (position > length - _autoScrollZone) {
            speed = (position - (length - _autoScrollZone)) / _autoScrollZone * 18;
        }

        if (speed != 0) {
            viewer.Offset = horizontal ? viewer.Offset.WithX(Math.Max(0, viewer.Offset.X + speed)) : viewer.Offset.WithY(Math.Max(0, viewer.Offset.Y + speed));
        }
    }

    // ---------------------------------------------------------------- files from other apps

    public void ShowExternalTarget(Point windowPoint) {
        HideMarkers();
        if (IsOver(_window.OutputAreaPanel, windowPoint)) {
            ShowOutputMarker(OutputGap(windowPoint));
            Scroll(_window.OutputScrollViewer, windowPoint, horizontal: true);
        } else if (IsOver(_window.SourcesAreaPanel, windowPoint)) {
            _window.SourcesDropFeedbackPanel.IsVisible = true;
        }
    }

    public (int Gap, bool AfterCut)? OutputGapForExternalDrop(Point windowPoint) =>
        IsOver(_window.OutputAreaPanel, windowPoint) ? OutputGap(windowPoint) : null;

    // ---------------------------------------------------------------- gaps and markers

    public void HideMarkers() {
        _window.OutputMarkerBorder.IsVisible = false;
        _window.SourcesMarkerBorder.IsVisible = false;
        _window.SourcesDropFeedbackPanel.IsVisible = false;
        if (_viewModel is MainViewModel vm) {
            vm.DropTile.IsDropTarget = false;
        }
    }

    private bool IsOver(Visual area, Point windowPoint) {
        Point? local = _window.TranslatePoint(windowPoint, area);
        return local is Point p && new Rect(area.Bounds.Size).Contains(p);
    }

    /// <summary>Realized output page containers with their bounds in output-list coordinates, in order.</summary>
    private List<(OutputPageViewModel Page, Rect Bounds)> OutputContainers() {
        List<(OutputPageViewModel, Rect)> result = new();
        foreach (Control container in _window.OutputItemsControl.GetRealizedContainers()) {
            if (container.DataContext is OutputPageViewModel page && container.IsVisible) {
                Point? origin = container.TranslatePoint(default, _window.OutputItemsControl);
                if (origin is Point o) {
                    result.Add((page, new Rect(o, container.Bounds.Size).Deflate(new Thickness(0, 0, _outputGap, 0))));
                }
            }
        }

        result.Sort((a, b) => a.Item1.Position.CompareTo(b.Item1.Position));
        return result;
    }

    private (int Gap, bool AfterCut) OutputGap(Point windowPoint) {
        if (_viewModel is not MainViewModel vm) {
            return (0, false);
        }

        Point point = _window.TranslatePoint(windowPoint, _window.OutputItemsControl) ?? default;
        List<(OutputPageViewModel Page, Rect Bounds)> containers = OutputContainers();
        foreach ((OutputPageViewModel page, Rect bounds) in containers) {
            if (point.X < bounds.Center.X) {
                int gap = page.Position - 1;
                bool afterCut = vm.Session.State.Cuts.Contains(gap) && point.X >= bounds.Left - _outputGap / 2;
                return (gap, afterCut);
            }
        }

        return (containers.Count > 0 ? containers[^1].Page.Position : vm.OutputCount, false);
    }

    private void ShowOutputMarker((int Gap, bool AfterCut) insertion) {
        int gap = insertion.Gap;
        if (_viewModel is MainViewModel vm && gap >= vm.OutputCount) {
            // At the end there is no "between": the drop tile itself is the target.
            vm.DropTile.IsDropTarget = true;
            return;
        }

        List<(OutputPageViewModel Page, Rect Bounds)> containers = OutputContainers();
        double x;
        double top;
        double height = OutputPageViewModel.BaseHeight * (_viewModel?.Zoom ?? 1);
        (OutputPageViewModel Page, Rect Bounds) after = containers.FirstOrDefault(c => c.Page.Position - 1 == gap);
        (OutputPageViewModel Page, Rect Bounds) before = containers.FirstOrDefault(c => c.Page.Position == gap);
        if (after.Page is not null) {
            x = after.Bounds.Left - _outputGap / 2;
            top = after.Bounds.Top;
        } else if (before.Page is not null) {
            x = before.Bounds.Right + _outputGap / 2;
            top = before.Bounds.Top;
        } else {
            x = -6;
            top = 0;
        }

        if (_viewModel?.Session.State.Cuts.Contains(gap) == true) {
            x += insertion.AfterCut ? 5 : -5;
        }

        Point? overlay = _window.OutputItemsControl.TranslatePoint(new Point(x, top), _window.OutputOverlayCanvas);
        if (overlay is not Point p) {
            return;
        }

        Border marker = _window.OutputMarkerBorder;
        marker.Height = height;
        Canvas.SetLeft(marker, Math.Max(2, p.X - 2));
        Canvas.SetTop(marker, p.Y);
        marker.IsVisible = true;
    }

    private List<(SourceCardViewModel Card, Rect Bounds)> CardContainers() {
        List<(SourceCardViewModel, Rect)> result = new();
        if (_viewModel is not MainViewModel vm) {
            return result;
        }

        foreach (Control container in _window.SourcesItemsControl.GetRealizedContainers()) {
            if (container.DataContext is SourceCardViewModel card && container.IsVisible) {
                Point? origin = container.TranslatePoint(default, _window.SourcesItemsControl);
                if (origin is Point o) {
                    result.Add((card, new Rect(o, container.Bounds.Size).Deflate(new Thickness(0, 0, 0, _cardGap))));
                }
            }
        }

        result.Sort((a, b) => vm.Sources.IndexOf(a.Item1).CompareTo(vm.Sources.IndexOf(b.Item1)));
        return result;
    }

    private int SourcesGap(Point windowPoint) {
        if (_viewModel is not MainViewModel vm) {
            return 0;
        }

        Point point = _window.TranslatePoint(windowPoint, _window.SourcesItemsControl) ?? default;
        List<(SourceCardViewModel Card, Rect Bounds)> containers = CardContainers();
        foreach ((SourceCardViewModel card, Rect bounds) in containers) {
            if (point.Y < bounds.Center.Y) {
                return vm.Sources.IndexOf(card);
            }
        }

        return containers.Count > 0 ? vm.Sources.IndexOf(containers[^1].Card) + 1 : vm.Sources.Count;
    }

    private void ShowSourcesMarker(int gap) {
        if (_viewModel is not MainViewModel vm) {
            return;
        }

        List<(SourceCardViewModel Card, Rect Bounds)> containers = CardContainers();
        (SourceCardViewModel Card, Rect Bounds) after = containers.FirstOrDefault(c => vm.Sources.IndexOf(c.Card) == gap);
        (SourceCardViewModel Card, Rect Bounds) before = containers.FirstOrDefault(c => vm.Sources.IndexOf(c.Card) == gap - 1);
        Rect reference;
        double y;
        if (after.Card is not null) {
            reference = after.Bounds;
            y = after.Bounds.Top - _cardGap / 2;
        } else if (before.Card is not null) {
            reference = before.Bounds;
            y = before.Bounds.Bottom + _cardGap / 2;
        } else {
            return;
        }

        Point? overlay = _window.SourcesItemsControl.TranslatePoint(new Point(reference.Left, y), _window.SourcesOverlayCanvas);
        if (overlay is not Point p) {
            return;
        }

        Border marker = _window.SourcesMarkerBorder;
        marker.Width = reference.Width;
        Canvas.SetLeft(marker, p.X);
        Canvas.SetTop(marker, p.Y - 2);
        marker.IsVisible = true;
    }
}
