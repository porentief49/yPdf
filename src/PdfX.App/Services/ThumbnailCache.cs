using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using PdfX.Core.Model;
using PdfX.Core.Services;

namespace PdfX.App.Services;

/// <summary>
/// Rendered thumbnails, keyed by (document, page, tier), shared by the output and the sources (doc/IMPLEMENTATION.md §3.5).
/// Bitmaps in use are never evicted; unused ones are evicted least recently used first once the budget is exceeded.
/// Only used from the UI thread.
/// </summary>
public sealed class ThumbnailCache {
    private const long _budgetBytes = 256L * 1024 * 1024;

    private readonly IThumbnailRenderer _renderer;
    private readonly Dictionary<Key, Entry> _entries = new();
    private readonly Dictionary<Key, InFlight> _inFlight = new();
    private readonly LinkedList<Key> _lru = new();
    private long _totalBytes;

    public ThumbnailCache(IThumbnailRenderer renderer) {
        _renderer = renderer;
    }

    /// <summary>Returns the cached bitmap for exactly this tier, or the nearest cached tier (larger preferred), and marks it in use.</summary>
    public CachedThumbnail? AcquireBest(Guid documentId, int pageIndex, int tier) {
        Entry? best = null;
        foreach (int candidate in ThumbnailTier.Tiers.OrderBy(t => t == tier ? 0 : t > tier ? 1 : 2).ThenBy(t => Math.Abs(t - tier))) {
            if (_entries.TryGetValue(new Key(documentId, pageIndex, candidate), out Entry? entry)) {
                best = entry;
                break;
            }
        }

        return best is null ? null : Acquire(best);
    }

    /// <summary>Renders (or reuses a running render of) the exact tier and marks the result in use.</summary>
    public async Task<CachedThumbnail?> AcquireAsync(SourceDocument document, int pageIndex, int tier, RenderPriority priority,
        CancellationToken cancellationToken) {
        Key key = new(document.Id, pageIndex, tier);
        if (_entries.TryGetValue(key, out Entry? existing)) {
            return Acquire(existing);
        }

        if (!_inFlight.TryGetValue(key, out InFlight? flight)) {
            flight = new InFlight();
            flight.Task = RenderAsync(key, document, priority, flight.Cancellation.Token);
            _inFlight[key] = flight;
        }

        flight.Requesters++;
        try {
            Entry? entry = await flight.Task.WaitAsync(cancellationToken);
            return entry is null ? null : Acquire(entry);
        } finally {
            flight.Requesters--;
            if (flight.Requesters == 0 && !flight.Task.IsCompleted) {
                flight.Cancellation.Cancel();
            }
        }
    }

    public void Release(CachedThumbnail thumbnail) {
        if (thumbnail.IsReleased) {
            return;
        }

        thumbnail.IsReleased = true;
        thumbnail.Entry.Users--;
        Trim();
    }

    private async Task<Entry?> RenderAsync(Key key, SourceDocument document, RenderPriority priority, CancellationToken cancellationToken) {
        try {
            PageImage image = await _renderer.RenderAsync(document, key.PageIndex, key.Tier, priority, cancellationToken);
            Bitmap bitmap = ToBitmap(image);
            Entry entry = new(key, bitmap, image.ByteSize);
            _entries[key] = entry;
            entry.Node = _lru.AddFirst(key);
            _totalBytes += entry.Bytes;
            Trim();
            return entry;
        } catch (OperationCanceledException) {
            return null;
        } finally {
            _inFlight.Remove(key);
        }
    }

    private CachedThumbnail Acquire(Entry entry) {
        entry.Users++;
        if (entry.Node is not null) {
            _lru.Remove(entry.Node);
            _lru.AddFirst(entry.Node);
        }

        return new CachedThumbnail(entry);
    }

    private void Trim() {
        LinkedListNode<Key>? node = _lru.Last;
        while (_totalBytes > _budgetBytes && node is not null) {
            LinkedListNode<Key>? previous = node.Previous;
            Entry entry = _entries[node.Value];
            if (entry.Users == 0) {
                _lru.Remove(node);
                _entries.Remove(node.Value);
                _totalBytes -= entry.Bytes;
                entry.Bitmap.Dispose();
            }

            node = previous;
        }
    }

    private static Bitmap ToBitmap(PageImage image) {
        GCHandle pin = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
        try {
            return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, pin.AddrOfPinnedObject(),
                new PixelSize(image.Width, image.Height), new Vector(96, 96), image.Stride);
        } finally {
            pin.Free();
        }
    }

    internal readonly record struct Key(Guid DocumentId, int PageIndex, int Tier);

    internal sealed class Entry {
        public Entry(Key key, Bitmap bitmap, long bytes) {
            Tier = key.Tier;
            Bitmap = bitmap;
            Bytes = bytes;
        }

        public int Tier { get; }

        public Bitmap Bitmap { get; }

        public long Bytes { get; }

        public int Users { get; set; }

        public LinkedListNode<Key>? Node { get; set; }
    }

    private sealed class InFlight {
        public CancellationTokenSource Cancellation { get; } = new();

        public Task<Entry?> Task { get; set; } = null!;

        public int Requesters { get; set; }
    }
}

/// <summary>A cached bitmap that is in use until it is released.</summary>
public sealed class CachedThumbnail {
    internal CachedThumbnail(ThumbnailCache.Entry entry) {
        Entry = entry;
    }

    public Bitmap Bitmap => Entry.Bitmap;

    public int Tier => Entry.Tier;

    internal ThumbnailCache.Entry Entry { get; }

    internal bool IsReleased { get; set; }
}
