# UI & Interaction Design

Part of [yPdf Design & Architecture](README.md). Defines what yPdf is, what it looks like, and how it behaves.
See [visual-language.md](visual-language.md) for colour tokens, typography, shapes, spacing, and icons.

- Mockups live in [`media/`](media/) as SVG files. If an SVG and this text disagree, fix one of them.
- Detail designs §4.1–4.5 are implemented with working defaults and still to be designed visually.
- [Cut marks and multiple-PDF export](split-output.md) includes a visual mockup with slim, upward-pointing scissors and dimmed uncut gaps.

---

## 1. Product

A small, fast Windows desktop tool to **merge, remove and rearrange PDF pages** from several input documents into one output document, with a slick drag-and-drop UI.

### Goals

| # | Goal |
|---|------|
| G1 | Load several PDF documents as sources: file dialog, and drag & drop from Explorer, **Outlook attachments** and other apps |
| G2 | Show every page as a thumbnail |
| G3 | Build an output document by freely arranging pages from any source: add, remove, reorder, duplicate, rotate |
| G4 | Save the result as one or more new PDFs |
| G5 | Simple, clean UI that works mostly by drag & drop, with keyboard shortcuts for power use |

**Non-goals (for now):** editing page *content* (text, annotations, forms, redaction); OCR, compression, encryption and signing; creating PDFs from other formats.

**Ideas for later:** insert blank pages; select page ranges by typing (e.g. `1-3, 7, 10-`); rubber-band selection; a command-line mode for scripted merges.

PDF paths passed on the command line (`yPdf a.pdf b.pdf`) are added as sources at start-up; registering yPdf for "Open with" in Explorer is part of distribution ([README.md § Project status](README.md#project-status)).

### User workflow

1. **Add sources:** drop PDFs anywhere on the window (from Explorer, straight from an Outlook mail, or from a ZIP folder in Explorer), or use *+ Add PDFs*. Dropping them **onto the output row** also inserts all their pages at the insertion marker, so a single drag both loads and places them.
2. **Compose the output:**
   - Drag one or more selected pages (`Ctrl`/`Shift` click) from a source to a position in the output.
   - Drag a whole source by its title bar into the output to insert all its pages there. Dropping it on an empty output is the "remove / reorder pages of one PDF" workflow.
   - *Merge all*: the output becomes all pages of all sources, in source order.
   - Drag inside the output to reorder. An insertion marker shows where the pages land.
   - Add cuts between pages individually or with *Cut all* to split the output into several PDFs.
   - `Del` removes the selected output pages; rotate and duplicate them from the toolbar. Source pages are never changed.
   - Undo / redo (`Ctrl+Z` / `Ctrl+Y`) for every change to the output and to the source list.
3. **Save:** *Save PDF…* / `Ctrl+S` asks for a filename; with cuts, it asks for a base name and writes numbered PDFs (see [split-output.md](split-output.md)).

### Design principles

| # | Principle |
|---|-----------|
| D1 | **Dark and light, design in dark.** The app ships both themes and follows the OS setting. Design work is done in dark; light values derive through the colour tokens in [visual-language.md](visual-language.md). |
| D2 | **Pages are the content.** Page thumbnails stay paper-coloured (white; slightly dimmed in dark) and are the brightest thing on screen. The chrome stays quiet. |
| D3 | **Drag & drop first, buttons second.** Getting pages into the output and arranging them is done by dragging. Buttons and shortcuts cover the rest and make actions discoverable and fast. |
| D4 | **Show the result.** The output row always shows exactly what will be saved, in order. |
| D5 | **One accent colour.** Violet means "selected", "drop here", "used in the output" or "primary action" (*Save PDF…* and the *+ Add PDFs* icon), and is not used for anything else. |
| D6 | **Produce once, not edit a document.** The output is a one-off result, not a document the user keeps working on. It has no name until it is saved, every save asks for a file, and there is no "unsaved changes" state or prompt. |

---

## 2. Main window

Both themes show the same state: four source PDFs loaded, 8 pages in the output, and pages 6 and 7 of `Q3-Report.pdf` being dragged into the output at position 6.

**Dark**

![Main window, dark theme](media/main-window-dark.svg)

*Source: [`media/main-window-dark.svg`](media/main-window-dark.svg)*

**Light**

![Main window, light theme](media/main-window-light.svg)

*Source: [`media/main-window-light.svg`](media/main-window-light.svg). Same layout, only the colours change.*

### Layout

**Every document is one horizontal row of pages.** The output is the single row at the top, and the sources are rows stacked below it. This reads like a "film strip" editor: pages flow from the sources upwards into the output.

| Region | Height | Content |
|--------|--------|---------|
| Toolbar = title bar | 48 px | App icon, app name *yPdf* + page count on the left, all actions, then the Windows caption buttons on the right |
| Output row | ~195 px | The output pages, directly on the window background |
| Divider | 1 px | Full-width line between the output and the sources |
| Sources | fills the rest | One card per source PDF, scrolling vertically down to the bottom edge of the window |

- **No containers around the two areas.** Output toolbar and row sit directly on `Surface.Workspace`; the only cards are the individual source cards.
- **One toolbar = title bar (Windows 11 style).** Caption buttons (46 × 48 px) sit at the top right with native hover/snap-layouts behaviour. Empty toolbar space (including around the 20 px app icon and *yPdf*) is the drag area; double-click maximises/restores; right-click opens the system menu.
- **Grid.** Window margin is 12 px left/right; card content has 12 px padding. Every page strip starts at the same x position so first pages align vertically.
- **Scrolling.** Nothing is ever truncated or summarised (no `+ n pages` tile). Strips scroll horizontally with a 48 px right-edge fade and thin (4 px) Fluent overlaid scroll bars. Sources scroll vertically below the divider. Dragging near strip edges auto-scrolls.

### Output (top)

- **Toolbar:** left has app icon, *yPdf* label, and muted page count (`8 pages`), plus the number of PDFs when cuts exist. Right has grouped borderless icon + label items: *+ Add PDFs*, *Merge all* | *Rotate left*, *Rotate right*, *Duplicate*, *Delete*, *Cut all* (*Uncut all* when all gaps are cut) | *Undo*, *Redo* | **Save PDF…** (primary button) | **?** (About). Disabled items render at 40 % opacity. On narrow windows (min 800 × 500 px; first launch 1280 × 800 px centred), all items except *Save PDF…* collapse to icon-only.
- **Save PDF… (`Ctrl+S`):** always opens the save dialog starting in **Desktop** with filename **`output.pdf`**. Shows `Saving… 42 %` with a spinner on large outputs, then a bottom-centre toast (`✓ Saved output.pdf` with *Open* and *Show in folder* links, auto-hiding after ~6 s). Errors stay until dismissed.
- **Output row:** 104 px wide thumbnails (at 100 % zoom) with bottom-right output position (`PageNumber.Text` on a `Paper`-coloured backing box), centred origin label below (`Q3-Report (1)`, filename end-truncated if needed), four hover action buttons at the top of the page, and a dashed **drop tile** at the end.

### Sources (below)

- **One card per loaded PDF**, stacked with 12 px gap, reorderable by dragging the title bar (`⠿`). Card order is the order *Merge all* uses.
- **Title bar (36 px):** drag handle `⠿`, middle-trimmed folder + semibold file name (or `Attachment  <name>` for Outlook/ZIP drops), `n pages · size` (or `Loading…`), and right-aligned *Remove* (✕, removes the source, not its output pages).
- **Page strip:** 82 px wide thumbnails with bottom-right page numbers. Pages used at least once in the output show their number in ***violet bold italic*** (`PageNumber.Used`); unused pages show regular `PageNumber.Text`.

### Visual states

| State | Look |
|-------|------|
| Selected page | Violet outline (1.5 px, 5 px outside the page) on `Accent.Selection` |
| Page used in output | Page number in violet bold italic; unused in grey |
| Drag in progress | Ghost of up to 2 stacked, tilted thumbnails with a violet count badge |
| Insertion point | 4 px violet vertical bar between pages (or horizontal bar between source cards) |
| Drop tile | Dashed border with `+` circle and *Drop pages here*; lights up in violet when dropping at the end |
| Cut between pages | Slim upward scissors near the bottom of the page, dim when uncut; active cuts also have a stronger dashed line |
| External files over sources | Dashed violet outline around the sources area and *Drop PDFs to add sources* at the bottom; existing cards remain visible |
| Overflowing row | 48 px right-edge fade + overlaid horizontal scroll bar |

---

## 3. Zoom, selection, dragging & keyboard

### Zoom

- `Ctrl` + mouse wheel anywhere over the window zooms all thumbnails together, centred on the page under the cursor. `Ctrl` + `+` / `-` / `0` step or reset to 100 %.
- Range 50–200 % (10 % steps); output thumbnails stay ~1.25× source thumbnails. A centre overlay (`125 %`) fades out after ~1 s. Zoom level is remembered between sessions. See [thumbnails.md](thumbnails.md) for rendering.

### Selection & dragging

- **Selection:** click selects; `Ctrl`+click toggles; `Shift`+click selects range within the same row. Selection lives in one row at a time; empty click or `Esc` clears it.
- **Dragging pages:** source → output **copies**; within output **moves** (`Ctrl`+drop copies). `Esc` cancels. Pages are removed with `Del`, not by dragging out.
- **External PDF drops (Explorer, Outlook, ZIP):** dropping anywhere except the output row adds sources at the end; dropping onto the output row adds sources **and** inserts all their pages at the insertion marker as one undo step. Non-PDFs are ignored; already-loaded files are not duplicated (their existing card scrolls into view and highlights, or their pages are inserted if dropped on the output).

### Undo & shortcuts

Every change to the output and source list is undoable (`Ctrl+Z` / `Ctrl+Y`); selection and zoom are not. History clears on close.

| Keys | Action |
|------|--------|
| `Ctrl+O` | *+ Add PDFs* |
| `Ctrl+M` | *Merge all* |
| `Ctrl+A` | Select all pages in the active row (output if none) |
| `Del` | Remove selected output pages |
| `Ctrl+D` | Duplicate selected output pages |
| `Ctrl+L` / `Ctrl+R` | Rotate selected output pages left / right |
| `Ctrl+Z` / `Ctrl+Y` (`Ctrl+Shift+Z`) | Undo / redo |
| `Ctrl+S` | *Save PDF…* |
| `Ctrl` + wheel, `Ctrl` + `+` / `-` / `0` | Zoom |
| `Esc` | Clear selection or cancel drag |

---

## 4. Detail designs

| # | Topic | File | Status |
|---|-------|------|--------|
| – | Main window overview | [`main-window-dark.svg`](media/main-window-dark.svg), [`main-window-light.svg`](media/main-window-light.svg) | Done |
| 4.1 | Empty state (first launch, no sources) | – | Working default, to design |
| 4.2 | Drag feedback (pages, cards, external drops) | – | Working default, to design |
| 4.3 | Large page preview / editor (double-click a page) | [`page-editor.md`](page-editor.md) | Working default (read-only preview); editor sketched |
| 4.4 | Errors (password prompt, broken/missing files, non-PDF drops, save errors) | – | Working default, to design |
| 4.5 | *Saved* toast and save progress | – | Working default, to design |
| 4.6 | App icon (taskbar, Alt+Tab, Explorer) | [`app-icon.svg`](media/app-icon.svg) | Done |
| 4.7 | About window and toolbar button | [`about-window-dark.svg`](media/about-window-dark.svg) | Done |

Working defaults currently implemented:
- **4.1 Empty state:** output shows only the drop tile; sources area shows a document icon, *Drop PDF files here*, and *or use + Add PDFs (Ctrl+O)*.
- **4.2 Drag feedback:** card drags show the first two pages with a page-count badge; card reordering shows a horizontal violet bar; external file drops over the output show the insertion bar (or light up the drop tile). Over the sources area, a dashed violet outline and a bottom-centred *Drop PDFs to add sources* label indicate that the files will be added as sources, without obscuring the cards. The cue appears for file drags, including virtual files, and disappears on leaving, dropping, or moving to the output; non-PDF files are still ignored on drop. See the [source drop feedback mockup](media/source-drop-feedback.svg).
- **4.3 Page preview:** double-click opens the page over a dark scrim (`Scrim`) with its label below (`3 · Q3-Report (6)`), `←`/`→` navigation within the row, and `Esc`/click to close.
- **4.4 Errors:** password prompt dialog (*Open* / *Cancel*, with inline wrong-password message); error toast for unreadable/missing/save failures; info toast for drops without PDFs.
- **4.5 Toast and progress:** as described in §2.

### 4.6 App icon

![App icon on dark and light backgrounds](media/app-icon-preview.svg)

*Source: [`media/app-icon.svg`](media/app-icon.svg) (shown above on `Surface.Workspace` dark and light).*

Three flat squares stacked with gaps, seen from above at a corner (bottom `#C9CCD8`, middle `#7C74FF → #5146D8`, top `#FFFFFF → #E9EAF1`) with subtle perspective (camera at 6× square size) and a `#1F2633` edge (45 % opacity, `stroke-width` 7.2 in 268-unit space, clamped to ~0.95 px at small sizes) so every layer stays distinct on both dark and light backgrounds. [`src/YPdf.App/Assets/yPdf.ico`](../src/YPdf.App/Assets/yPdf.ico) holds 16–256 px bitmaps; the toolbar uses the vector version in `Styles/AppIcon.axaml`.

Icon exploration and perspective correction studies:

![App icon proposals](media/app-icon-proposals.svg)

![App icon: Layers, perspective correction](media/app-icon-layers.svg)

### 4.7 About window

![About window and toolbar button, dark theme](media/about-window-dark.svg)

The unframed **?** button is the last toolbar action, before the window caption controls. The About window places the app icon on the left and a larger app name, brief description, installed version, and release date (`yyyy-MM-dd`) on the right, with labelled links to the GitHub repository and MIT license below. The release date is the package build date; if it is unavailable, the window says so. The title-bar **×** closes the window; there is no separate Close button. The version and date in the mockup are examples.

---

## 5. Design decisions

| # | Question | Decision |
|---|----------|----------|
| 1 | Output area height | Fixed; follows the zoom level |
| 2 | Zoom scope | One zoom level for all rows; output stays ~1.25× source size |
| 3 | Bookmarks / outlines / internal links | Not in v1; pages only |
| 4 | Multiple outputs / tabs | One output strip; cut marks divide it into multiple saved PDFs |
| 5 | App & code naming | Renamed from working name *pdf-x* to **yPdf**; C# namespaces and projects use the `YPdf` prefix |
| 6 | Persisted settings | Window size/position, zoom level, last *Add PDFs* folder, last signature scale (`%APPDATA%\yPdf\settings.json`), and saved signature (`%APPDATA%\yPdf\signature.png`). Save dialog always defaults to Desktop/`output.pdf` |
| 7 | Windows 11 Mica background | No; dark Mica is lighter than `Surface.Workspace` and reduces card contrast |
| 8 | Duplicate source file added | Ignored; existing card scrolls into view and highlights |
| 9 | Ambiguous origin label for same-named files | Keep short `Name (n)` label; tooltip shows full path |
| 10 | UI language | English only in v1 |
