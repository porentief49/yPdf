# Thumbnail Rendering & Caching

Part of [yPdf Design & Architecture](README.md). Covers how PDF pages are rendered and cached for [ui-design.md](ui-design.md#zoom) and [visual-language.md](visual-language.md).

---

## Goals

- The UI thread never waits for rendering.
- Thumbnails stay sharp at every zoom level (50–200 %) and display scaling.
- Opening a 300-page PDF shows the first thumbnails in under 1 s.
- Memory stays bounded, no matter how many pages are loaded.

---

## Rendering pipeline

- **Library:** PDFium, called directly via P/Invoke (`YPdf.Core/Impl/Pdfium`). It renders into a pinned BGRA buffer with `FPDF_RenderPageBitmap` (annotations included), no SkiaSharp involved.
- **Single render worker:** PDFium is not thread-safe, so all rendering runs on a single background worker (`PdfiumWorker`) that processes a priority queue and keeps up to 32 open documents (LRU closed). Nothing is ever rendered on the UI thread.
- **Priority:** loading (measuring pages) first, then thumbnails of realized pages (on screen plus the virtualizing panel's small buffer). No separate prefetch is needed because rendering is fast enough that pages appear while scrolling.
- **Cancellation:** every request carries a `CancellationToken`. When a page's container is recycled before its turn, its request is cancelled and skipped when it reaches the front of the queue. A render that has already started runs to completion and its result is cached.
- **Placeholders & errors:** the loader reads every page size when a PDF is opened, so a thumbnail always has its final size from the start (`Paper`-coloured rectangle until ready, preventing layout jumps). If a page fails to render, it shows the placeholder with a warning icon and a tooltip with the reason (not retried automatically).

---

## Resolution, zooming & cache

- **Fixed 512 px render size:** every thumbnail is rendered once at **512 px** on its longest edge (`ThumbnailCache.ThumbnailSize`), and drawn scaled down with `BitmapInterpolationMode.HighQuality`. That covers 50–200 % zoom and standard DPI scalings without upscaling, while letting sources and output share the exact same bitmap.
- **Zero-cost zoom:** zooming only scales the already-cached 512 px bitmap; it never triggers a re-render.
- **Cache key & budget:** keyed by `(source document id, page index)`, with a ~256 MB LRU budget (~350 A4 bitmaps at 362 × 512 / ~740 KB each). Bitmaps currently in use are never evicted. Removing a source does not immediately drop its entries because its pages may still be in the output or return via undo.
- **Zero re-render operations:**
  - **Rotation:** render transform on the drawn bitmap; longest edge stays the same.
  - **Theme:** bitmaps are rendered unchanged; dark mode draws them at ~95 % brightness (0.95 opacity over black).
  - **Page numbers:** drawn as an overlay inside the container *below* dark-theme dimming, so the `Paper` backing box always matches the dimmed page.
  - **Reordering & duplicating:** reuses the same cache entries.

---

## Code mapping

| Part | Project | Responsibility |
|------|---------|----------------|
| `IThumbnailRenderer` | `YPdf.Core/Services` | `RenderAsync(document, pageIndex, longestEdge, priority, CancellationToken)` → `PageImage` (BGRA pixel buffer, width, height) |
| `PdfiumWorker` | `YPdf.Core/Impl/Pdfium` | Single PDFium thread: priority queue, cancellation, open-document LRU |
| `PdfiumThumbnailRenderer` | `YPdf.Core/Impl` | Renders a page into a pinned BGRA buffer |
| `ThumbnailCache` | `YPdf.App/Services` | Converts `PageImage` to Avalonia bitmaps (512 px), 256 MB LRU, deduplicates in-flight renders |
| `PageViewModel` | `YPdf.App/ViewModels` | Requests bitmap on container realization, releases on recycle |

---

## Verified performance & pitfalls

- **Measured:** a generated 300-page PDF (290 KB) loads and shows its first 8 visible thumbnails in **~180 ms** (target: < 1 s), with only the 13 visible pages realized.
- **PDFium thread safety:** only ever call PDFium from `PdfiumWorker`.
- **SkiaSharp version clash:** PDFtoImage 5+/6 requires SkiaSharp 4 while Avalonia 12 uses SkiaSharp 3; they cannot be mixed, which is why PDFium is called directly.
- **Native binary:** `pdfium.dll` comes from `bblanchon.PDFium.Win32` (`runtimes/win-x64/native`) and is resolved via `DllImport("pdfium")`.
