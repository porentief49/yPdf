using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YPdf.App.Services;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.App.ViewModels;

/// <summary>What the view model needs from the window: dialogs and scrolling.</summary>
public interface IMainView {
    Task<IReadOnlyList<string>> PickPdfFilesAsync(string? startFolder);

    Task<string?> PickSavePathAsync(bool split);

    Task<bool> ConfirmReplaceFilesAsync(IReadOnlyList<string> paths);

    Task<string?> AskPasswordAsync(string fileName, bool wasWrongPassword);

    Task<ImmutableArray<PageMarkup>?> EditPageAsync(OutputPage entry, SourceDocument document, IThumbnailRenderer renderer);

    void ScrollIntoView(SourceCardViewModel card);
}

/// <summary>A file to add as a source. Temporary copies are files dropped from other apps (Outlook, ZIP folders).</summary>
public sealed record FileToAdd(string Path, string? DisplayName = null, bool IsTemporaryCopy = false);

public enum ToastKind {
    Success,
    Info,
    Error,
}

public sealed class ToastViewModel {
    public ToastViewModel(ToastKind kind, string message, string? savedPath, bool canOpen = true) {
        Kind = kind;
        Message = message;
        SavedPath = savedPath;
        CanOpen = savedPath is not null && canOpen;
    }

    public ToastKind Kind { get; }

    public string Message { get; }

    public string? SavedPath { get; }

    public bool IsError => Kind == ToastKind.Error;

    public bool IsSuccess => Kind == ToastKind.Success;

    public bool HasActions => SavedPath is not null;

    public bool CanOpen { get; }
}

public sealed partial class PreviewViewModel : ViewModelBase {
    public PreviewViewModel(PageViewModel page) {
        Page = page;
    }

    public PageViewModel Page { get; }

    public string Caption => Page is OutputPageViewModel output
        ? $"{output.Position}  ·  {Page.PageLabel}"
        : Page.PageLabel;

    public int Rotation => Page.Rotation;

    [ObservableProperty]
    public partial Bitmap? Image { get; set; }

    [ObservableProperty]
    public partial bool HasError { get; set; }
}

public sealed partial class MainViewModel : ViewModelBase {
    public const double MinZoom = 0.5;
    public const double MaxZoom = 2.0;

    private readonly IPdfLoader _loader;
    private readonly IPdfComposer _composer;
    private readonly IThumbnailRenderer _renderer;
    private readonly AppSettings _settings;
    private readonly Dictionary<Guid, OutputPageViewModel> _outputPages = new();
    private readonly Dictionary<Guid, SourceCardViewModel> _cards = new();
    private readonly List<SourceCardViewModel> _loadingCards = new();
    private readonly DispatcherTimer _zoomOverlayTimer;
    private object? _selectionRow;
    private PageViewModel? _anchor;
    private int _toastVersion;
    private CancellationTokenSource? _previewLoad;

    public MainViewModel(IPdfLoader loader, IPdfComposer composer, IThumbnailRenderer renderer, AppSettings settings) {
        _loader = loader;
        _composer = composer;
        _renderer = renderer;
        _settings = settings;
        Thumbnails = new ThumbnailCache(renderer);
        DropTile = new DropTileViewModel(this);
        OutputItems.Add(DropTile);
        Zoom = Math.Clamp(settings.Zoom, MinZoom, MaxZoom);
        Session.Changed += (_, _) => SyncFromSession();
        _zoomOverlayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _zoomOverlayTimer.Tick += (_, _) => {
            _zoomOverlayTimer.Stop();
            IsZoomOverlayVisible = false;
        };
    }

    public IMainView? View { get; set; }

    public Session Session { get; } = new();

    public ThumbnailCache Thumbnails { get; }

    /// <summary>The output pages followed by the drop tile.</summary>
    public ObservableCollection<object> OutputItems { get; } = new();

    public ObservableCollection<SourceCardViewModel> Sources { get; } = new();

    public DropTileViewModel DropTile { get; }

    public IEnumerable<OutputPageViewModel> OutputPages => OutputItems.OfType<OutputPageViewModel>();

    public int OutputCount => Session.State.Output.Length;

    public string PageCountText {
        get {
            string count = OutputCount == 1 ? "1 page" : $"{OutputCount} pages";
            return Session.State.Cuts.Length == 0 ? count : $"{count} · {Session.State.Cuts.Length + 1} PDFs";
        }
    }

    private string _saveLabel => Session.State.Cuts.Length == 0 ? "Save PDF…" : $"Save {Session.State.Cuts.Length + 1} PDFs…";

    public bool HasSources => Sources.Count > 0;

    public object? SelectionRow => _selectionRow;

    public IReadOnlyList<PageViewModel> SelectedPages => _selectionRow is null
        ? Array.Empty<PageViewModel>()
        : RowPages(_selectionRow).Where(p => p.IsSelected).ToList();

    public bool HasOutputSelection => _selectionRow == this && OutputPages.Any(p => p.IsSelected);

    public double RenderScaling { get; private set; } = 1.0;

    /// <summary>Height of the window content in layout pixels, used to size the page preview.</summary>
    public double ViewportHeight { get; set; } = 800;

    [ObservableProperty]
    public partial double Zoom { get; set; }

    [ObservableProperty]
    public partial bool IsZoomOverlayVisible { get; set; }

    public string ZoomText => string.Format(CultureInfo.InvariantCulture, "{0:0} %", Zoom * 100);

    [ObservableProperty]
    public partial ToastViewModel? Toast { get; set; }

    [ObservableProperty]
    public partial PreviewViewModel? Preview { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    [ObservableProperty]
    public partial string SaveButtonText { get; set; } = "Save PDF…";

    /// <summary>Set by the window when it is too narrow for toolbar labels.</summary>
    [ObservableProperty]
    public partial bool IsCompactToolbar { get; set; }

    public IReadOnlyList<PageViewModel> RowPages(object row) => row == this
        ? OutputPages.ToList()
        : ((SourceCardViewModel)row).Pages;

    // ---------------------------------------------------------------- selection

    /// <summary>Click on a page: plain click selects it, Ctrl toggles it, Shift selects the range from the last clicked page.</summary>
    public void ClickPage(PageViewModel page, bool control, bool shift) {
        if (_selectionRow != page.Row) {
            ClearSelection();
            _selectionRow = page.Row;
        }

        IReadOnlyList<PageViewModel> row = RowPages(page.Row);
        if (shift && _anchor is not null && _anchor.Row == page.Row) {
            int from = IndexOf(row, _anchor);
            int to = IndexOf(row, page);
            if (!control) {
                foreach (PageViewModel other in row) {
                    other.IsSelected = false;
                }
            }

            for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++) {
                row[i].IsSelected = true;
            }
        } else if (control) {
            page.IsSelected = !page.IsSelected;
            _anchor = page;
        } else {
            foreach (PageViewModel other in row) {
                other.IsSelected = other == page;
            }

            _anchor = page;
        }

        OnSelectionChanged();
    }

    [RelayCommand]
    public void ClearSelection() {
        if (_selectionRow is not null) {
            foreach (PageViewModel page in RowPages(_selectionRow)) {
                page.IsSelected = false;
            }
        }

        _selectionRow = null;
        _anchor = null;
        OnSelectionChanged();
    }

    [RelayCommand]
    public void SelectAll() {
        object row = _selectionRow ?? this;
        _selectionRow = row;
        foreach (PageViewModel page in RowPages(row)) {
            page.IsSelected = true;
        }

        OnSelectionChanged();
    }

    private void SelectOutput(IEnumerable<Guid> ids) {
        ClearSelection();
        HashSet<Guid> set = ids.ToHashSet();
        if (set.Count == 0) {
            return;
        }

        _selectionRow = this;
        foreach (OutputPageViewModel page in OutputPages) {
            page.IsSelected = set.Contains(page.Id);
            if (page.IsSelected) {
                _anchor = page;
            }
        }

        OnSelectionChanged();
    }

    private void OnSelectionChanged() {
        OnPropertyChanged(nameof(HasOutputSelection));
        RotateLeftCommand.NotifyCanExecuteChanged();
        RotateRightCommand.NotifyCanExecuteChanged();
        DuplicateCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    private static int IndexOf(IReadOnlyList<PageViewModel> row, PageViewModel page) {
        for (int i = 0; i < row.Count; i++) {
            if (row[i] == page) {
                return i;
            }
        }

        return -1;
    }

    private List<Guid> SelectedOutputIds() => OutputPages.Where(p => p.IsSelected).Select(p => p.Id).ToList();

    // ---------------------------------------------------------------- output commands

    [RelayCommand(CanExecute = nameof(HasOutputSelection))]
    private void RotateLeft() => Session.RotatePages(SelectedOutputIds(), -90);

    [RelayCommand(CanExecute = nameof(HasOutputSelection))]
    private void RotateRight() => Session.RotatePages(SelectedOutputIds(), 90);

    [RelayCommand(CanExecute = nameof(HasOutputSelection))]
    private void Duplicate() => SelectOutput(Session.DuplicatePages(SelectedOutputIds()));

    [RelayCommand(CanExecute = nameof(HasOutputSelection))]
    private void Delete() {
        Session.RemovePages(SelectedOutputIds());
        ClearSelection();
    }

    public void RotatePage(OutputPageViewModel page, int degrees) => Session.RotatePages([page.Id], degrees);

    public void DuplicatePage(OutputPageViewModel page) => SelectOutput(Session.DuplicatePages([page.Id]));

    public void DeletePage(OutputPageViewModel page) {
        Session.RemovePages([page.Id]);
        if (_selectionRow == this && !OutputPages.Any(p => p.IsSelected)) {
            _selectionRow = null;
            _anchor = null;
            OnSelectionChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => Session.Undo();

    private bool CanUndo() => Session.CanUndo;

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => Session.Redo();

    private bool CanRedo() => Session.CanRedo;

    [RelayCommand(CanExecute = nameof(CanMergeAll))]
    private void MergeAll() {
        ClearSelection();
        Session.MergeAll();
    }

    private bool CanMergeAll() => Session.State.Sources.Length > 0;

    public bool AllGapsCut => OutputCount > 1 && Session.State.Cuts.Length == OutputCount - 1;

    public string CutAllButtonText => AllGapsCut ? "Uncut all" : "Cut all";

    public string CutAllTooltip => AllGapsCut ? "Remove all cuts" : "Cut between all pages";

    [RelayCommand(CanExecute = nameof(CanToggleCutAll))]
    private void ToggleCutAll() {
        if (AllGapsCut) {
            Session.ClearCuts();
        } else {
            Session.CutAll();
        }
    }

    private bool CanToggleCutAll() => OutputCount > 1;

    [RelayCommand]
    private void RemoveSource(SourceCardViewModel card) {
        if (card.Document is null) {
            return;
        }

        if (_selectionRow == card) {
            ClearSelection();
        }

        Session.RemoveSource(card.Document.Id);
    }

    // ---------------------------------------------------------------- drag and drop targets

    /// <summary>Drops dragged pages into the output at a gap. Source pages are copied; output pages are moved, or copied with Ctrl.</summary>
    public void DropPagesOnOutput(IReadOnlyList<PageViewModel> pages, int gapIndex, bool copy, bool afterCut = false) {
        if (pages.Count == 0) {
            return;
        }

        if (pages[0] is OutputPageViewModel) {
            List<Guid> ids = pages.OfType<OutputPageViewModel>().Select(p => p.Id).ToList();
            if (copy) {
                SelectOutput(Session.CopyPages(ids, gapIndex, afterCut));
            } else {
                Session.MovePages(ids, gapIndex, afterCut);
                SelectOutput(ids);
            }
        } else {
            SelectOutput(Session.InsertPages(gapIndex, pages.Select(p => new PageRef(p.Document.Id, p.PageIndex)), afterCut));
        }
    }

    public void DropCardOnOutput(SourceCardViewModel card, int gapIndex, bool afterCut = false) {
        if (card.Document is not null) {
            SelectOutput(Session.InsertPages(gapIndex, card.Document.AllPages(), afterCut));
        }
    }

    public void MoveCard(SourceCardViewModel card, int gapIndex) {
        if (card.Document is not null) {
            Session.MoveSource(card.Document.Id, Math.Min(gapIndex, Session.State.Sources.Length));
        }
    }

    // ---------------------------------------------------------------- adding sources

    [RelayCommand]
    private async Task AddPdfsAsync() {
        if (View is null) {
            return;
        }

        IReadOnlyList<string> paths = await View.PickPdfFilesAsync(_settings.LastAddFolder);
        if (paths.Count > 0) {
            _settings.LastAddFolder = Path.GetDirectoryName(paths[0]);
            await AddFilesAsync(paths.Select(p => new FileToAdd(p)).ToList(), null);
        }
    }

    /// <summary>
    /// Loads files as sources. With <paramref name="insertAt"/>, all their pages are also inserted into the output at
    /// that gap, in file order; files that are already loaded are not added again but their pages are still inserted.
    /// Adding the sources and inserting the pages is one undo step.
    /// </summary>
    public async Task AddFilesAsync(IReadOnlyList<FileToAdd> files, int? insertAt, bool afterCut = false) {
        if (IsSaving) {
            return;
        }

        List<(FileToAdd File, SourceCardViewModel? Card, SourceDocument? Existing)> items = new();
        foreach (FileToAdd file in files) {
            SourceDocument? existing = file.IsTemporaryCopy ? null : Session.FindSource(SourceDocument.CreateIdentityKey(file.Path, false, []));
            if (existing is not null) {
                items.Add((file, null, existing));
                continue;
            }

            SourceCardViewModel card = new(this, file.DisplayName ?? Path.GetFileName(file.Path));
            _loadingCards.Add(card);
            Sources.Add(card);
            items.Add((file, card, null));
        }

        OnPropertyChanged(nameof(HasSources));
        SaveCommand.NotifyCanExecuteChanged();
        List<SourceDocument> added = new();
        List<SourceDocument> inOrder = new();
        List<SourceDocument> duplicates = new();
        foreach ((FileToAdd file, SourceCardViewModel? card, SourceDocument? existing) in items) {
            if (existing is not null) {
                inOrder.Add(existing);
                duplicates.Add(existing);
                continue;
            }

            SourceDocument? document = await LoadWithPasswordAsync(file, card!.NameText);
            _loadingCards.Remove(card);
            if (document is null) {
                Sources.Remove(card);
                continue;
            }

            SourceDocument? sameContent = Session.FindSource(document.IdentityKey) ?? added.FirstOrDefault(d => d.IdentityKey == document.IdentityKey);
            if (sameContent is not null) {
                Sources.Remove(card);
                inOrder.Add(sameContent);
                duplicates.Add(sameContent);
                continue;
            }

            card.SetDocument(document);
            _cards[document.Id] = card;
            added.Add(document);
            inOrder.Add(document);
        }

        if (added.Count > 0 || (insertAt is not null && inOrder.Count > 0)) {
            IReadOnlyList<Guid> inserted = Session.AddSources(added, inOrder, insertAt, afterCut);
            if (inserted.Count > 0) {
                SelectOutput(inserted);
            }
        } else {
            SyncFromSession();
        }

        foreach (SourceDocument duplicate in duplicates.Distinct()) {
            if (_cards.TryGetValue(duplicate.Id, out SourceCardViewModel? card)) {
                Highlight(card);
            }

            SaveCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task<SourceDocument?> LoadWithPasswordAsync(FileToAdd file, string name) {
        string? password = null;
        while (true) {
            try {
                return await _loader.LoadAsync(new PdfLoadRequest(file.Path, file.DisplayName, file.IsTemporaryCopy, password), CancellationToken.None);
            } catch (PdfPasswordRequiredException exception) {
                password = View is null ? null : await View.AskPasswordAsync(name, exception.WasWrongPassword);
                if (password is null) {
                    return null;
                }
            } catch (PdfLoadException exception) {
                ShowToast(ToastKind.Error, $"Couldn't open {name}: {exception.Message}");
                return null;
            }
        }
    }

    private void Highlight(SourceCardViewModel card) {
        View?.ScrollIntoView(card);
        card.IsHighlighted = true;
        DispatcherTimer.RunOnce(() => card.IsHighlighted = false, TimeSpan.FromMilliseconds(1200));
    }

    // ---------------------------------------------------------------- saving

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync() {
        if (View is null) {
            return;
        }

        IsSaving = true;
        SessionState snapshot = Session.State;
        Dictionary<Guid, SourceDocument> documents = snapshot.Output.Select(p => p.Page.SourceId).Distinct()
            .ToDictionary(id => id, Session.GetDocument);
        SourceDocument Resolve(Guid id) => documents[id];
        string? path = null;
        try {
            path = await View.PickSavePathAsync(snapshot.Cuts.Length > 0);
            if (path is null) {
                return;
            }

            Stopwatch watch = Stopwatch.StartNew();
            Progress<double> progress = new(value => {
                if (IsSaving && watch.ElapsedMilliseconds > 300) {
                    SaveButtonText = string.Format(CultureInfo.InvariantCulture, "Saving… {0:0} %", value * 100);
                }
            });
            if (snapshot.Cuts.Length == 0) {
                await _composer.ComposeAsync(snapshot.Output, Resolve, path, progress, CancellationToken.None);
                ShowToast(ToastKind.Success, $"Saved {Path.GetFileName(path)}", path);
            } else {
                IReadOnlyList<SplitPdfExporter.Target> targets = await Task.Run(() => SplitPdfExporter.Prepare(snapshot, Resolve, path));
                List<string> conflicts = targets.Where(t => t.OriginalHash is not null).Select(t => t.Path).ToList();
                if (conflicts.Count > 0 && !await View.ConfirmReplaceFilesAsync(conflicts)) {
                    return;
                }

                await new SplitPdfExporter(_composer).SaveAsync(targets, Resolve, progress, CancellationToken.None);
                ShowToast(ToastKind.Success, $"Saved {targets.Count} PDFs", targets[0].Path, canOpen: false);
            }
        } catch (SplitExportCleanupException exception) {
            ShowToast(ToastKind.Error, exception.Message);
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            ShowToast(ToastKind.Error, $"Couldn't save {(path is null ? "PDF" : Path.GetFileName(path))}: {exception.Message}");
        } finally {
            IsSaving = false;
            SaveButtonText = _saveLabel;
        }
    }

    private bool CanSave() => !IsSaving && _loadingCards.Count == 0 && Session.State.Output.Length > 0;

    // ---------------------------------------------------------------- toasts

    public void ShowToast(ToastKind kind, string message, string? savedPath = null, bool canOpen = true) {
        ToastViewModel toast = new(kind, message, savedPath, canOpen);
        Toast = toast;
        int version = ++_toastVersion;
        if (kind != ToastKind.Error) {
            DispatcherTimer.RunOnce(() => {
                if (_toastVersion == version) {
                    Toast = null;
                }
            }, TimeSpan.FromSeconds(6));
        }
    }

    [RelayCommand]
    private void DismissToast() => Toast = null;

    [RelayCommand]
    private void OpenSaved() {
        if (Toast?.SavedPath is string path) {
            Shell.Open(path);
            Toast = null;
        }
    }

    [RelayCommand]
    private void ShowSavedInFolder() {
        if (Toast?.SavedPath is string path) {
            Shell.ShowInFolder(path);
            Toast = null;
        }
    }

    // ---------------------------------------------------------------- zoom

    partial void OnZoomChanged(double value) {
        _settings.Zoom = value;
        DropTile.OnZoomChanged();
        foreach (OutputPageViewModel page in OutputPages) {
            page.OnZoomChanged();
        }

        foreach (SourceCardViewModel card in Sources) {
            card.OnZoomChanged();
        }

        OnPropertyChanged(nameof(ZoomText));
        if (_zoomOverlayTimer is not null) {
            IsZoomOverlayVisible = true;
            _zoomOverlayTimer.Stop();
            _zoomOverlayTimer.Start();
        }
    }

    public void ZoomBy(int steps) => Zoom = Math.Clamp(Math.Round((Zoom + steps * 0.1) * 10) / 10, MinZoom, MaxZoom);

    [RelayCommand]
    private void ZoomIn() => ZoomBy(1);

    [RelayCommand]
    private void ZoomOut() => ZoomBy(-1);

    [RelayCommand]
    private void ResetZoom() => Zoom = 1.0;

    public void SetRenderScaling(double scaling) {
        if (Math.Abs(scaling - RenderScaling) > 0.001) {
            RenderScaling = scaling;
        }
    }

    // ---------------------------------------------------------------- preview

    public void OpenPreview(PageViewModel page) {
        if (page is OutputPageViewModel outputPage) {
            _ = EditOutputPageAsync(outputPage);
            return;
        }

        Preview = new PreviewViewModel(page);
        _ = LoadPreviewAsync(Preview);
    }

    private async Task EditOutputPageAsync(OutputPageViewModel outputPage) {
        if (View is null) {
            return;
        }

        ImmutableArray<PageMarkup>? result = await View.EditPageAsync(outputPage.Entry, outputPage.Document, _renderer);
        if (result is ImmutableArray<PageMarkup> markups) {
            Session.SetPageMarkups(outputPage.Id, markups);
        }
    }

    [RelayCommand]
    private void ClosePreview() {
        _previewLoad?.Cancel();
        Preview = null;
    }

    /// <summary>Shows the previous or next page of the same row in the preview.</summary>
    public void NavigatePreview(int direction) {
        if (Preview is null) {
            return;
        }

        IReadOnlyList<PageViewModel> row = RowPages(Preview.Page.Row);
        int index = IndexOf(row, Preview.Page) + direction;
        if (index >= 0 && index < row.Count) {
            OpenPreview(row[index]);
        }
    }

    private async Task LoadPreviewAsync(PreviewViewModel preview) {
        _previewLoad?.Cancel();
        _previewLoad = new CancellationTokenSource();
        CancellationToken token = _previewLoad.Token;
        PageSize size = preview.Page.Size;
        double aspect = preview.Rotation is 90 or 270 ? size.Height / size.Width : size.Width / size.Height;
        double heightPixels = Math.Max(400, ViewportHeight - 140) * RenderScaling;
        int longest = (int)Math.Min(2400, aspect > 1 ? heightPixels * aspect : heightPixels);
        try {
            PageImage image = await _renderer.RenderAsync(preview.Page.Document, preview.Page.PageIndex, longest, RenderPriority.Visible, token);
            if (!token.IsCancellationRequested) {
                preview.Image = ToBitmap(image);
            }
        } catch (OperationCanceledException) {
        } catch (PdfLoadException) {
            preview.HasError = true;
        }
    }

    private static Bitmap ToBitmap(PageImage image) {
        System.Runtime.InteropServices.GCHandle pin = System.Runtime.InteropServices.GCHandle.Alloc(image.Pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try {
            return new Bitmap(Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul, pin.AddrOfPinnedObject(),
                new Avalonia.PixelSize(image.Width, image.Height), new Avalonia.Vector(96, 96), image.Stride);
        } finally {
            pin.Free();
        }
    }

    // ---------------------------------------------------------------- session → view models

    private void SyncFromSession() {
        SessionState state = Session.State;

        HashSet<Guid> keep = new();
        List<object> output = new(state.Output.Length + 1);
        for (int i = 0; i < state.Output.Length; i++) {
            OutputPage entry = state.Output[i];
            if (!_outputPages.TryGetValue(entry.Id, out OutputPageViewModel? page)) {
                page = new OutputPageViewModel(this, Session.GetDocument(entry.Page.SourceId), entry);
                _outputPages[entry.Id] = page;
            }

            page.Update(entry, i + 1);
            keep.Add(entry.Id);
            output.Add(page);
        }

        foreach (Guid removed in _outputPages.Keys.Where(id => !keep.Contains(id)).ToList()) {
            _outputPages[removed].Unrealize();
            _outputPages[removed].IsSelected = false;
            _outputPages.Remove(removed);
        }

        output.Add(DropTile);
        SyncCollection(OutputItems, output);

        List<SourceCardViewModel> cards = new();
        foreach (SourceDocument document in state.Sources) {
            if (!_cards.TryGetValue(document.Id, out SourceCardViewModel? card)) {
                card = new SourceCardViewModel(this, document.DisplayName);
                card.SetDocument(document);
                _cards[document.Id] = card;
            }

            cards.Add(card);
        }

        cards.AddRange(_loadingCards);
        foreach (SourceCardViewModel removed in Sources.Where(c => !cards.Contains(c)).ToList()) {
            foreach (SourcePageViewModel page in removed.Pages) {
                page.Unrealize();
                page.IsSelected = false;
            }
        }

        SyncCollection(Sources, cards);

        HashSet<(Guid, int)> used = state.Output.Select(p => (p.Page.SourceId, p.Page.PageIndex)).ToHashSet();
        foreach (SourceCardViewModel card in Sources) {
            foreach (SourcePageViewModel page in card.Pages) {
                page.SetUsed(used.Contains((page.Document.Id, page.PageIndex)));
            }
        }

        if (_selectionRow is SourceCardViewModel selectedCard && !Sources.Contains(selectedCard)) {
            _selectionRow = null;
            _anchor = null;
        }

        if (_anchor is OutputPageViewModel anchor && !_outputPages.ContainsKey(anchor.Id)) {
            _anchor = null;
        }

        OnPropertyChanged(nameof(OutputCount));
        OnPropertyChanged(nameof(PageCountText));
        OnPropertyChanged(nameof(AllGapsCut));
        OnPropertyChanged(nameof(CutAllButtonText));
        OnPropertyChanged(nameof(CutAllTooltip));
        if (!IsSaving) {
            SaveButtonText = _saveLabel;
        }
        OnPropertyChanged(nameof(HasSources));
        OnSelectionChanged();
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        MergeAllCommand.NotifyCanExecuteChanged();
        ToggleCutAllCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Makes <paramref name="target"/> equal to <paramref name="desired"/> with few changes, so realized containers stay.</summary>
    private static void SyncCollection<T>(ObservableCollection<T> target, IReadOnlyList<T> desired) where T : class {
        HashSet<T> wanted = desired.ToHashSet();
        for (int i = target.Count - 1; i >= 0; i--) {
            if (!wanted.Contains(target[i])) {
                target.RemoveAt(i);
            }
        }

        for (int i = 0; i < desired.Count; i++) {
            if (i < target.Count && ReferenceEquals(target[i], desired[i])) {
                continue;
            }

            int current = target.IndexOf(desired[i]);
            if (current >= 0) {
                target.Move(current, i);
            } else {
                target.Insert(i, desired[i]);
            }
        }
    }
}
