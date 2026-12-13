# Architecture & Technical Stack

Part of [yPdf Design & Architecture](README.md). Covers technology choices, solution layout, architectural invariants, code conventions, and known pitfalls.

See also:
- [thumbnails.md](thumbnails.md) for PDFium rendering and caching
- [windows-integration.md](windows-integration.md) for custom title bar and virtual file drops

---

## Technology

C# / .NET with Avalonia UI. **Windows only:** Windows-specific APIs are used where they bring a substantial benefit ([windows-integration.md](windows-integration.md)).

| Concern | Choice | Why |
|---|---|---|
| Runtime | **.NET 10** (LTS) | Current LTS |
| UI | **Avalonia UI 12** | Modern XAML UI framework with Fluent theme, compiled bindings, Skia rendering, and `WindowDrawnDecorations` element roles |
| MVVM | **CommunityToolkit.Mvvm** | Source-generated observable properties and commands |
| PDF structure (read, import, write) | **PDFsharp 6.5** (AGPL-3.0) | Mature, managed; imports pages between documents and handles rotation |
| Page rendering (thumbnails) | **PDFium** via `bblanchon.PDFium.Win32` and a thin P/Invoke wrapper in `YPdf.Core/Impl/Pdfium` | Reference renderer (Chrome, Edge); avoids SkiaSharp 4 vs 3 conflict with PDFtoImage; keeps documents open between renders |
| Icons | **Fluent System Icons** (MIT) | Matches the thin line style in [visual-language.md](visual-language.md) |
| Tests | **xUnit** | Unit tests for `Session`, undo/redo, and PDF round-trips |

- **Licences:** permissive licences (MIT, Apache, BSD) and **AGPL-3.0** are allowed. Because PDFsharp 6.5+ is AGPL-3.0, yPdf is distributed under AGPL-3.0 as well. `PdfSharpReader.EnsureLicense()` calls `PdfSharpLicense.SetAgplLicense()` once before any PDFsharp use.
- **Dependency pins:** `System.Security.Cryptography.Pkcs` is referenced explicitly in `YPdf.Core` because PDFsharp pulls in 8.0.1, which has known vulnerabilities.
- **PDFsharp repair fallback:** PDFsharp is strict about PDF structure, while PDFium repairs damaged cross-reference tables on open. When PDFsharp cannot open a file or sees a different page count than PDFium, `PdfLoader` imports all pages through PDFium into a clean in-memory copy (`FPDF_CreateNewDocument` + `FPDF_ImportPages` + `FPDF_SaveAsCopy`) and uses that copy for both thumbnails and saving. Only if PDFsharp rejects the repaired copy is the file refused at add time.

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
│       ├── PdfLoader.cs       # Reads file, measures pages with PDFium, checks/repairs via PDFsharp
│       ├── PdfSharpComposer.cs, PdfSharpReader.cs
│       ├── PdfiumThumbnailRenderer.cs
│       └── Pdfium/            # PdfiumNative (P/Invoke), PdfiumWorker (single PDFium thread)
├── YPdf.App/                  # Avalonia app (assembly & product name: yPdf)
│   ├── Views/                 # MainWindow (+ IMainView), PasswordDialog
│   ├── ViewModels/            # MainViewModel, PageViewModel, SourceCardViewModel
│   ├── Controls/              # PageThumbnail, StripScrollViewer (edge fade), MiddleTrimmedText, PathLinePanel
│   ├── Behaviors/             # DragController (clicks, selection, internal drags, markers, auto-scroll)
│   ├── Services/              # ThumbnailCache, Settings (settings.json), Shell (open / show in folder)
│   ├── Platform/Windows/      # VirtualFileDropReader
│   ├── Styles/                # Tokens, Icons, AppIcon, WindowDecorations, AppStyles
│   └── Assets/                # yPdf.ico
└── YPdf.Tests/                # Session commands, undo/redo, load / render / compose round-trips
```

---

## Key architectural invariants

- **The output is a list of references, not a PDF.** Editing only mutates `OutputPage` references; the PDF is composed only on *Save*.
- **Output entries have an identity.** `PageRef` has value equality, so selection, drag & drop, and undo key on `OutputPage.Id`.
- **Snapshot-based undo/redo.** Every `Session` mutation produces a new immutable `SessionState` and pushes the previous state onto the undo stack. `Session` retains every added `SourceDocument` so removed sources remain resolvable for output pages and undo.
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
- **Tests:** every `Session` command (including undo/redo) and load/render/compose round-trips have unit tests using in-memory PDFs generated with PDFsharp.

---

## Known pitfalls

- **PDFsharp 6.x** needs no font resolver for pure page import/export (only needed if drawing text).
- **PDFsharp 6.5** throws if `PdfSharpLicense.SetAgplLicense()` has not been called.
- **Avalonia 12** differences from Avalonia 11 samples:
  - Drag & drop uses `IDataTransfer` / `DataFormat` (`DataTransferExtensions.TryGetFiles`), not `IDataObject`.
  - `VirtualizingStackPanel` has no `Spacing`; item templates use margins, which `DragController` accounts for.
  - `UserControl` and `ItemsControl` clip to bounds; page strips and `PageThumbnail` set `ClipToBounds="False"` so the 5 px selection outline is not clipped.
  - Fluent theme defines `Button.accent` (blue); never use `accent` as a class name.
  - Window decorations use `WindowDrawnDecorations`; `IsAttachedToVisualTree()` no longer exists.
