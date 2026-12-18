# Page Editor & Markup

Part of [yPdf Design & Architecture](README.md). Describes the focused **page markup editor** opened by double-clicking an output page.

Status: **Implemented** (2026-12-14).

![Page editor, dark theme](media/page-editor-dark.svg)

*Source: [`media/page-editor-dark.svg`](media/page-editor-dark.svg)*

---

## 1. Opening & window layout

- **Trigger:** double-clicking an **output page** opens the Page Editor window. *(Double-clicking a source page remains a read-only preview, since source documents are never modified.)*
- **Separate window:** opens as a standalone, centered window sized to the **maximum screen work area** that **frames tightly around the page's aspect ratio** (48 px toolbar + page scaled proportionally to fit).
- **Minimal chrome:** uses `Surface.Workspace` (`#0E1015`) with no title label, no left/right page navigation buttons, and no minimize/maximize/close caption buttons (`Done` or `Esc` closes it; empty toolbar space drags the window).

---

## 2. Minimal toolbar

One calm 48 px icon-only/compact toolbar at the top, using the colour tokens from [visual-language.md](visual-language.md). Delete (`Del`) and Undo/Redo (`Ctrl+Z` / `Ctrl+Y`) are keyboard-only to keep the toolbar uncluttered:

| Group | Controls | Defaults & behaviour |
|-------|----------|----------------------|
| **Tools** | **Select** (`V`), **Text** (`T`), **Line** (`L`), **Arrow** (`A`), **Box** (`R`), **Ellipse** (`E`), **Freehand** (`P`), **Signature** (`S`) with a **Change…** chevron | Defaults to **Select** |
| **Style** | **Ink** (foreground/stroke colour), **Fill** (background colour + alpha), **Stroke** (line width), **Font & size** | Defaults: **Black** (`#000000`) ink, **Transparent** fill, **2 pt** stroke (`1` / `2` / `4` / `6 pt`), standard PDF text fonts (**Helvetica**, **Times-Roman**, **Courier**, default **Helvetica · 14**, sizes `6`–`32`) |
| **Close** | **Done** (primary button) | Commits markups to the output page and closes the window |

---

## 3. Markup items & interaction

Every markup added to an output page is an independent object stored on that `OutputPage`:

- **Supported types:**
  - `Text` — click to place a text box, type directly inline; drag to move, drag edges/handles to resize width.
  - `Line` / `Arrow` — click-drag from start to end point; endpoints remain draggable after placement.
  - `Box` / `Ellipse` — click-drag bounding rectangle (`Shift` constrains to square/circle); 8-handle resize after placement.
  - `Freehand` — click-drag smooth polyline stroke; selectable, movable, and recolorable after placement.
  - `Signature` — picks a scanned signature image (`.png`/`.jpg`/`.bmp`/`.webp`), removes white/off-white background to alpha, crops transparent margins, and persists it in `%APPDATA%\yPdf\signature.png`. Moving over the page shows a semi-transparent ghost preview at the remembered scale (`LastSignatureWidth`); click to place (`Esc` cancels back to **Select**), drag to move, drag handles to resize proportionally, or click the chevron next to the Signature button to replace the saved signature.
- **Selection & editing after placement:**
  - Clicking any item with the **Select** tool selects it (violet `Accent` outline + resize/endpoint handles).
  - Changing foreground colour, background/fill colour, or font while an item is selected updates that item immediately.
  - Pressing `Del` removes the selected item.
- **Undo / redo integration:**
  - Inside the editor, `Ctrl+Z` / `Ctrl+Y` undoes/redoes individual markup edits.
  - When the editor closes, the net change to the page's markups is recorded as a single undoable step in the main window's `Session`.
- **Coordinates & page rotation:**
  - Markup coordinates are stored normalized (`0.0`–`1.0`) in the page's coordinate space so resizing the window or zooming thumbnails never blurs or misaligns them.
  - Rotating an output page in the main window rotates its markups along with the page.
- **Thumbnail sync:**
  - Output thumbnails in the main window render the page's markups as a lightweight scaled XAML overlay (no PDFium re-render needed).

---

## 4. PDF export (PDFium annotations)

Rather than baking markups into the static PDF content stream, markups are written as **standard PDF annotations** on save via PDFium (`FPDFPage_CreateAnnot` + `FPDFAnnot_*` in `PdfiumWorker`):

| Markup type | PDF annotation subtype | Notes |
|-------------|------------------------|-------|
| `Text` | `FPDF_ANNOT_FREETEXT` | Uses `FPDFAnnot_SetStringValue` (`Contents`), `DA` (default appearance font/colour/size), and `FPDFAnnot_SetColor` (fill) |
| `Line` / `Arrow` | `FPDF_ANNOT_LINE` | Line endpoints (`L`), stroke colour, and `/LE` (`/None` vs `/ClosedArrow`) |
| `Box` | `FPDF_ANNOT_SQUARE` | Rect, stroke colour, optional fill colour (`IC`) |
| `Ellipse` | `FPDF_ANNOT_CIRCLE` | Rect, stroke colour, optional fill colour (`IC`) |
| `Freehand` | `FPDF_ANNOT_INK` | Stroke path (`FPDFAnnot_AddInkStroke`) + stroke colour |
| `Signature` | `FPDF_ANNOT_STAMP` | Embedded BGRA bitmap (`FPDFPageObj_NewImageObj` + `FPDFImageObj_SetBitmap`) with alpha transparency |

All annotations are flagged with `FPDF_ANNOT_FLAG_PRINT` so they appear both on screen and when printed.

---

## 5. Implementation notes & verified PDFium behaviour

| # | Topic | Notes |
|---|-------|-------|
| 1 | **PDFium annotation appearance streams** | **Verified:** `PdfiumAnnotationWriter` creates `FREETEXT`, `LINE`, `SQUARE`, `CIRCLE`, and `INK` annotations with `FPDF_ANNOT_FLAG_PRINT` and writes explicit `/AP` normal appearance streams via `FPDFAnnot_SetAP` for `Line`, `Arrow`, `Box`, `Ellipse`, and `Freehand`. `FreeText` renders visibly from `DA` + `Contents` in PDFium; viewer checks in Edge, Acrobat, and SumatraPDF remain manual. |
| 2 | **Font embedding for FreeText** | **Decided:** offers the three standard PDF text fonts (`Helvetica`, `Times-Roman`, `Courier`, mapped to metric-compatible `Arial`, `Times New Roman`, `Courier New` in the editor UI) so line breaks match without embedding fonts. |
| 3 | **Duplicating an output page** | **Implemented:** `Ctrl+D` / Duplicate copies all existing markups onto the new page as independent items (`OutputPage.Duplicate()`); subsequent edits or deletions on either page do not affect the other. |
| 4 | **Mockup** | [`page-editor-dark.svg`](media/page-editor-dark.svg) |
