# pdf-x: Project Plan

A small, fast desktop tool to **merge, remove and rearrange PDF pages** from several
input documents into one output document, with a slick drag-and-drop UI.

Status: **Draft v0.1** (2026-12-12). Planning is done and no code exists yet.
The next step is **M0** (see §5 and the step-by-step guide in §8).
The UI design (mockups, colours, typography) is in [DESIGN.md](DESIGN.md).

> **This file is being phased out.** The implementation strategy moves to [IMPLEMENTATION.md](IMPLEMENTATION.md)
> and the UI to [DESIGN.md](DESIGN.md), one topic at a time. Moved so far: thumbnail rendering.

> **For AI assistants (GitHub Copilot, Claude, …):** read this file, [DESIGN.md](DESIGN.md) and
> [IMPLEMENTATION.md](IMPLEMENTATION.md) before writing code. For topics that have moved, the other files win.
> Work one milestone at a time, and tick the checkboxes in §5 as items are completed.

---

## 1. Goals

| # | Goal |
|---|------|
| G1 | Load several PDF documents as inputs (file dialog **and** drag & drop from Explorer) |
| G2 | Show every page as a thumbnail |
| G3 | Build an output document by freely arranging pages from any input: add, remove, reorder, duplicate |
| G4 | Save the result as a new PDF |
| G5 | Simple, clean UI that works mostly by drag & drop, with keyboard shortcuts for power use |
| G6 | C# / .NET + Avalonia UI (cross-platform, Windows first) |

### Non-goals (for now)
- Editing page *content* (text, annotations, forms, redaction)
- OCR, compression, encryption and signing
- Creating PDFs from other formats

---

## 2. User workflow

```
┌───────────────────────────────────────────────────────────────────────────────┐
│ Output 8 pages  [+ Add PDFs] [Merge] [⟲][⟳][Dup][Del] [↶][↷] [Save PDF…] [⋮]  │
│ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌╌╌┐                                  │
│ │1 │ │2 │ │3 │ │4 │ │5 │ │6 │ │7 │ │8 │ ╎+ ╎  ◀─ one row, scrolls ▶           │
│ └──┘ └──┘ └──┘ └──┘ └──┘ └──┘ └──┘ └──┘ └╌╌┘                                  │
├─────────────────────────────────────────────────────────────────────────────▲─┤
│ ┌ ⠿ C:\Reports\2026\report.pdf  24 pages · 4.8 MB ─────── [+ Add all] [x] ┐ █ │
│ │ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌──┐ ┌─│ █ │
│ │ │1 │ │2 │ │3 │ │4 │ │5 │ │6 │ │7 │ │8 │ │9 │ │10│ │11│ │12│ │13│ │14│ │1│ █ │
│ └─────────────────────────────────────────────────────────────────────────┘ █ │
│ ┌ ⠿ C:\Reports\2026\appendix.pdf  4 pages · 1.2 MB ────── [+ Add all] [x] ┐ │ │
│ │ ┌──┐ ┌──┐ ┌──┐ ┌──┐    one card per source, cards scroll vertically     │ │ │
│ │ │1 │ │2 │ │3 │ │4 │                                                     │ ▼ │
└───────────────────────────────────────────────────────────────────────────────┘
```

1. **Add inputs**: drop PDFs anywhere on the window, or use *Add PDFs*.
2. **Compose output**:
   - Drag one or more pages (multi-select) from the inputs to a position in the output.
   - Drag a whole document by its handle into the output to insert all its pages there (or click *Add all* to append them).
   - Drag a document by its handle between other source cards to reorder the sources.
   - Drag inside the output to reorder; an insertion marker shows where the pages land.
   - `Del` removes the selected output pages. Pages are never removed from the inputs.
3. **Save**: *Save PDF…* / `Ctrl+S` always asks for a file name and writes the new PDF.
   The output is a one-off result: it has no name before saving and no "unsaved changes" state.

### Quick actions (shortcuts for the common cases)
- **Merge all**: the output becomes all inputs, in order.
- **Add all** (per source): appends all pages of one input. On an empty output this is the
  "remove / reorder pages of one PDF" workflow, so no separate *Use as base* is needed.
- Rotate selected output pages 90° left or right (cheap to add, often needed).
- Undo / redo (`Ctrl+Z` / `Ctrl+Y`) for every change to the output.

---

## 3. Technology choices

| Concern | Choice | Why |
|---|---|---|
| Runtime | **.NET 10** (LTS, installed) | Current LTS |
| UI | **Avalonia UI** (latest stable) | Cross-platform XAML, as requested |
| MVVM | **CommunityToolkit.Mvvm** | Source-generated observable properties and commands, little boilerplate |
| PDF structure (read, import pages, write) | **PDFsharp** (MIT) | Mature, managed; imports pages between documents and handles rotation |
| Page rendering (thumbnails) | **PDFtoImage** (MIT, wraps PDFium via SkiaSharp) | Fast, accurate rendering; Skia bitmaps fit Avalonia, which also renders with Skia |
| Tests | **xUnit** (+ Avalonia.Headless for UI later) | Standard |

> **To verify in milestone 1:** PDFsharp occasionally fails on unusual or damaged PDFs.
> If that happens with real-world files, fall back to **PdfPig** (read) or **QPDF**
> (merge/split CLI, very robust) behind the same `IPdfComposer` interface.
> All library licenses must stay permissive (MIT/Apache/BSD), so no iText/AGPL.

---

## 4. Architecture

```
src/
├── PdfX.slnx             # .NET 10 creates the new XML solution format by default
├── PdfX.Core/            # No UI dependencies; unit-testable
│   ├── Model/
│   │   ├── SourceDocument.cs     # Id, path, page count, password state
│   │   ├── PageRef.cs            # (SourceDocumentId, PageIndex, Rotation)
│   │   └── OutputDocument.cs     # Ordered list of PageRef + undo/redo stack
│   ├── Services/
│   │   ├── IPdfLoader.cs         # Open/validate a PDF, read page count/sizes
│   │   ├── IPdfComposer.cs       # Write OutputDocument → new PDF file
│   │   └── IThumbnailRenderer.cs # Render page → bitmap (async, cached)
│   └── Impl/                     # PDFsharp / PDFtoImage implementations
├── PdfX.App/             # Avalonia app
│   ├── Views/            # MainWindow, PageThumbnail, DocumentPanel, OutputPanel
│   ├── ViewModels/       # MainViewModel, SourceDocumentVM, PageVM, OutputVM
│   ├── Behaviors/        # Drag & drop helpers, insertion adorner
│   └── Assets/
└── PdfX.Tests/           # Core tests: compose, reorder, rotate, round-trip
```

### Key design points
- **The output is a list of references, not a PDF.** Editing only changes the
  `PageRef` list, which makes it instant and makes undo/redo trivial. The real PDF is built
  only on *Save*.
- **Thumbnails:** moved to [IMPLEMENTATION.md §1](IMPLEMENTATION.md#1-thumbnail-rendering).
- **Input files are never changed.** Saving to the path of a loaded input is handled
  by writing to a temp file and then replacing it.
- **Drag & drop** uses Avalonia's `DragDrop` API for both external files and internal page
  moves (custom data format for `PageRef[]`).

---

## 5. Milestones

### M0: Skeleton *(small)*
- [ ] `git init`, `.gitignore` (VisualStudio template), `README.md`
- [ ] Solution with `PdfX.Core`, `PdfX.App`, `PdfX.Tests`
- [ ] App starts and shows an empty two-panel layout

### M1: Core engine (no UI)
- [ ] Load PDF → `SourceDocument` (page count, page sizes, error on encrypted/corrupt)
- [ ] `OutputDocument` operations: insert, remove, move, rotate, undo/redo
- [ ] Compose and save via PDFsharp
- [ ] Unit tests with generated sample PDFs; try a few real-world PDFs

### M2: Inputs and thumbnails
- [ ] Add PDFs via dialog and via file drop on the window
- [ ] Input panel: collapsible document groups with thumbnail grid
- [ ] Async, cached thumbnail rendering ([IMPLEMENTATION.md §1](IMPLEMENTATION.md#1-thumbnail-rendering)); zoom with `Ctrl` + mouse wheel

### M3: Composing the output
- [ ] Drag pages / whole documents from inputs to output, with an insertion marker
- [ ] Reorder source cards by dragging their handle
- [ ] Reorder within output by drag; multi-select (Ctrl/Shift click, rubber band later)
- [ ] Delete, rotate, duplicate; undo/redo
- [ ] Quick actions: *Merge all*, *Add all* (per source)
- [ ] "In output" check marker on source pages
- [ ] Save PDF… (always asks for a file name)

### M4: Polish
- [ ] Visual design: Fluent theme, dark **and** light theme following the OS setting, smooth drag feedback.
      Follow [DESIGN.md](DESIGN.md)
- [ ] Larger page preview on double-click
- [ ] Save feedback toast (*Open* / *Show in folder*), progress for large saves
- [ ] Error handling: password-protected PDFs (prompt), broken files, missing files
- [ ] Remember last folders, window size and zoom level

### M5: Distribution
- [ ] Self-contained single-file publish for Windows (`win-x64`)
- [ ] Optional: "Open with pdf-x" (command-line args) and an installer

### Later / ideas
- Split one PDF into several outputs (multiple output tabs)
- Insert blank pages
- Page ranges by typing (e.g. `1-3, 7, 10-`)
- Command-line mode for scripted merges

---

## 6. Open questions

Each question has a **working default**, so work can go on without waiting for an answer.
Change the default here when a decision is made.

| # | Question | Working default |
|---|----------|-----------------|
| 1 | **Platforms:** Windows only, or macOS/Linux from day one? | Windows first. Avoid Windows-only APIs so other platforms stay possible |
| 2 | **Bookmarks / links:** keep outlines and internal links of the inputs? (PDFsharp does not carry them across automatically.) | Not in v1. Pages only |
| 3 | **Single vs multiple outputs:** one output document per session enough? | Yes, one output in v1 |
| 4 | **Name:** keep the working name *pdf-x*? | Yes. Code uses the `PdfX` prefix |

---

## 7. Definition of done (v1.0)

- Merge 3 PDFs, drop 2 pages, reorder 5 pages and save in **under 30 seconds** of user time.
- Opening a 300-page PDF shows the first thumbnails in under 1 s; the UI never freezes.
- Saved PDFs open correctly in Acrobat, Edge and SumatraPDF.
- Core logic covered by unit tests.

---

## 8. Getting started (M0, step by step)

Prerequisites: .NET 10 SDK (installed), VS Code with the **C# Dev Kit** extension,
optionally the **Avalonia for VS Code** extension (XAML preview).

Run from the repository root (`pdf-x/`), in PowerShell:

```powershell
# 1. Git and housekeeping
git init
dotnet new gitignore
Remove-Item src\.gitkeep

# 2. Avalonia project templates (once per machine)
dotnet new install Avalonia.Templates

# 3. Projects
dotnet new sln -n PdfX -o src
dotnet new classlib    -n PdfX.Core  -o src/PdfX.Core  -f net10.0
dotnet new avalonia.mvvm -n PdfX.App -o src/PdfX.App
dotnet new xunit       -n PdfX.Tests -o src/PdfX.Tests -f net10.0

# 4. Wire them together
dotnet sln src/PdfX.slnx add src/PdfX.Core src/PdfX.App src/PdfX.Tests
dotnet add src/PdfX.App   reference src/PdfX.Core
dotnet add src/PdfX.Tests reference src/PdfX.Core

# 5. Libraries
dotnet add src/PdfX.Core package PDFsharp
dotnet add src/PdfX.Core package PDFtoImage
# CommunityToolkit.Mvvm is already included by the avalonia.mvvm template

# 6. Build and run
dotnet build src/PdfX.slnx
dotnet run --project src/PdfX.App
```

Then:
- Check that `PdfX.App` targets `net10.0` (the template may pick another version). Change
  `<TargetFramework>` if needed.
- Remove the template's demo content and lay out the two panels from §2. They can stay
  empty for now.
- First commit: `M0: solution skeleton`.

### Known pitfalls
- **PDFtoImage / SkiaSharp** pitfalls: moved to [IMPLEMENTATION.md §1.9](IMPLEMENTATION.md#19-known-pitfalls).
- **PDFsharp 6.x** needs no font resolver for pure page import/export. A font resolver is
  only needed when *drawing text*, which this app does not do.
- **Avalonia drag & drop API** changed between 11.x releases (`DataObject` → `DataTransfer`).
  Follow the docs for the Avalonia version actually installed, not older samples.
- Keep PDF library types (`PdfDocument`, `SKBitmap`) out of `PdfX.Core/Model` and the ViewModels.
  Only `Impl/` knows the libraries.

---

## 9. Conventions

- **Language:** C# latest, `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>`,
  `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in Core and Tests.
- **MVVM:** CommunityToolkit.Mvvm source generators (`[ObservableProperty]`, `[RelayCommand]`).
  No logic in code-behind, except purely visual drag & drop plumbing in `Behaviors/`.
- **Async:** file I/O and rendering are `async` and take a `CancellationToken`. The UI never blocks.
- **Immutability:** `PageRef` is a `record`. `OutputDocument` changes through commands only,
  so that undo/redo works.
- **Tests:** every `OutputDocument` operation and the compose/save round-trip have unit tests.
  Tests create their sample PDFs with PDFsharp in code; no binary fixtures are checked in,
  except a few small real-world samples in `src/PdfX.Tests/Samples/` if needed.
- **Commits:** small, one topic each, message starts with the milestone (`M1: add OutputDocument.Move`).
- **Docs:** update this plan when a decision changes: tick §5 checkboxes and edit §3/§6.

---

## 10. Working with an AI assistant on this project

Suggested prompts, one milestone at a time:

1. *"Read doc/PLAN.md. Do M0 following §8 and stop when the empty two-panel window runs."*
2. *"Implement M1 from doc/PLAN.md: the models and services in PdfX.Core plus unit tests. No UI work."*
3. *"Implement M2 …"* and so on.

After each milestone: build, run the tests, try the app by hand, commit, and tick the boxes in §5.
