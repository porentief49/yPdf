using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using PdfX.App.Services;
using PdfX.Core.Model;
using PdfX.Core.Services;

namespace PdfX.App.ViewModels;

/// <summary>
/// A page thumbnail in the output or in a source card. Requests its bitmap while it is realized (on screen) and releases
/// it when its container is recycled (doc/IMPLEMENTATION.md §3).
/// </summary>
public abstract partial class PageViewModel : ViewModelBase {
    private readonly double _baseHeight;
    private CachedThumbnail? _current;
    private CancellationTokenSource? _pending;
    private int _pendingTier;
    private bool _isRealized;

    protected PageViewModel(MainViewModel owner, SourceDocument document, int pageIndex, double baseHeight) {
        Owner = owner;
        Document = document;
        PageIndex = pageIndex;
        _baseHeight = baseHeight;
    }

    public MainViewModel Owner { get; }

    public SourceDocument Document { get; }

    public int PageIndex { get; }

    public PageSize Size => Document.PageSizes[PageIndex];

    public abstract string NumberText { get; }

    public virtual bool IsUsed => false;

    public virtual int Rotation => 0;

    /// <summary>The row this page belongs to (for selection rules).</summary>
    public abstract object Row { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial Bitmap? Thumbnail { get; set; }

    [ObservableProperty]
    public partial bool HasRenderError { get; set; }

    private bool _isSideways => Rotation is 90 or 270;

    public double ThumbHeight => _baseHeight * Owner.Zoom;

    public double ThumbWidth => ThumbHeight * (_isSideways ? Size.Height / Size.Width : Size.Width / Size.Height);

    /// <summary>Size of the unrotated image; the view rotates it with a layout transform.</summary>
    public double ImageWidth => _isSideways ? ThumbHeight : ThumbWidth;

    public double ImageHeight => _isSideways ? ThumbWidth : ThumbHeight;

    public string PageLabel => $"{Document.ShortName} ({PageIndex + 1})";

    internal void OnZoomChanged() {
        OnPropertyChanged(nameof(ThumbHeight));
        OnPropertyChanged(nameof(ThumbWidth));
        OnPropertyChanged(nameof(ImageWidth));
        OnPropertyChanged(nameof(ImageHeight));
    }

    protected void OnRotationChanged() {
        OnPropertyChanged(nameof(Rotation));
        OnZoomChanged();
        RefreshThumbnail();
    }

    internal void Realize() {
        if (_isRealized) {
            return;
        }

        _isRealized = true;
        Owner.RealizedPages.Add(this);
        RefreshThumbnail();
    }

    internal void Unrealize() {
        if (!_isRealized) {
            return;
        }

        _isRealized = false;
        Owner.RealizedPages.Remove(this);
        _pending?.Cancel();
        _pending = null;
        if (_current is not null) {
            Owner.Thumbnails.Release(_current);
            _current = null;
        }

        Thumbnail = null;
    }

    /// <summary>Makes sure the shown bitmap has enough pixels for the current size (bigger bitmaps are kept when zooming out).</summary>
    internal void RefreshThumbnail() {
        if (!_isRealized) {
            return;
        }

        int tier = ThumbnailTier.Select(Math.Max(ThumbWidth, ThumbHeight), 1.0, Owner.RenderScaling);
        if (_current is not null && _current.Tier >= tier) {
            return;
        }

        if (_current is null) {
            CachedThumbnail? best = Owner.Thumbnails.AcquireBest(Document.Id, PageIndex, tier);
            if (best is not null) {
                SetCurrent(best);
                if (best.Tier >= tier) {
                    return;
                }
            }
        }

        if (_pending is not null && _pendingTier == tier) {
            return;
        }

        _pending?.Cancel();
        _pending = new CancellationTokenSource();
        _pendingTier = tier;
        _ = LoadAsync(tier, _pending.Token);
    }

    private async Task LoadAsync(int tier, CancellationToken cancellationToken) {
        try {
            CachedThumbnail? loaded = await Owner.Thumbnails.AcquireAsync(Document, PageIndex, tier, RenderPriority.Visible, cancellationToken);
            if (loaded is null) {
                return;
            }

            if (cancellationToken.IsCancellationRequested || !_isRealized) {
                Owner.Thumbnails.Release(loaded);
                return;
            }

            _pending = null;
            SetCurrent(loaded);
        } catch (OperationCanceledException) {
        } catch (PdfLoadException) {
            HasRenderError = true;
        }
    }

    private void SetCurrent(CachedThumbnail thumbnail) {
        CachedThumbnail? old = _current;
        _current = thumbnail;
        Thumbnail = thumbnail.Bitmap;
        HasRenderError = false;
        if (old is not null) {
            Owner.Thumbnails.Release(old);
        }
    }
}

/// <summary>A page in the output row.</summary>
public sealed partial class OutputPageViewModel : PageViewModel {
    public const double BaseHeight = 147;

    private OutputPage _entry;
    private int _position;

    public OutputPageViewModel(MainViewModel owner, SourceDocument document, OutputPage entry)
        : base(owner, document, entry.Page.PageIndex, BaseHeight) {
        _entry = entry;
    }

    public Guid Id => _entry.Id;

    public OutputPage Entry => _entry;

    public override int Rotation => _entry.Page.Rotation;

    public override object Row => Owner;

    public int Position => _position;

    public override string NumberText => _position.ToString(System.Globalization.CultureInfo.CurrentCulture);

    public string OriginName => Document.ShortName;

    public string OriginPage => $"({PageIndex + 1})";

    public string OriginTooltip => $"{Document.FullDisplayPath}, page {PageIndex + 1}";

    internal void Update(OutputPage entry, int position) {
        bool rotated = entry.Page.Rotation != _entry.Page.Rotation;
        _entry = entry;
        if (_position != position) {
            _position = position;
            OnPropertyChanged(nameof(Position));
            OnPropertyChanged(nameof(NumberText));
        }

        if (rotated) {
            OnRotationChanged();
        }
    }
}

/// <summary>A page in a source card.</summary>
public sealed partial class SourcePageViewModel : PageViewModel {
    public const double BaseHeight = 116;

    private bool _isUsed;

    public SourcePageViewModel(SourceCardViewModel card, SourceDocument document, int pageIndex)
        : base(card.Owner, document, pageIndex, BaseHeight) {
        Card = card;
    }

    public SourceCardViewModel Card { get; }

    public override object Row => Card;

    public override string NumberText => (PageIndex + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);

    public override bool IsUsed => _isUsed;

    internal void SetUsed(bool used) {
        if (_isUsed != used) {
            _isUsed = used;
            OnPropertyChanged(nameof(IsUsed));
        }
    }
}

/// <summary>The dashed "Drop pages here" tile, always the last item of the output row.</summary>
public sealed class DropTileViewModel : ViewModelBase {
    public DropTileViewModel(MainViewModel owner) {
        Owner = owner;
    }

    public MainViewModel Owner { get; }

    public double ThumbHeight => OutputPageViewModel.BaseHeight * Owner.Zoom;

    public double ThumbWidth => ThumbHeight / Math.Sqrt(2);

    /// <summary>True while a drag would drop at the end of the output; the tile lights up instead of the insertion bar.</summary>
    public bool IsDropTarget {
        get;
        set => SetProperty(ref field, value);
    }

    internal void OnZoomChanged() {
        OnPropertyChanged(nameof(ThumbHeight));
        OnPropertyChanged(nameof(ThumbWidth));
    }
}
