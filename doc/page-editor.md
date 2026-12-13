# Page Editor & Markup (Design Sketch)

Part of [yPdf Design & Architecture](README.md). Sketches the design for promoting the double-click page preview ([ui-design.md §4.3](ui-design.md#detail-designs)) into a focused **page markup editor**.

Status: **Draft sketch** (not yet implemented).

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
| **Tools** | **Select** (`V`), **Text** (`T`), **Line** (`L`), **Arrow** (`A`), **Box** (`R`), **Ellipse** (`E`), **Freehand** (`P`) | Defaults to **Select** |
| **Style** | **Ink** (foreground/stroke colour), **Fill** (background colour), **Stroke** (line width), **Font & size** | Defaults: **Black** (`#000000`) ink, **Transparent** fill, **2 pt** stroke (`1` / `2` / `4` / `6 pt`), Windows standard sans-serif font (**Segoe UI** / **Arial**, e.g. 14 pt) |
| **Close** | **Done** (primary button) | Commits markups to the output page and closes the window |

---

## 3. Markup items & interaction

Every markup added to an output page is an independent object stored on that `OutputPage`:

- **Supported types:**
  - `Text` — click to place a text box, type directly inline; drag to move, drag edges/handles to resize width.
  - `Line` / `Arrow` — click-drag from start to end point; endpoints remain draggable after placement.
  - `Box` / `Ellipse` — click-drag bounding rectangle (`Shift` constrains to square/circle); 8-handle resize after placement.
  - `Freehand` — click-drag smooth polyline stroke; selectable, movable, and recolorable after placement.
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

All annotations are flagged with `FPDF_ANNOT_FLAG_PRINT` so they appear both on screen and when printed.

---

## 5. Open questions & things to verify

| # | Topic | Notes |
|---|-------|-------|
| 1 | **PDFium annotation appearance streams** | Verify with a small spike whether `FPDF_SaveAsCopy` generates appearance (`/AP`) streams automatically for `FREETEXT`, `LINE`, `SQUARE`, `CIRCLE`, and `INK`, and test how saved PDFs render in Edge, Acrobat, and SumatraPDF. |
| 2 | **Font embedding for FreeText** | Standard PDF fonts (`Helvetica` / `Arial`) work out of the box for Latin text; verify whether non-ASCII characters (e.g. umlauts, symbols) need an embedded font or WinAnsi encoding. |
| 3 | **Duplicating an output page** | **Decided:** `Ctrl+D` / Duplicate copies all existing markups onto the new page as independent items; subsequent edits or deletions on either page do not affect the other. |
| 4 | **Mockup** | [`page-editor-dark.svg`](media/page-editor-dark.svg) created |
