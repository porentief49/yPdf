# pdf-x: Implementation

How pdf-x is built: technology, architecture, the strategy for each technical topic, and code conventions.

Status: **Draft v0.1** (2026-12-12). No code exists yet.

| Document | Contents |
|----------|----------|
| [DESIGN.md](DESIGN.md) | What: product scope, UI, interaction |
| **IMPLEMENTATION.md** (this file) | How it is built: technology, architecture, strategies, code conventions |
| [PLAN.md](PLAN.md) | How the work is done: working rules, phases, setup |

When a technical decision changes, update this file in the same change.

---

## 1. Technology

C# / .NET with Avalonia UI. Windows first, but no Windows-only APIs, so macOS and Linux stay possible.

| Concern | Choice | Why |
|---|---|---|
| Runtime | **.NET 10** (LTS) | Current LTS |
| UI | **Avalonia UI** (latest stable) | Cross-platform XAML |
| MVVM | **CommunityToolkit.Mvvm** | Source-generated observable properties and commands, little boilerplate |
| PDF structure (read, import pages, write) | **PDFsharp** (MIT) | Mature, managed; imports pages between documents and handles rotation |
| Page rendering (thumbnails) | **PDFtoImage** (MIT, wraps PDFium via SkiaSharp) | Fast, accurate rendering; Skia bitmaps fit Avalonia, which also renders with Skia |
| Icons | **Fluent System Icons** (MIT) | Matches the thin line style in DESIGN.md §3.4 |
| Tests | **xUnit** (+ Avalonia.Headless for UI later) | Standard |

- **Licences:** only permissive libraries (MIT, Apache, BSD). No iText or other AGPL code.
- **Fallback for PDFsharp (to verify during implementation):** PDFsharp occasionally fails on unusual or damaged PDFs. If that
  happens with real-world files, fall back to **PdfPig** (read) or **QPDF** (merge/split CLI, very robust) behind
  the same `IPdfComposer` interface.

---

## 2. Architecture

```
src/
├── PdfX.slnx             # .NET 10 creates the new XML solution format by default
├── PdfX.Core/            # No UI dependencies; unit-testable
│   ├── Model/
│   │   ├── SourceDocument.cs     # Id, path, page count, page sizes, password state
│   │   ├── PageRef.cs            # (SourceDocumentId, PageIndex, Rotation)
│   │   └── OutputDocument.cs     # Ordered list of PageRef + undo/redo stack
│   ├── Services/
│   │   ├── IPdfLoader.cs         # Open/validate a PDF, read page count/sizes
│   │   ├── IPdfComposer.cs       # Write OutputDocument → new PDF file
│   │   └── IThumbnailRenderer.cs # Render page → pixel buffer (async), see §3
│   └── Impl/                     # PDFsharp / PDFtoImage implementations
├── PdfX.App/             # Avalonia app
│   ├── Views/            # MainWindow, OutputStrip, SourceCard, PageThumbnail
│   ├── ViewModels/       # MainViewModel, OutputViewModel, SourceDocumentViewModel, PageViewModel
│   ├── Behaviors/        # Drag & drop helpers, insertion marker
│   └── Assets/
└── PdfX.Tests/           # Core tests: compose, reorder, rotate, round-trip
```

### Key points
- **The output is a list of references, not a PDF.** Editing only changes the `PageRef` list, which makes it
  instant and makes undo/redo trivial. The real PDF is built only on *Save*.
- **`PdfX.Core` has no UI dependencies.** PDF library types (`PdfDocument`, `SKBitmap`, …) stay in
  `PdfX.Core/Impl`; they never appear in `Model`, `Services` signatures or view models.
- **Never block the UI thread.** File I/O and rendering are async.
- **Source files are never changed.** Saving to the path of a loaded source writes to a temp file first and then
  replaces it.
- **Drag & drop** uses Avalonia's drag & drop API for external files, internal page moves (custom data format for
  `PageRef[]`) and reordering source cards.
- **Theming** uses `ThemeDictionaries` with the colour tokens from DESIGN.md §3.1, so the OS theme switch needs no code.

---

## 3. Thumbnail rendering

The visible behaviour is in
[DESIGN.md](DESIGN.md) §2.5 (zoom) and §3.1 (dark theme).

### 3.1 Goals

- The UI thread never waits for rendering.
- Thumbnails are always sharp at the current zoom level and display scaling, except for a fraction of a second
  right after zooming in.
- Opening a 300-page PDF shows the first thumbnails in under 1 s.
- Memory stays bounded, no matter how many pages are loaded.

### 3.2 Rendering a page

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

### 3.3 Resolution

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

### 3.4 Zooming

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

### 3.5 Cache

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

### 3.6 Things that do not cause a re-render

- **Rotation.** Rotating an output page rotates the bitmap when it is drawn (a render transform). The longest edge
  stays the same, so the tier does not change.
- **Theme.** Bitmaps are rendered unchanged. In the dark theme they are drawn at ~95 % brightness (DESIGN.md, D2),
  for example with 0.95 opacity over a black backing, so the cache does not depend on the theme.
- **Reordering, duplicating, moving pages** between output positions: the same cache entries are reused.

### 3.7 Where the code lives

Planned structure (see §2), following the rule that only `PdfX.Core/Impl` knows the PDF libraries:

| Part | Project | Responsibility |
|------|---------|----------------|
| `IThumbnailRenderer` | `PdfX.Core/Services` | `RenderAsync(documentId, pageIndex, tier, CancellationToken)` → `PageImage` (BGRA pixel buffer, width, height). No UI or library types in the signature |
| `PdfiumThumbnailRenderer` | `PdfX.Core/Impl` | The single render worker, priority queue and cancellation. Calls PDFtoImage |
| `ThumbnailTier` | `PdfX.Core` | Tier calculation from layout size, zoom and display scaling. Pure functions, unit-tested |
| `ThumbnailCache` | `PdfX.App` | Turns `PageImage` into Avalonia bitmaps, LRU with the memory budget, nearest-tier lookup |
| Page thumbnail view model | `PdfX.App/ViewModels` | Requests its bitmap when it becomes visible, cancels when it leaves, re-requests on tier change |

### 3.8 To verify during implementation

- **Does PDFtoImage parse the whole document on every call?** If yes, rendering many pages of a large PDF is
  slow. Then keep one open PDFium document per source on the render worker (directly or through a thin wrapper).
- **Time to first thumbnails** for a 300-page PDF (goal: under 1 s). If it is too slow, render the 128 tier first
  for the visible pages and then the needed tier.
- **Render times per tier** on real-world PDFs, to confirm the ~150 ms debounce and the tier sizes.

### 3.9 Known pitfalls

- **PDFtoImage renders on the calling thread.** Only ever call it from the render worker, never from the UI thread.
- **SkiaSharp version clash.** Both Avalonia and PDFtoImage depend on SkiaSharp. If the build warns about version
  conflicts (NU1605/NU1608) or rendering crashes at runtime, pin one SkiaSharp version explicitly in `PdfX.App`
  (`dotnet add src/PdfX.App package SkiaSharp --version <the one Avalonia uses>`). If that is not enough, move the
  thumbnail renderer into its own project.

---

## 4. Code conventions

- **Code style:** the [`.editorconfig`](../.editorconfig) at the repository root is the company coding guideline and
  is authoritative. Do not override it per project. The points most likely to differ from defaults and templates:
  - Opening braces on the **same line** (K&R), also for types and methods; 4 spaces; CRLF in `.cs` files.
  - **No `var`**, except where the type is obvious from the right-hand side (`new`, casts). Use `int`, `string`, … not `Int32`, `String`.
  - **Naming** (enforced as warnings): PascalCase for types, methods, public/internal members; camelCase for locals
    and parameters; `_camelCase` for private and protected fields **and properties**, static ones included
    (no `s_` prefix); `I` prefix for interfaces.
  - `using` directives outside the namespace, `System` first. No `this.` qualification. Lines up to 160 characters.
  - Template-generated code is reformatted with `dotnet format` before it is committed.
- **Language and build:** C# latest, `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>` and
  `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>` in all projects, so the `.editorconfig` rules are
  checked at build time. `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in Core and Tests, so naming
  violations fail the build there.
- **MVVM:** CommunityToolkit.Mvvm source generators (`[ObservableProperty]`, `[RelayCommand]`).
  No logic in code-behind, except purely visual drag & drop plumbing in `Behaviors/`.
- **Async:** file I/O and rendering are `async` and take a `CancellationToken`.
- **Immutability:** `PageRef` is a `record`. `OutputDocument` changes through commands only, so that undo/redo works.
- **Styling:** controls use the colour and font-size resources from DESIGN.md §3; no literal colours or font sizes.
- **Tests:** every `OutputDocument` operation and the compose/save round-trip have unit tests. Tests create their
  sample PDFs with PDFsharp in code; no binary fixtures are checked in, except a few small real-world samples in
  `src/PdfX.Tests/Samples/` if needed.

---

## 5. Known pitfalls

Topic-specific pitfalls are in their sections (thumbnails: §3.9).

- **PDFsharp 6.x** needs no font resolver for pure page import/export. A font resolver is only needed when
  *drawing text*, which this app does not do.
- **Avalonia drag & drop API** changed between 11.x releases (`DataObject` → `DataTransfer`). Follow the docs for
  the Avalonia version actually installed, not older samples.

---

## 6. Open questions

| # | Question | Working default |
|---|----------|-----------------|
| 1 | Platforms: Windows only, or macOS/Linux from day one? | Windows first. Avoid Windows-only APIs so other platforms stay possible |
