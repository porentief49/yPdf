using System.Runtime.InteropServices;
using YPdf.Core.Model;
using YPdf.Core.Services;

namespace YPdf.Core.Impl.Pdfium;

/// <summary>
/// The single thread that talks to PDFium. Work items run one at a time in priority order (lower first, then FIFO).
/// Opened documents stay open on this thread, so a large PDF is parsed once and not for every page.
/// </summary>
internal sealed class PdfiumWorker {
    public const int PriorityLoad = 0;

    private const int _maxOpenDocuments = 32;

    private static readonly Lazy<PdfiumWorker> _shared = new(() => new PdfiumWorker());

    private readonly object _lock = new();
    private readonly PriorityQueue<Action, (int Priority, long Sequence)> _queue = new();
    private readonly Dictionary<Guid, OpenDocument> _open = new();
    private long _sequence;

    private PdfiumWorker() {
        Thread thread = new(Run) { IsBackground = true, Name = "PDFium worker" };
        thread.Start();
    }

    public static PdfiumWorker Shared => _shared.Value;

    public Task<T> InvokeAsync<T>(int priority, Func<PdfiumWorker, T> work, CancellationToken cancellationToken) {
        TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (cancellationToken.IsCancellationRequested) {
            completion.SetCanceled(cancellationToken);
            return completion.Task;
        }

        CancellationTokenRegistration registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        void RunItem() {
            registration.Dispose();
            if (completion.Task.IsCompleted) {
                return;
            }

            try {
                completion.TrySetResult(work(this));
            } catch (Exception exception) {
                completion.TrySetException(exception);
            }
        }

        lock (_lock) {
            _queue.Enqueue(RunItem, (priority, _sequence++));
            Monitor.Pulse(_lock);
        }

        return completion.Task;
    }

    /// <summary>Opens a document (or returns it if already open). Only call from work items.</summary>
    public IntPtr GetDocument(Guid id, byte[] content, string? password) {
        if (_open.TryGetValue(id, out OpenDocument? open)) {
            open.LastUsed = Environment.TickCount64;
            return open.Handle;
        }

        GCHandle pin = GCHandle.Alloc(content, GCHandleType.Pinned);
        IntPtr handle = PdfiumNative.LoadMemDocument64(pin.AddrOfPinnedObject(), (nuint)content.Length, password);
        if (handle == IntPtr.Zero) {
            uint error = PdfiumNative.GetLastError();
            pin.Free();
            throw error switch {
                PdfiumNative.ErrPassword => new PdfPasswordRequiredException(password is not null),
                PdfiumNative.ErrSecurity => new PdfLoadException("The PDF uses an unsupported security scheme."),
                PdfiumNative.ErrFormat => new PdfLoadException("The file is not a PDF or it is damaged."),
                _ => new PdfLoadException($"The PDF could not be opened (PDFium error {error})."),
            };
        }

        if (_open.Count >= _maxOpenDocuments) {
            Guid oldest = _open.MinBy(pair => pair.Value.LastUsed).Key;
            Close(oldest);
        }

        _open[id] = new OpenDocument(handle, pin) { LastUsed = Environment.TickCount64 };
        return handle;
    }

    public IReadOnlyList<PageSize> GetPageSizes(IntPtr document) {
        int count = PdfiumNative.GetPageCount(document);
        List<PageSize> sizes = new(count);
        for (int i = 0; i < count; i++) {
            if (PdfiumNative.GetPageSizeByIndexF(document, i, out PdfiumNative.SizeF size) == 0) {
                throw new PdfLoadException($"Page {i + 1} could not be read.");
            }

            sizes.Add(new PageSize(size.Width, size.Height));
        }

        return sizes;
    }

    public PageImage RenderPage(IntPtr document, int pageIndex, int longestEdge) {
        IntPtr page = PdfiumNative.LoadPage(document, pageIndex);
        if (page == IntPtr.Zero) {
            throw new PdfLoadException($"Page {pageIndex + 1} could not be read.");
        }

        try {
            double width = PdfiumNative.GetPageWidthF(page);
            double height = PdfiumNative.GetPageHeightF(page);
            double scale = longestEdge / Math.Max(1.0, Math.Max(width, height));
            int pixelWidth = Math.Max(1, (int)Math.Round(width * scale));
            int pixelHeight = Math.Max(1, (int)Math.Round(height * scale));
            byte[] pixels = new byte[pixelWidth * pixelHeight * 4];
            GCHandle pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try {
                IntPtr bitmap = PdfiumNative.BitmapCreateEx(pixelWidth, pixelHeight, PdfiumNative.BitmapBgra,
                    pin.AddrOfPinnedObject(), pixelWidth * 4);
                if (bitmap == IntPtr.Zero) {
                    throw new PdfLoadException("Out of memory while rendering a page.");
                }

                try {
                    PdfiumNative.BitmapFillRect(bitmap, 0, 0, pixelWidth, pixelHeight, 0xFFFFFFFF);
                    PdfiumNative.RenderPageBitmap(bitmap, page, 0, 0, pixelWidth, pixelHeight, 0, PdfiumNative.RenderAnnotations);
                } finally {
                    PdfiumNative.BitmapDestroy(bitmap);
                }
            } finally {
                pin.Free();
            }

            return new PageImage(pixelWidth, pixelHeight, pixels);
        } finally {
            PdfiumNative.ClosePage(page);
        }
    }

    public void Compose(IReadOnlyList<OutputPage> pages, Func<Guid, SourceDocument> resolve, string targetPath,
        IProgress<double>? progress, CancellationToken cancellationToken) {
        if (pages.Count == 0) {
            throw new InvalidOperationException("There are no pages to save.");
        }

        string fullTarget = Path.GetFullPath(targetPath);
        string folder = Path.GetDirectoryName(fullTarget)!;
        string temporary = Path.Combine(folder, $"~yPdf-{Guid.NewGuid():N}.tmp");
        IntPtr output = PdfiumNative.CreateNewDocument();
        if (output == IntPtr.Zero) {
            throw new PdfLoadException("The output PDF could not be created.");
        }

        try {
            for (int i = 0; i < pages.Count; i++) {
                cancellationToken.ThrowIfCancellationRequested();
                OutputPage entry = pages[i];
                PageRef page = entry.Page;
                SourceDocument document = resolve(page.SourceId);
                IntPtr source = GetDocument(document.Id, document.Content, document.Password);
                if (PdfiumNative.ImportPages(output, source, (page.PageIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), i) == 0) {
                    throw new PdfLoadException($"Page {page.PageIndex + 1} of {document.DisplayName} could not be copied.");
                }

                if (page.Rotation != 0 || entry.Markups.Length > 0) {
                    IntPtr destPage = PdfiumNative.LoadPage(output, i);
                    if (destPage != IntPtr.Zero) {
                        try {
                            int current = PdfiumNative.GetPageRotation(destPage);
                            if (entry.Markups.Length > 0) {
                                PdfiumAnnotationWriter.WriteAnnotations(output, destPage, entry.Markups, current);
                            }

                            if (page.Rotation != 0) {
                                PdfiumNative.SetPageRotation(destPage, (current + (page.Rotation / 90)) & 3);
                            }
                        } finally {
                            PdfiumNative.ClosePage(destPage);
                        }
                    }
                }

                progress?.Report((i + 1) / (double)(pages.Count + 1));
            }

            using (FileStream stream = File.Create(temporary)) {
                PdfiumNative.WriteBlockCallback write = (_, data, size) => {
                    byte[] block = new byte[size];
                    Marshal.Copy(data, block, 0, (int)size);
                    stream.Write(block);
                    return 1;
                };
                PdfiumNative.FileWrite fileWrite = new() { Version = 1, WriteBlock = Marshal.GetFunctionPointerForDelegate(write) };
                int saved = PdfiumNative.SaveAsCopy(output, ref fileWrite, PdfiumNative.SaveNoIncremental);
                GC.KeepAlive(write);
                if (saved == 0) {
                    throw new IOException("PDFium could not write the output PDF.");
                }
            }

            File.Move(temporary, fullTarget, overwrite: true);
            progress?.Report(1.0);
        } finally {
            PdfiumNative.CloseDocument(output);
            if (File.Exists(temporary)) {
                File.Delete(temporary);
            }
        }
    }

    public void Close(Guid id) {
        if (_open.Remove(id, out OpenDocument? open)) {
            PdfiumNative.CloseDocument(open.Handle);
            open.Pin.Free();
        }
    }

    private void Run() {
        PdfiumNative.InitLibrary();
        while (true) {
            Action item;
            lock (_lock) {
                while (_queue.Count == 0) {
                    Monitor.Wait(_lock);
                }

                item = _queue.Dequeue();
            }

            item();
        }
    }

    private sealed class OpenDocument {
        public OpenDocument(IntPtr handle, GCHandle pin) {
            Handle = handle;
            Pin = pin;
        }

        public IntPtr Handle { get; }

        public GCHandle Pin { get; }

        public long LastUsed { get; set; }
    }
}
