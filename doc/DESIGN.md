# pdf-x: UI Design

Visual and interaction design for pdf-x. [PLAN.md](PLAN.md) covers goals, architecture and milestones.
This document defines **what the app looks like and how it behaves**.

Status: **Draft v0.1** (2026-12-12)

- Mockups live in [`design/`](design/) as SVG files. Each one is embedded in a section below with its context.
- The SVGs are the visual reference for the Avalonia implementation. If the SVG and this text disagree, fix one of them.
- Colours and sizes are taken directly from the SVGs, so they can be copied into Avalonia resources.

---

## 1. Design principles

| # | Principle |
|---|-----------|
| D1 | **Dark and light, design in dark.** The app ships both themes and follows the OS setting (see §3.1). Design work is done in dark: the main window is shown in both themes (§2), all detail designs (§4) are dark only, and their light version is derived through the colour tokens. |
| D2 | **Pages are the content.** Page thumbnails stay paper-coloured (slightly dimmed white) and are the brightest thing on screen. The chrome stays quiet. |
| D3 | **Drag & drop first, buttons second.** Every action can be done by dragging. Buttons and shortcuts are for discoverability and speed. |
| D4 | **Show the result.** The output panel always shows exactly what will be saved, in order. |
| D6 | **Produce once, not edit a document.** The output is a one-off result, not a document the user keeps working on. It has no name until it is saved, every save asks for a file, and there is no "unsaved changes" state or prompt. |
| D5 | **One accent colour.** Violet means "selected", "drop here" or "primary action", and is not used for anything else. |

---

## 2. Main window

Both themes show the same state: four source PDFs loaded, 8 pages in the output, and pages 6 and 7 of
`Q3-Report.pdf` being dragged into the output at position 6.

**Dark**

![Main window, dark theme](design/main-window-dark.svg)

*Source: [`design/main-window-dark.svg`](design/main-window-dark.svg)*

**Light**

![Main window, light theme](design/main-window-light.svg)

*Source: [`design/main-window-light.svg`](design/main-window-light.svg). Same layout, only the colours change (see §3.1).*

### 2.1 Layout

**Every document is one horizontal row of pages.** The output is the single row at the top, and the sources are
rows stacked below it. This reads like a "film strip" editor: pages flow from the sources upwards into the output.

From top to bottom:

| Region | Height | Content |
|--------|--------|---------|
| Title bar | 33 px | Native window title bar: app icon, `pdf-x`, window controls |
| Output panel | fixed, ~244 px | Panel header with toolbar, then the output row |
| Sources panel | fills the rest | Panel header, then one row per source PDF, scrolling vertically |
| Status bar | 48 px | State, page/source count, contextual hint, zoom |

Work area: 20 px outer margin, 16 px gap between the two panels.

**No app header or toolbar band.** Every action lives in the panel it belongs to: output actions (including *Save*)
in the Output header, source actions (*Add PDFs*, *Merge all*) in the Sources header. This gives the page rows the full height.

**Grid.** Every source row has two columns: a fixed **info column** (180 px) on the left and the **page strip** on the right.
All source page strips start at the same x position, so their pages line up vertically.
The output row has no info column and uses the full panel width (see D6).

**Scrolling. Nothing is ever truncated or summarised.** There is no `+ n pages` tile.
- A page strip that is wider than the window scrolls **horizontally**, with its own scroll bar under the row.
  The right edge fades out (~30 px) to hint that there is more.
- The sources list scrolls **vertically** when there are more rows than fit. A partly visible row at the bottom
  is normal and hints that there is more.
- The output row also scrolls horizontally when it gets long. The window never shows a scroll bar for its own content.
- Scroll bars follow the Fluent style: thin, and only shown when the content overflows.
  During a drag, hovering near the left or right end of a strip auto-scrolls it.

### 2.2 Output panel (top)

- **Header:** title *Output* followed by the page count as muted text (`8 pages`). No hint text: the UI explains itself through the drop tile and drag feedback. **Toolbar** on the right: *Rotate left*, *Rotate right*,
  *Duplicate*, *Delete* | *Undo*, *Redo* | **Save PDF…** button (the only primary button in the window) and the
  overflow menu `⋮`. The edit actions apply to the selected output pages.
  - *Save PDF…* (`Ctrl+S`) **always** opens the save dialog; there is no "save to the current file".
    It is disabled while the output is empty. After saving, the status bar shows `Saved <file name>` with
    *Open* and *Show in folder* links. The output stays as it is, so it can be saved again under another name.
  - `⋮` holds the rare actions: *Clear output*, *Remove all sources*, *About*.
- **Output row** (starts at the left edge of the panel, no info column): larger thumbnails (104 px wide) than the sources, because this is where the result is built.
  - Under each page: the **output position** (bold, left) and the **origin** `Q3-Report · p1` (muted, right).
    Nothing is drawn on top of the page, so the real page content stays fully visible.
  - A dashed **drop tile** after the last page is always the last item in the row.

### 2.3 Sources panel (below)

- **Header:** title *Sources* followed by the file count as muted text (`4 files`). On the right: *Merge all* and *+ Add PDFs*.
  - *+ Add PDFs* opens the file dialog. Dropping files anywhere on the window does the same.
  - *Merge all* replaces the output with all pages of all sources, in source order (undoable).
- **One card per loaded PDF**, in the order they were added:
  - Info column: drag handle `⠿` (drags the whole document), PDF icon, file name, `n pages · size`,
    *Add all* (appends all pages to the output) and *Remove* (✕, removes the source, not its pages in the output).
    *Add all* on an empty output is the "edit one PDF" workflow: the output becomes a copy of that PDF, ready to
    remove or reorder pages. There is no separate *Use as base* action.
  - Page strip with thumbnails (82 px wide) and the source page number under each page.
- Source pages are never changed or removed, only copied to the output. A page can be added more than once.

### 2.4 States shown in the mockup

| State | Look |
|-------|------|
| Selected page | Violet outline (1.5 px, 5 px outside the page) on a subtle violet background; page number turns violet and bold |
| Drag in progress | A ghost of the dragged pages follows the cursor: up to 2 stacked, slightly tilted thumbnails with a violet count badge. The status bar says what will happen on release |
| Insertion point | 4 px violet vertical bar with a dot on top, in the gap where the pages will land |
| Drop tile | Dashed border tile with a `+` circle and the text *Drop pages here* |
| Overflowing row | Fade on the right edge, horizontal scroll bar under the row |

---

## 3. Visual language

### 3.1 Theme and colour tokens

The app follows the **OS theme** (Windows: *Settings → Personalization → Colors → Choose your mode*) and switches live when
the OS setting changes. There is no in-app theme setting in v1.

Implementation notes for Avalonia:
- `Application.RequestedThemeVariant="Default"` makes Avalonia follow the OS.
- Every colour below is a resource in a `ResourceDictionary.ThemeDictionaries` with a `Dark` and a `Light` entry.
  Controls only reference tokens via `DynamicResource`, never hex values, so a theme switch needs no code.

| Token | Dark | Light | Used for |
|-------|------|-------|----------|
| `Surface.Chrome` | `#111318` | `#FAFBFD` | Title bar, status bar |
| `Surface.Window` | `#14161C` | `#FFFFFF` | Window background |
| `Surface.Workspace` | `#0E1015` | `#F3F5F9` | Background behind the panels |
| `Surface.Panel` | `#15171D` / border `#23262F` | `#FFFFFF` / border `#E1E5ED` | Source and output panels |
| `Surface.Card` | `#1A1D24` / border `#272B35` | `#FFFFFF` / border `#E4E8EF` | Document cards, output toolbar |
| `Surface.Control` | `#1F222A` / border `#2F3340` | `#FFFFFF` / border `#DCE1EA` | Buttons, drop-downs |
| `Divider` | `#252832` | `#EAEDF2` | Lines inside panels and cards |
| `ScrollBar` | `#3A3F4D` | `#C9CFDA` | Scroll bar thumbs |
| `Drop.Border` | `#3A3F4D` | `#CDD3DF` | Dashed border of the drop tile |
| `Text.Primary` | `#E8EAF0` | `#1F2633` | Titles, file names |
| `Text.Secondary` | `#C3C8D3` | `#4A5266` | Title bar text |
| `Text.Muted` | `#8D95A8` | `#6E778C` | Hints, metadata, page numbers |
| `Icon` | `#9AA1B3` | `#6A7488` | Monochrome icons |
| `Accent` | `#7C74FF` | `#5B51E5` | Selection, insertion bar, slider |
| `Accent.Text` | `#A29CFF` | `#5146D8` | Violet text and icons |
| `Accent.Subtle` | `#26234D` | `#EFEEFF` | *Add all* button, icon backgrounds |
| `Accent.Selection` | `#1F1C3D` | `#EFEEFF` | Background behind a selected page |
| `Accent.Primary` | `#6258EC → #5146D8` | same | *Save PDF* button, app icon (gradient) |
| `Paper` | `#F2F3F6` | `#FFFFFF` | Page thumbnail background (placeholder before rendering) |
| `Pdf.Icon` | `#F27A75` on `#3B2024` | `#D9534F` on `#FFEDEC` | PDF file icon |
| `Status.Ok` | `#4CC38A` | `#2F9E6A` | "Ready" dot |
| `Shadow` | `#000000` @ 40–55 % | `#1D2A43` @ 8–16 % | Card and page shadows |

Rendered page thumbnails are shown as they are in both themes. In dark mode they are drawn at ~95 % brightness
(matching `Paper`), so white pages do not glare.

### 3.2 Typography

Font: **Segoe UI** (Windows). On other platforms, Inter, then the system default.

| Use | Size | Weight |
|-----|------|--------|
| Panel title | 15 | Semibold |
| File name | 13 | Semibold |
| Buttons | 12 | Semibold / Regular |
| Panel counts (`8 pages`), status bar | 12 | Regular |
| Metadata, captions, page numbers, toolbar labels | 11 | Regular / Semibold |

### 3.3 Shape and spacing

| Element | Corner radius |
|---------|---------------|
| Window | 12 |
| Panels | 10 |
| Cards | 8 |
| Buttons (28 px high), primary button | 7 |
| Toolbar buttons, small icon buttons | 5–6 |
| Page thumbnails | 2–3 |

- Base spacing unit: 4 px. Common gaps are 8, 12, 16 and 20 px.
- Page thumbnails at 100 % zoom (A4 portrait, 1 : 1.414): **82 × 116 px** in the sources (20 px gap) and **104 × 147 px** in the output (19 px gap).
  Rows have a fixed height per zoom level. Landscape or odd-sized pages keep their aspect ratio and the row height, so they are wider.
- Info column: 180 px wide, separated from the page strip by a vertical divider. Source rows are 162 px high with a 10 px gap.
- Shadows are soft. Pages have a small drop shadow (`0 2 2.5`, colour `Shadow`) so they lift off the surface.

### 3.4 Icons

Thin, monochrome line icons (1.2–1.5 px stroke, round caps) in `Icon` colour. Save uses the modern "arrow down into a tray" glyph, not a floppy disk. The accent colour is used for icons only when they belong to a selected or primary element.
For the implementation, use **Fluent System Icons** (MIT) to match this style.

---

## 4. Detail designs

Each detail gets its own SVG in [`design/`](design/) and its own section here, with the context and rules that the picture alone cannot show.
Detail designs are **dark only** (see D1).

| # | Topic | File | Status |
|---|-------|------|--------|
| – | Main window (overview, see §2) | [`main-window-dark.svg`](design/main-window-dark.svg), [`main-window-light.svg`](design/main-window-light.svg) | Draft |

<!-- Add a row per detail design, and a section 4.x below with the embedded SVG and its notes. -->

---

## 5. Open design questions

| # | Question | Working default |
|---|----------|-----------------|
| 1 | Output panel height: fixed, or a splitter between output and sources? | Splitter, default height as in the mockup; the output row grows with the zoom level |
| 2 | Should source pages that are already in the output be marked (e.g. a small badge with the count)? | No in v1. Worth trying in a detail design |
| 3 | Which file name and folder does the save dialog suggest? | Folder of the last save (else the first source). Name: the first source's name for a single source (`Q3-Report-edited.pdf`), otherwise `merged.pdf` |
| 4 | Zoom: one zoom level for all rows, or separate for output and sources? | One zoom level, in the status bar. Output thumbnails stay ~1.25× the source size |
