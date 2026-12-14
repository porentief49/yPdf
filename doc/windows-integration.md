# Windows Integration

Part of [yPdf Design & Architecture](README.md). yPdf is Windows-only; all Windows-specific code lives in `YPdf.App/Platform/Windows/` and nowhere else.

---

## Toolbar as title bar

Behaviour: [ui-design.md § Main window](ui-design.md#layout).

- The window extends its client area into the title bar: `ExtendClientAreaToDecorationsHint="True"`, `ExtendClientAreaTitleBarHeightHint="48"`. The toolbar is laid out in that 48 px band.
- **As built (Avalonia 12):** handled natively without a window-procedure hook. A custom `WindowDecorationsTheme` (`Styles/WindowDecorations.axaml`, `YPdfWindowDecorations`) keeps only the three caption buttons (46 × 48 px, Segoe Fluent Icons glyphs) and drops Avalonia's title text and full-screen button.
- Hit-testing comes from `WindowDecorationProperties.ElementRole`: the toolbar background is `TitleBar`, toolbar buttons are `User`, and the caption buttons are `MinimizeButton` / `MaximizeButton` / `CloseButton`.
- The About window uses the same decorations with only the close button visible, and supplies its own title in the draggable title-bar area.
- **Verified** by sending `WM_NCHITTEST` to the running window: empty toolbar space and the *yPdf* label → `HTCAPTION`, toolbar buttons → `HTCLIENT`, caption buttons → `HTMINBUTTON` / `HTMAXBUTTON` / `HTCLOSE` (`HTMAXBUTTON` enables the Windows 11 snap layouts flyout).

---

## Virtual file drops (Outlook and ZIP folders)

Behaviour: [ui-design.md § User workflow](ui-design.md#user-workflow).

### Why it needs extra code

Explorer drops real files (`CF_HDROP`), which Avalonia delivers as file paths. Outlook attachments, files inside ZIP folders in Explorer, and some other apps drop **virtual files** instead: a `FileGroupDescriptorW` (names and sizes) plus one `FileContents` entry per file, selected by index and delivered as an `IStream` or memory block. Avalonia's drag & drop API does not expose `FileContents` by index.

### Approach

1. `VirtualFileDropReader` in `YPdf.App/Platform/Windows/` reads virtual files from the native OLE `IDataObject` of a drop: it reads the descriptors, keeps entries ending in `.pdf`, and copies each `FileContents` stream to `%TEMP%\yPdf\<session id>\<file name>`.
2. Copying runs inside the drop handler because the data object is only valid during the drop; loading and rendering the copies then continue async like any other file.
3. Copies are loaded with `SourceDocument.IsTemporaryCopy = true` and the original file name as display name (shown as `Attachment  <name>` on the card).
4. The session's temp folder is deleted when the app closes; leftover folders from crashed sessions are cleaned up on the next start.
5. If a drop contains real file paths, only those are used (Explorer also offers real files as virtual files, so reading both would duplicate them). Non-PDFs are ignored; a drop with no PDFs shows an info toast.

### Getting the native `IDataObject`

Avalonia 12 does not expose the native `IDataObject` publicly. Its drop wrapper (`Avalonia.Win32.OleDataObjectToDataTransferWrapper`) holds it in a private field `_oleDataObject` as a MicroCom proxy; `VirtualFileDropReader` reads that field via reflection, extracts `NativePointer`, and wraps it as a standard COM `IDataObject`. If a future Avalonia version changes the wrapper, the reader safely returns nothing and only real files can be dropped.

- **Verified:** synthetic Outlook-style data object (one PDF, one non-PDF) copies the PDF, ignores the non-PDF, and displays `Attachment  Contract.pdf`.
- **Manual checks remaining:** real Outlook (classic and new), ZIP folders in Explorer, multi-attachment drops, and mixed PDF/non-PDF drops (re-check after every Avalonia upgrade).
