# Architecture & Technical Stack

Part of [yPdf Design & Architecture](README.md). Covers technology choices, solution layout, architectural invariants, code conventions, and known pitfalls.

See also:
- [thumbnails.md](thumbnails.md) for PDFium rendering and caching
- [windows-integration.md](windows-integration.md) for custom title bar and virtual file drops
- [split-output.md](split-output.md) for cut-mark and multi-file export design

---

## Technology

C# / .NET with Avalonia UI. **Windows only:** Windows-specific APIs are used where they bring a substantial benefit ([windows-integration.md](windows-integration.md)).

| Concern | Choice | Why |
|---|---|---|
| Runtime | **.NET 10** (LTS) | Current LTS |
| UI | **Avalonia UI 12** | Modern XAML UI framework with Fluent theme, compiled bindings, Skia rendering, and `WindowDrawnDecorations` element roles |
| MVVM | **CommunityToolkit.Mvvm** | Source-generated observable properties and commands |
| PDF structure & page rendering (read, import, rotate, write, thumbnails) | **PDFium** via `bblanchon.PDFium.Win32` and a thin P/Invoke wrapper in `YPdf.Core/Impl/Pdfium` | Reference renderer (Chrome, Edge); handles both thumbnail rendering and page import/rotation/save (`FPDF_ImportPages`, `FPDFPage_SetRotation`, `FPDF_SaveAsCopy`), repairs damaged PDFs on open, and avoids SkiaSharp 4 vs 3 conflicts with PDFtoImage |
| Icons | **Fluent System Icons** (MIT) | Matches the thin line style in [visual-language.md](visual-language.md) |
| Tests | **xUnit** | Unit tests for `Session`, undo/redo, and PDF round-trips |

- **Licences:** permissive licences only (MIT, Apache-2.0, BSD-3-Clause); yPdf is MIT-licensed.

---

## Solution structure

```
src/
├── YPdf.slnx                  # .NET 10 XML solution format
├── Directory.Build.props      # LangVersion, Nullable, ImplicitUsings, EnforceCodeStyleInBuild
├── YPdf.Core/                 # No UI dependencies; unit-testable
│   ├── Model/
│   │   ├── SourceDocument.cs  # Id, path, display name, folder, temp-copy flag, file bytes, password, page sizes
│   │   ├── PageSize.cs        # Page size in points after the page's own /Rotate
│   │   ├── PageRef.cs         # (SourceId, PageIndex, Rotation)
│   │   ├── OutputPage.cs      # (Id, PageRef): Id makes duplicates distinguishable
│   │   ├── SessionState.cs    # Immutable snapshot: source list + output
│   │   └── Session.cs         # All mutations + single undo/redo history
│   ├── Services/              # IPdfLoader, IPdfComposer, IThumbnailRenderer (+ PageImage)
│   └── Impl/
│       ├── PdfLoader.cs       # Reads file and measures pages with PDFium
│       ├── PdfiumComposer.cs  # Composes, rotates, and saves the output PDF via PDFium
│       ├── PdfiumThumbnailRenderer.cs
│       └── Pdfium/            # PdfiumNative (P/Invoke), PdfiumWorker (single PDFium thread)
├── YPdf.App/                  # Avalonia app (assembly & product name: yPdf)
│   ├── Views/                 # MainWindow (+ IMainView), PasswordDialog, AboutWindow
│   ├── ViewModels/            # MainViewModel, PageViewModel, SourceCardViewModel
│   ├── Controls/              # PageThumbnail, StripScrollViewer (edge fade), MiddleTrimmedText, PathLinePanel
│   ├── Behaviors/             # DragController (clicks, selection, internal drags, markers, auto-scroll)
│   ├── Services/              # ThumbnailCache, Settings (settings.json), Shell, ReleaseInfo
│   ├── Platform/Windows/      # VirtualFileDropReader
│   ├── Styles/                # Tokens, Icons, AppIcon, WindowDecorations, AppStyles
│   └── Assets/                # yPdf.ico
└── YPdf.Tests/                # Session commands, undo/redo, load / render / compose round-trips
```

---

## Key architectural invariants

- **The output is a list of references and cut positions, not a PDF.** Editing mutates output state; PDF files are composed only on *Save*.
- **Output entries have an identity.** `PageRef` has value equality, so selection, drag & drop, and undo key on `OutputPage.Id`.
- **Snapshot-based undo/redo.** Every `Session` mutation produces a new immutable `SessionState` and pushes the previous state onto the undo stack. `Session` retains every added `SourceDocument` so removed sources remain resolvable for output pages and undo.
- **Split output:** `SessionState.Cuts` holds sorted page-gap positions, transformed alongside page edits and included in undo. `SplitPdfExporter` snapshots segments, checks destination conflicts, stages PDFs and attempts rollback if installation fails; it does not claim that a batch is filesystem-atomic.
- **View models mirror the session.** On `Session.Changed`, `MainViewModel` applies minimal moves/inserts/removes and reuses `PageViewModel` instances by id so realized containers and selection survive edits.
- **`YPdf.Core` has no UI dependencies.** PDF library types (`PdfDocument`, etc.) stay inside `YPdf.Core/Impl` and never leak into `Model`, `Services`, or view models.
- **Sources are kept in memory.** `SourceDocument` holds the file bytes, so yPdf never locks source files on disk and temporary copies from Outlook/ZIP drops behave identically. Saving over an open source writes to a temp file (`~yPdf-*.tmp`) first and then replaces it.
- **Virtualization.** Output row, source page strips, and source card list all use virtualizing panels so only visible controls exist.
- **Internal drags use pointer capture (`DragController`), not OLE drag & drop**, keeping ghosts, insertion bars, auto-scroll, and `Esc` cancellation under full control.
- **Dialogs and scrolling** go through `IMainView` (implemented by `MainWindow`) so `MainViewModel` stays testable.
- **Theming.** `RequestedThemeVariant="Default"` tracks the OS theme live; views reference tokens from `Tokens.axaml` via `DynamicResource` with no literal colours or font sizes.

---

## Code conventions

- **Code style:** root [`.editorconfig`](../.editorconfig) is authoritative (do not override per project):
  - Same-line opening braces (K&R), 4 spaces, CRLF in `.cs` files, max line length 160.
  - **No `var`**, except when the type is obvious from the right-hand side (`new`, casts). Use `int`, `string`, etc.
  - **Naming** (enforced as warnings at build time; errors in Core/Tests via `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`): PascalCase for namespaces/types/methods/public members; camelCase for locals/parameters; `_camelCase` for private/protected fields and properties (including static); `I` prefix for interfaces.
  - `using` directives outside the namespace (`System` first); no `this.` qualification.
  - Format with `dotnet format src/YPdf.slnx` before committing.
- **MVVM & Async:** use CommunityToolkit.Mvvm source generators (`[ObservableProperty]`, `[RelayCommand]`); keep code-behind free of business logic; pass `CancellationToken` to async I/O and rendering.
- **Tests:** every `Session` command (including undo/redo) and load/render/compose round-trips have unit tests using in-memory PDFs.

---

## Known pitfalls

- **Avalonia 12** differences from Avalonia 11 samples:
  - Drag & drop uses `IDataTransfer` / `DataFormat` (`DataTransferExtensions.TryGetFiles`), not `IDataObject`.
  - `VirtualizingStackPanel` has no `Spacing`; item templates use margins, which `DragController` accounts for.
  - `UserControl` and `ItemsControl` clip to bounds; page strips and `PageThumbnail` set `ClipToBounds="False"` so the 5 px selection outline is not clipped.
  - Fluent theme defines `Button.accent` (blue); never use `accent` as a class name.
  - Window decorations use `WindowDrawnDecorations`; `IsAttachedToVisualTree()` no longer exists.
