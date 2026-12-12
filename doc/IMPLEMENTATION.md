# pdf-x: Implementation

How pdf-x is built: technology, architecture, the strategy for each technical topic, and code conventions.

Status: **v1 implemented** (2026-12-12). This document describes the code as built.

| Document | Contents |
|----------|----------|
| [DESIGN.md](DESIGN.md) | What: product scope, UI, interaction |
| **IMPLEMENTATION.md** (this file) | How it is built: technology, architecture, strategies, code conventions |
| [PLAN.md](PLAN.md) | How the work is done: working rules, phases, setup |

When a technical decision changes, update this file in the same change.

---

## 1. Technology

C# / .NET with Avalonia UI. **Windows only:** there are no plans for other platforms. Windows-only APIs are allowed
where they bring a substantial benefit; each such decision is written down here with its reason
(so far: the title bar and drops from Outlook, see §6).

| Concern | Choice | Why |
|---|---|---|
| Runtime | **.NET 10** (LTS) | Current LTS |
| UI | **Avalonia UI 12** | Modern XAML UI framework with Fluent theme, compiled bindings and Skia rendering. Version 12 also provides the element roles used for the custom title bar (§6.1) |
| MVVM | **CommunityToolkit.Mvvm** | Source-generated observable properties and commands, little boilerplate |
| PDF structure (read, import pages, write) | **PDFsharp 6.5** (AGPL-3.0) | Mature, managed; imports pages between documents and handles rotation |
| Page rendering (thumbnails) | **PDFium** (BSD/Apache native library from the `bblanchon.PDFium.Win32` package), called through a thin P/Invoke wrapper in `PdfX.Core/Impl/Pdfium` | The reference renderer (Chrome, Edge). Called directly instead of through PDFtoImage: PDFtoImage 5+/6 requires SkiaSharp 4, Avalonia 12 uses SkiaSharp 3, and the two cannot be mixed. Direct calls also keep each document open between renders |
| Icons | **Fluent System Icons** (MIT) | Matches the thin line style in DESIGN.md §3.4 |
| Tests | **xUnit** | Standard. Core is unit-tested; the UI is verified against the mockups (see §4, *Tests*) |

- **Licences:** permissive licences (MIT, Apache, BSD) and the **AGPL-3.0** are allowed. pdf-x uses PDFsharp 6.5+,
  which is AGPL-3.0 licensed (versions up to 6.2.4 were MIT); pdf-x is therefore distributed under the AGPL as well.
  PDFsharp 6.5+ refuses to work until a licence is set: `PdfSharpReader.EnsureLicense()` calls
  `PdfSharpLicense.SetAgplLicense()` once before any PDFsharp use.
- **Dependency pins.** `System.Security.Cryptography.Pkcs` is referenced explicitly in `PdfX.Core` because PDFsharp
  pulls in version 8.0.1, which has known vulnerabilities.
- **Fallback for PDFsharp: repair via PDFium (as built).** PDFsharp is strict about file structure; PDFium, like
  Acrobat and SumatraPDF, repairs damaged files when opening them (it rebuilds the cross-reference data by scanning
  the objects). When PDFsharp cannot open a file, or sees a different page count than PDFium, `PdfLoader` lets
  PDFium copy all pages into a new document (`FPDF_CreateNewDocument` + `FPDF_ImportPages` + `FPDF_SaveAsCopy`) and
  uses that clean, unencrypted copy as the source's content for thumbnails *and* saving, so both always show the same
  pages. Only if PDFsharp also rejects the copy is the file refused with a message (at add time, not on save). The
  card still shows the original file size. Example: a file that is two complete PDFs written one after the other
  (the last `startxref` is relative to the second header; PDFsharp fails with "'PdfTrailer' must not be null").
  A further fallback would be **QPDF** (very robust) behind the same `IPdfComposer` interface.

---

## 2. Architecture

```
src/
├── PdfX.slnx                  # .NET 10 XML solution format
├── Directory.Build.props      # LangVersion, Nullable, ImplicitUsings, EnforceCodeStyleInBuild for all projects
├── PdfX.Core/                 # No UI dependencies; unit-testable
│   ├── Model/
│   │   ├── SourceDocument.cs  # Id, path, display name, folder, temporary-copy flag, file bytes, password, page sizes
│   │   ├── PageSize.cs        # Page size in points after the page's own /Rotate
│   │   ├── PageRef.cs         # (SourceId, PageIndex, Rotation)
│   │   ├── OutputPage.cs      # (Id, PageRef): one entry in the output; Id makes duplicates distinguishable
│   │   ├── SessionState.cs    # Immutable snapshot: source list + output
│   │   └── Session.cs         # All changes, and one undo/redo history for both
│   ├── Services/              # IPdfLoader, IPdfComposer, IThumbnailRenderer (+ PageImage), ThumbnailTier
│   └── Impl/
│       ├── PdfLoader.cs       # Reads the file, measures pages with PDFium, checks PDFsharp can import it (else repairs via PDFium)
│       ├── PdfSharpComposer.cs, PdfSharpReader.cs   # Output PDF; PDFsharp licence
│       ├── PdfiumThumbnailRenderer.cs
│       └── Pdfium/            # PdfiumNative (P/Invoke), PdfiumWorker (the single PDFium thread)
├── PdfX.App/                  # Avalonia app (assembly name pdf-x)
│   ├── Views/                 # MainWindow (+ IMainView), PasswordDialog
│   ├── ViewModels/            # MainViewModel, PageViewModel (Output/Source pages, drop tile), SourceCardViewModel
│   ├── Controls/              # PageThumbnail, StripScrollViewer (edge fade), MiddleTrimmedText, PathLinePanel
│   ├── Behaviors/             # DragController: clicks, selection, internal drags, insertion markers, auto-scroll
│   ├── Services/              # ThumbnailCache, Settings (settings.json), Shell (open / show in folder)
│   ├── Platform/Windows/      # VirtualFileDropReader (§6.2)
│   ├── Styles/                # Tokens (colours, fonts), Icons, AppIcon (vector app icon), WindowDecorations (§6.1), AppStyles
│   └── Assets/                # pdf-x.ico
└── PdfX.Tests/                # Session commands and undo, tiers, load / render / compose round-trips
```

### Key points
- **The output is a list of references, not a PDF.** Editing only changes the list of `OutputPage` entries, which
  makes it instant and makes undo/redo trivial. The real PDF is built only on *Save*.
- **Output entries have an identity.** `PageRef` is a record with value equality, so a duplicated page equals its
  original. Selection, drag & drop and undo therefore work with `OutputPage.Id`, never with `PageRef` equality.
- **One undo history** in `Session` covers the output and the source list (DESIGN.md §2.6). It is
  **snapshot-based**: every change produces a new immutable `SessionState`, and the previous one goes on the undo
  stack. The states only hold references, so this is cheap, and undo is trivially correct. A change that leaves the
  state unchanged creates no undo step. `Session` keeps every document ever added, so removed sources stay resolvable
  for output pages and undo.
- **View models mirror the session.** On `Session.Changed`, `MainViewModel` updates its collections with minimal
  moves/inserts/removes and reuses page view models by id, so realized containers and the selection survive changes.
- **`PdfX.Core` has no UI dependencies.** PDF library types (`PdfDocument`, `SKBitmap`, …) stay in
  `PdfX.Core/Impl`; they never appear in `Model`, `Services` signatures or view models.
- **Never block the UI thread.** File I/O and rendering are async.
- **Sources are read into memory when they are loaded** (`SourceDocument` keeps the file bytes); PDFsharp and PDFium
  work on in-memory streams. So pdf-x never holds a lock on a source file, a source that is moved or deleted on disk
  keeps working, and temporary copies from Outlook drops (§6.2) behave like any other source. Typical PDFs are a few
  MB; this is acceptable.
- **Source files are never changed.** If the user saves over a file that is loaded as a source, pdf-x writes to a
  temp file first and then replaces it. The source card keeps showing the content as it was loaded.
- **Virtualization.** The output row, every source page strip and the list of source cards use virtualizing panels,
  so only visible thumbnails exist as controls. Together with lazy rendering (§3) this keeps large PDFs cheap.
- **Drag & drop inside the window** (pages, source cards) is done with pointer capture in `DragController`, not with
  OLE drag & drop: these drags never leave the window, and this keeps the ghost, the insertion markers, auto-scrolling
  and `Esc` fully under control. **Files from other apps** use Avalonia's `DragDrop` events; files without a path on
  disk (Outlook, ZIP folders) need Windows code, see §6.2.
- **Dialogs and scrolling** are reached through `IMainView`, implemented by `MainWindow`; the view model stays
  testable with a fake view.
- **Theming.** `Application.RequestedThemeVariant="Default"` makes Avalonia follow the OS theme, live. Every colour
  token from DESIGN.md §3.1 is a resource in `ResourceDictionary.ThemeDictionaries` with a `Dark` and a `Light`
  entry; controls reference them only via `DynamicResource`. The font sizes from DESIGN.md §3.2 are resources too
  (`FontSize.Body`, `FontSize.Caption`). No literal colours or font sizes in views.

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

- **Library:** PDFium, called directly (§1). It renders into a pinned BGRA buffer, no SkiaSharp involved.
- **One render worker.** PDFium is not thread-safe, so all rendering runs on a single background worker that
  processes a priority queue. Nothing is ever rendered on the UI thread.
- **Priority:** loading (measuring pages) first, then thumbnails of realized pages, i.e. the pages on screen plus the
  small buffer the virtualizing panels keep realized. There is no separate prefetch: rendering is fast enough
  (§3.8) that pages appear while scrolling.
- **Cancellation.** Every request carries a `CancellationToken`. When a page's container is recycled before its turn,
  its request is cancelled and skipped when it reaches the front of the queue. A render that has already started runs to completion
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

- Removing a source does not drop its entries: its pages may still be in the output or come back with undo. Unused
  entries leave the cache through the LRU like any other.

### 3.6 Things that do not cause a re-render

- **Rotation.** Rotating an output page rotates the bitmap when it is drawn (a render transform). The longest edge
  stays the same, so the tier does not change.
- **Theme.** Bitmaps are rendered unchanged. In the dark theme they are drawn at ~95 % brightness (DESIGN.md, D2),
  for example with 0.95 opacity over a black backing, so the cache does not depend on the theme.
- **Page numbers on thumbnails** (DESIGN.md §2.2, §2.3) are an overlay, not part of the bitmap, so they cost no
  re-render either. Their paper-coloured backing box is drawn inside the same container as the bitmap and
  *below* the dark-theme dimming, so after dimming it has exactly the colour of the rendered page.
- **Reordering, duplicating, moving pages** between output positions: the same cache entries are reused.

### 3.7 Where the code lives

Planned structure (see §2), following the rule that only `PdfX.Core/Impl` knows the PDF libraries:

| Part | Project | Responsibility |
|------|---------|----------------|
| `IThumbnailRenderer` | `PdfX.Core/Services` | `RenderAsync(document, pageIndex, tier, priority, CancellationToken)` → `PageImage` (BGRA pixel buffer, width, height). No UI or library types in the signature |
| `PdfiumWorker` | `PdfX.Core/Impl/Pdfium` | The single PDFium thread: priority queue, cancellation, open documents (up to 32, least recently used are closed) |
| `PdfiumThumbnailRenderer` | `PdfX.Core/Impl` | Renders a page into a pinned BGRA buffer with `FPDF_RenderPageBitmap` (annotations included) |
| `ThumbnailTier` | `PdfX.Core/Services` | Tier calculation from layout size, zoom and display scaling. Pure functions, unit-tested |
| `ThumbnailCache` | `PdfX.App/Services` | Turns `PageImage` into Avalonia bitmaps, LRU with the memory budget, nearest-tier lookup, shares running renders between requesters; bitmaps in use are never evicted |
| `PageViewModel` | `PdfX.App/ViewModels` | Requests its bitmap when its `PageThumbnail` is realized, releases it when the container is recycled, re-checks the tier after zoom (debounced 150 ms) and display-scaling changes |

### 3.8 Verified during implementation

- **Documents are parsed once.** PDFium is called directly and each document stays open on the worker, so rendering
  more pages of a large PDF does not re-read it.
- **Time to first thumbnails:** a generated 300-page PDF (290 KB) is loaded and its first 8 visible thumbnails are
  shown after **~180 ms** (goal: under 1 s). Only the 13 visible pages were realized.
- **Render times:** not measured per tier on real-world PDFs yet. The 150 ms zoom debounce and the tier sizes are kept
  as designed; revisit if zooming feels slow on heavy PDFs.

### 3.9 Known pitfalls

- **PDFium is not thread-safe.** Only ever call it from `PdfiumWorker`, never from the UI thread or the thread pool.
- **SkiaSharp version clash** (resolved): PDFtoImage 5+/6 depends on SkiaSharp 4, Avalonia 12 on SkiaSharp 3. This
  is why PDFium is called directly and PDFtoImage is not used. Do not add a package that pulls in another SkiaSharp
  major version.
- **`pdfium.dll` comes from the `bblanchon.PDFium.Win32` package** (`runtimes/win-x64/native`). It is resolved by name
  (`DllImport("pdfium")`); PDFium is initialised once, on the worker thread.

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
  `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>` in all projects, set once in `src/Directory.Build.props`,
  so the `.editorconfig` rules are checked at build time. `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in
  Core and Tests (in their project files), so naming violations fail the build there.
- **MVVM:** CommunityToolkit.Mvvm source generators (`[ObservableProperty]`, `[RelayCommand]`).
  No logic in code-behind, except purely visual drag & drop plumbing in `Behaviors/`.
- **Async:** file I/O and rendering are `async` and take a `CancellationToken`.
- **Immutability:** `PageRef` and `OutputPage` are `record`s. `Session` (output and source list) changes through
  commands only, so that undo/redo works.
- **Styling:** controls use the colour and font-size resources from DESIGN.md §3; no literal colours or font sizes.
- **Tests:** every `Session` command (including undo/redo) and the load/render/compose round-trips have unit tests.
  Tests create their sample PDFs with PDFsharp in code; no binary fixtures are checked in, except a few small
  real-world samples in `src/PdfX.Tests/Samples/` if needed. The UI was verified during implementation with an
  Avalonia.Headless harness (simulated mouse and keyboard, rendered screenshots) that is not part of the repository;
  if UI regressions become a problem, turn it into a `PdfX.UiTests` project.

---

## 5. Known pitfalls

Topic-specific pitfalls are in their sections (thumbnails: §3.9).

- **PDFsharp 6.x** needs no font resolver for pure page import/export. A font resolver is only needed when
  *drawing text*, which this app does not do.
- **Avalonia 12** differs from most samples online (which are for 11.x):
  - Drag & drop uses `IDataTransfer` / `DataFormat` (`DataTransferExtensions.TryGetFiles`), not `IDataObject`.
  - `VirtualizingStackPanel` has no `Spacing`; gaps between items are margins on the item templates (the drag
    controller subtracts them when it computes gaps).
  - `UserControl` and `ItemsControl` clip to their bounds; the page strips and `PageThumbnail` set
    `ClipToBounds="False"` so the selection outline 5 px outside a page is not cut off.
  - The Fluent theme defines a `Button.accent` style (blue); do not use `accent` as a class name.
  - Window decorations are a `WindowDrawnDecorations` template (§6.1); `IsAttachedToVisualTree()` is gone.
- **PDFsharp 6.5** needs `PdfSharpLicense.SetAgplLicense()` before any use (see §1); without it every call throws.

---

## 6. Windows integration

pdf-x is Windows only (§1). These are the places where it uses Windows-specific behaviour on purpose.
The Windows-specific code lives in `PdfX.App/Platform/Windows/` and nowhere else.

### 6.1 Toolbar as title bar

Behaviour: [DESIGN.md §2.1](DESIGN.md#21-layout).

- The window extends its client area into the title bar: `ExtendClientAreaToDecorationsHint="True"`,
  `ExtendClientAreaTitleBarHeightHint="48"`. The toolbar is laid out in that 48 px band.
- **Caption buttons:** use the ones Avalonia provides for an extended client area, sized to the 48 px band. They must
  behave like native ones: hover colours, red close hover, and the **snap layouts** flyout on Windows 11 (which needs
  `WM_NCHITTEST` to return `HTMAXBUTTON` over the maximise button).
- **Drag area:** points in the toolbar that are not on an interactive control must act as the window caption:
  move the window, double-click to maximise/restore, right-click for the system menu, Aero Snap when dragged to an edge.
  Preferred: the toolbar background answers `WM_NCHITTEST` with `HTCAPTION`, so Windows handles all of this natively.
  Fallback: `BeginMoveDrag` on pointer press and toggling `WindowState` on double-tap (loses the system menu and
  some snap behaviour).
- **As built:** Avalonia 12 does all of this natively, no window-procedure hook is needed. The window uses a custom
  `WindowDecorationsTheme` (`Styles/WindowDecorations.axaml`, `PdfXWindowDecorations`) that keeps only the three
  caption buttons (46 × 48 px, Segoe Fluent Icons glyphs) and drops Avalonia's title text and full-screen button.
  Hit-testing comes from `WindowDecorationProperties.ElementRole`: the toolbar background is `TitleBar`, toolbar
  buttons are `User`, the caption buttons are `MinimizeButton` / `MaximizeButton` / `CloseButton`.
- **Verified** by sending `WM_NCHITTEST` to the running window: empty toolbar space and the *PdfX* label →
  `HTCAPTION`, toolbar buttons → `HTCLIENT`, caption buttons → `HTMINBUTTON` / `HTMAXBUTTON` / `HTCLOSE`
  (`HTMAXBUTTON` is what enables the snap layouts flyout).

### 6.2 Dropping files without a path on disk (Outlook and others)

Behaviour: [DESIGN.md §1.2](DESIGN.md#12-user-workflow) and §2.3.

**Why it needs extra code.** Explorer drops real files (`CF_HDROP`), which Avalonia delivers as file paths. Outlook
attachments, files inside ZIP folders in Explorer and some other apps drop **virtual files** instead: a
`FileGroupDescriptorW` (names and sizes) plus one `FileContents` entry per file, selected by index, delivered as an
`IStream` or memory block. Avalonia's drag & drop API does not expose `FileContents` by index.

**Approach.**
1. A `VirtualFileDropReader` in `Platform/Windows` reads virtual files from the native OLE `IDataObject` of a drop:
   it reads the descriptors, keeps entries whose name ends in `.pdf`, and copies each one's `FileContents` stream
   to `%TEMP%\pdf-x\<session id>\<file name>`.
2. The copy is done inside the drop handler, because the data object is only valid during the drop. Reading from
   Outlook is a local, in-memory operation, so this is fast; loading and rendering the copies then continue async as
   for any other file.
3. The copies are loaded as normal sources with `SourceDocument.IsTemporaryCopy = true` and the original file name as
   display name (shown as `Attachment  <name>` on the card).
4. The session's temp folder is deleted when the app closes. Leftover folders from crashed sessions are deleted at
   the next start.
5. If a drop contains real file paths, only those are used: Explorer offers the same files as virtual files as
   well, and reading both would add every file twice. Virtual files are read only from drops without paths
   (Outlook, ZIP folders). A drop onto the output row
   also inserts the pages (DESIGN.md §2.6); that happens after loading, as one undo step together with adding the sources. Non-PDF files are ignored; if a
   drop contains no PDF at all, a toast says so.

**Getting the native `IDataObject` (as built).** Avalonia 12 does not expose it publicly. Its drop wrapper
(`Avalonia.Win32.OleDataObjectToDataTransferWrapper`) keeps it in a private field `_oleDataObject` as a MicroCom
proxy; `VirtualFileDropReader` reads that field by reflection, takes the proxy's `NativePointer` and turns it into a
standard COM `IDataObject`. No own `IDropTarget` is needed, and internal drags are unaffected (they do not use OLE).
If a future Avalonia version changes the wrapper, the reader returns nothing and only real files can be dropped.

- **Verified:** the reader with a synthetic data object that offers virtual files the way Outlook does (a PDF and a
  non-PDF): the PDF is copied, the other file ignored, and the card shows `Attachment  Contract.pdf`. The private
  field and the proxy's `NativePointer` exist in Avalonia 12.0.3.
- **Still to test by hand:** Outlook (classic and new), a PDF inside a ZIP folder in Explorer, several attachments
  at once, and a mail with PDF and non-PDF attachments. Re-check after every Avalonia upgrade.

---

## 7. Open questions

None at the moment.
