# yPdf

A fast Windows desktop tool to **merge, remove, rearrange, rotate, and mark up PDF pages** by drag & drop.

![yPdf main window](media/screenshot.png)

**Output** sits in the top strip. **Sources** stack below it. Drag pages—or whole documents—from sources into the output, arrange them, and save a new PDF.

---

## Features

### 1. Load source PDFs

- **Drag & drop anywhere** from Windows Explorer, **Outlook** attachments, or **ZIP** folders:
  - Drop on the **source area** to add PDFs at the bottom.
  - Drop directly on the **output strip** to add them *and* insert all their pages at the drop position.
- **File picker & CLI:** click **+ Add PDFs** (`Ctrl+O`) or pass paths on launch (`yPdf.exe a.pdf b.pdf`).
- **Password-protected PDFs:** prompts for a password on open.
- **Non-destructive:** source files are read into memory and never locked or modified on disk.
- **Manage sources:** drag a card's `⠿` handle to reorder (sets **Merge all** order); click `×` to remove a card without removing pages already placed in the output.

### 2. Compose & arrange pages

![Composing and arranging pages](media/compose-and-arrange.png)

- **Drag pages:** click a source page (`Ctrl`+click or `Shift`+click for multi-select) and drag into the output strip.
- **Drag whole documents:** grab a source card by `⠿` and drop it into the output strip to insert all its pages at once.
- **Merge all (`Ctrl+M`):** replace the output with all pages from all loaded sources in card order.
- **Track used pages:** source pages present in the output show **violet bold italic** page numbers; unused pages stay grey.
- **Reorder & copy:** drag pages within the output strip to move them (`Ctrl`+drop to copy).
- **Rotate, duplicate, delete:** select output pages and use the toolbar, shortcuts, or the hover buttons on any output page:
  - Rotate left / right (`Ctrl+L` / `Ctrl+R`)
  - Duplicate (`Ctrl+D`)
  - Delete (`Del`)
- **Split into PDFs:** click **Cut all** to put a cut between every output page (and **Uncut all** to remove them), or click individual scissors to add or remove cuts. Cuts stay in the output after saving and are undoable.
- **Undo & redo:** every change to the output, markups, or source list is undoable (`Ctrl+Z` / `Ctrl+Y` or `Ctrl+Shift+Z`).

### 3. Mark up output pages

Double-click any **output page** to open the Page Editor:

![Page markup editor](media/page-editor.png)

- **Tools:** Select (`V`), Text (`T`), Line (`L`), Arrow (`A`), Box (`R`), Ellipse (`E`), Freehand (`P`), Signature (`S`).
- **Signature:** pick a scanned signature image once (`.png`, `.jpg`, `.bmp`, `.webp`)—white paper backgrounds are automatically made transparent and saved for future sessions (`…` replaces it). Move over the page to preview its exact footprint, click to place (`Esc` cancels), and drag handles to scale proportionally (last size is remembered).
- **Styling:** custom RGB + alpha **Ink** and **Fill** colours, stroke width (`1`–`6 pt`), and standard PDF fonts (**Helvetica**, **Times-Roman**, **Courier**, `6`–`32 pt`, Bold/Italic/Underline).
- **Standard PDF annotations:** markups and signatures are saved as printable PDF annotations (`FPDF_ANNOT_FLAG_PRINT`) and rotate/duplicate along with the page.
- Press `Del` to remove a selected markup, `Ctrl+Z` / `Ctrl+Y` to undo/redo inside the editor, and `Done` or `Esc` to return.

### 4. Preview, zoom & themes

- **Full-size preview:** double-click any **source page** for a read-only preview (`←` / `→` to step pages, `Esc` or click to close).
- **Zoom:** `Ctrl` + mouse wheel, `Ctrl++`, `Ctrl+-`, or `Ctrl+0` (50 %–200 %).
- **Themes:** follows your Windows dark or light mode automatically.

### 5. Save

- Click **Save PDF…** (`Ctrl+S`) to write the composed PDF.
- With cuts, choose a base name and yPdf saves one PDF per segment: for example `report_1.pdf` and `report_2.pdf`. Numbers are zero-padded when needed (`report_01.pdf` through `report_10.pdf`). Existing target files require confirmation; a batch cannot overwrite one of its source files.
- A bottom toast offers **Open** and **Show in folder** for one PDF, or **Show in folder** for a batch. The output stays open so you can keep editing or save another copy.

---

## Keyboard shortcuts

| Shortcut | Action |
|---|---|
| `Ctrl+O` | Add PDFs |
| `Ctrl+M` | Merge all sources into output |
| `Ctrl+A` | Select all pages in the active row |
| `Del` | Delete selected output pages (or selected markup in editor) |
| `Ctrl+D` | Duplicate selected output pages |
| `Ctrl+L` / `Ctrl+R` | Rotate selected output pages left / right |
| `Ctrl+Z` | Undo |
| `Ctrl+Y` / `Ctrl+Shift+Z` | Redo |
| `Ctrl+S` | Save PDF… |
| `Ctrl` + wheel / `Ctrl++` / `Ctrl+-` / `Ctrl+0` | Zoom in / out / reset |
| `Esc` | Clear selection, cancel drag, or close preview/editor |

---

## Install

Download the installer (`yPdf-vN-win-Setup.exe`) or portable zip (`yPdf-vN-win-x64-portable.zip`) from [Releases](https://github.com/porentief49/yPdf/releases).

- **Requirement:** [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows (the installer prompts to install it if missing).
- **SmartScreen:** releases are unsigned; if Windows shows *"Windows protected your PC"*, click **More info → Run anyway**.

---

## Build from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows:

```powershell
.\run.ps1                          # Build Release and launch yPdf
dotnet build src/YPdf.slnx
dotnet test src/YPdf.Tests
.\tools\Generate-Screenshots.ps1   # Regenerate screenshots in media/
```

---

## Licence

MIT — see [LICENSE](LICENSE). Third-party notices are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
