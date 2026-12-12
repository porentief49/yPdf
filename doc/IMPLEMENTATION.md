# pdf-x: Implementation strategy

How pdf-x is built: the technical approach for each part of the app, with the reasons behind it.

Status: **Draft v0.1** (2026-12-12). No code exists yet.

| Document | Contents |
|----------|----------|
| [DESIGN.md](DESIGN.md) | What the app looks like and how it behaves |
| **IMPLEMENTATION.md** (this file) | How it is built |
| [PLAN.md](PLAN.md) | Goals, milestones, setup. **Being phased out:** its content moves here and into DESIGN.md, one topic at a time |

> **For AI assistants:** for any topic covered here, this file wins over PLAN.md. When a decision changes,
> update this file in the same change. When moving a topic out of PLAN.md, replace it there with a link.

---

## 1. Thumbnail rendering

Covers milestone M2 (*Async, cached thumbnail rendering; zoom*). The visible behaviour is in
[DESIGN.md](DESIGN.md) §2.5 (zoom) and §3.1 (dark theme).

### 1.1 Goals

- The UI thread never waits for rendering.
- Thumbnails are always sharp at the current zoom level and display scaling, except for a fraction of a second
  right after zooming in.
- Opening a 300-page PDF shows the first thumbnails in under 1 s.
- Memory stays bounded, no matter how many pages are loaded.

### 1.2 Rendering a page

- **Library:** PDFtoImage, which wraps PDFium and produces SkiaSharp bitmaps.
- **One render worker.** PDFium is not thread-safe, so all rendering runs on a single background worker that
  processes a priority queue. Nothing is ever rendered on the UI thread.
- **Priority:**
  1. Pages that are visible now.
  2. Pages just outside the viewport (one screen width to the left and right of each strip, one card above and
     below the sources viewport), so they are ready when the user scrolls.
- **Cancellation.** Every request carries a `CancellationToken`. When a page scrolls far out of view before its turn,
  its request is cancelled and removed from the queue. A render that has already started runs to completion
  and its result is cached.
- **Placeholder.** The loader reads every page size when a PDF is opened, so a thumbnail always has its final size
  from the start. Until its bitmap is ready it shows a `Paper`-coloured rectangle, so the layout never jumps.
- **Errors.** If a page fails to render, it shows the placeholder with a warning icon and a tooltip with the reason.
  It is not retried automatically.

### 1.3 Resolution

A bitmap is rendered to match the **real screen pixels**, not the layout size:

```
needed pixels = longest edge of the thumbnail (layout px) × zoom × display scaling
```

Display scaling is the Windows scaling of the monitor the window is on (Avalonia `RenderScaling`, e.g. 1.5 for 150 %).
The longest edge is used so landscape and rotated pages are handled the same way as portrait pages.

**Size tiers.** Bitmaps are not rendered at arbitrary sizes. The longest edge is always one of
**128, 256, 512 or 1024 px**: the smallest tier that is at least the needed size. Examples for the 100 % zoom
sizes from DESIGN.md §3.3 (source thumbnails 116 px high, output thumbnails 147 px high):

| Zoom | Display scaling | Source: needed → tier | Output: needed → tier |
|------|-----------------|-----------------------|-----------------------|
| 100 % | 100 % | 116 → 128 | 147 → 256 |
| 100 % | 150 % | 174 → 256 | 221 → 256 |
| 200 % | 150 % | 348 → 512 | 441 → 512 |
| 200 % | 200 % | 464 → 512 | 588 → 1024 |

Tiers keep the number of renders low: most zoom changes stay inside a tier and need no re-render at all.

### 1.4 Zooming

| Situation | What happens | Re-render? |
|-----------|--------------|------------|
| Zoom out | The existing bitmap is drawn smaller with high-quality filtering. Stays sharp. | No |
| Zoom in, needed size still within the current tier | The bitmap already has enough pixels. | No |
| Zoom in past the tier | **Instantly:** the current bitmap is drawn larger, so zooming feels immediate; it is slightly soft. **After the wheel stops (~150 ms):** visible pages are re-rendered at the next tier and swapped in. | Yes, visible pages only |
| Window moved to a monitor with different scaling | Same as zooming: the needed size changes, tiers are re-evaluated. | Only if the tier changes |

- The old bitmap stays on screen until the new one is ready, so there is no flicker and no empty frame.
- A simple page renders at 512 px in a few milliseconds, a complex one (large images, many vectors) in tens of
  milliseconds, so the soft phase is short.
- Pages that are off-screen are not re-rendered on zoom. They get the new tier when they scroll into view.

### 1.5 Cache

- **Key:** `(source document id, page index, tier)`. The output shows pages of the source documents, so output
  thumbnails and source thumbnails share one cache. A page that is in the output is usually rendered only once,
  or once per tier.
- **Lookup:** when the exact tier is missing, the nearest cached tier of the same page is shown at once (scaled),
  and the exact tier is requested.
- **Budget:** about 256 MB, evicting the least recently used bitmaps first. Approximate sizes (4 bytes per
  pixel, A4 portrait):

  | Tier | Bitmap | Memory | Bitmaps per 256 MB |
  |------|--------|--------|--------------------|
  | 128 | 91 × 128 | ~45 KB | ~5 800 |
  | 256 | 181 × 256 | ~185 KB | ~1 400 |
  | 512 | 362 × 512 | ~740 KB | ~350 |
  | 1024 | 724 × 1024 | ~3 MB | ~90 |

- Removing a source drops all its cache entries.

### 1.6 Things that do not cause a re-render

- **Rotation.** Rotating an output page rotates the bitmap when it is drawn (a render transform). The longest edge
  stays the same, so the tier does not change.
- **Theme.** Bitmaps are rendered unchanged. In the dark theme they are drawn at ~95 % brightness (DESIGN.md, D2),
  for example with 0.95 opacity over a black backing, so the cache does not depend on the theme.
- **Reordering, duplicating, moving pages** between output positions: the same cache entries are reused.

### 1.7 Where the code lives

Planned structure, following the rule that only `PdfX.Core/Impl` knows the PDF libraries:

| Part | Project | Responsibility |
|------|---------|----------------|
| `IThumbnailRenderer` | `PdfX.Core/Services` | `RenderAsync(documentId, pageIndex, tier, CancellationToken)` → `PageImage` (BGRA pixel buffer, width, height). No UI or library types in the signature |
| `PdfiumThumbnailRenderer` | `PdfX.Core/Impl` | The single render worker, priority queue and cancellation. Calls PDFtoImage |
| `ThumbnailTier` | `PdfX.Core` | Tier calculation from layout size, zoom and display scaling. Pure functions, unit-tested |
| `ThumbnailCache` | `PdfX.App` | Turns `PageImage` into Avalonia bitmaps, LRU with the memory budget, nearest-tier lookup |
| Page thumbnail view model | `PdfX.App/ViewModels` | Requests its bitmap when it becomes visible, cancels when it leaves, re-requests on tier change |

### 1.8 To verify in M2

- **Does PDFtoImage parse the whole document on every call?** If yes, rendering many pages of a large PDF is
  slow. Then keep one open PDFium document per source on the render worker (directly or through a thin wrapper).
- **Time to first thumbnails** for a 300-page PDF (goal: under 1 s). If it is too slow, render the 128 tier first
  for the visible pages and then the needed tier.
- **Render times per tier** on real-world PDFs, to confirm the ~150 ms debounce and the tier sizes.

### 1.9 Known pitfalls

- **PDFtoImage renders on the calling thread.** Only ever call it from the render worker, never from the UI thread.
- **SkiaSharp version clash.** Both Avalonia and PDFtoImage depend on SkiaSharp. If the build warns about version
  conflicts (NU1605/NU1608) or rendering crashes at runtime, pin one SkiaSharp version explicitly in `PdfX.App`
  (`dotnet add src/PdfX.App package SkiaSharp --version <the one Avalonia uses>`). If that is not enough, move the
  thumbnail renderer into its own project.
