# yPdf: UI Design

This document defines **what yPdf is, what it looks like and how it behaves**: product scope, UI and interaction.

| Document | Contents |
|----------|----------|
| **DESIGN.md** (this file) | What: product scope, UI, interaction |
| [IMPLEMENTATION.md](IMPLEMENTATION.md) | How it is built: technology, architecture, strategies, code conventions |
| [PLAN.md](PLAN.md) | How the work is done: working rules, phases, setup |

Status: **v1** (2026-12-12). Implemented as described; detail designs §4.1–4.6 are implemented with working defaults and still to be designed.

- Mockups live in [`design/`](design/) as SVG files. Each one is embedded in a section below with its context.
- The SVGs are the visual reference for the Avalonia implementation. If the SVG and this text disagree, fix one of them.
- Colours and sizes are taken directly from the SVGs, so they can be copied into Avalonia resources.

---

## 1. Product

A small, fast desktop tool to **merge, remove and rearrange PDF pages** from several input documents into one
output document, with a slick drag-and-drop UI.

### 1.1 Goals

| # | Goal |
|---|------|
| G1 | Load several PDF documents as sources: file dialog, and drag & drop from Explorer, **Outlook attachments** and other apps |
| G2 | Show every page as a thumbnail |
| G3 | Build an output document by freely arranging pages from any source: add, remove, reorder, duplicate, rotate |
| G4 | Save the result as a new PDF |
| G5 | Simple, clean UI that works mostly by drag & drop, with keyboard shortcuts for power use |

**Non-goals (for now):** editing page *content* (text, annotations, forms, redaction); OCR, compression,
encryption and signing; creating PDFs from other formats.

**Ideas for later:** split one PDF into several outputs; insert blank pages; select page ranges by typing
(e.g. `1-3, 7, 10-`); rubber-band selection; a command-line mode for scripted merges.

PDF paths passed on the command line (`yPdf a.pdf b.pdf`) are added as sources at start-up; registering yPdf for
"Open with" in Explorer is part of distribution (PLAN.md).

### 1.2 User workflow

1. **Add sources:** drop PDFs anywhere on the window (from Explorer, straight from an Outlook mail, or from a ZIP
   folder in Explorer), or use *+ Add PDFs*. Dropping them **onto the output row** also inserts all their pages at
   the insertion marker, so a single drag both loads and places them.
2. **Compose the output:**
   - Drag one or more selected pages (`Ctrl`/`Shift` click) from a source to a position in the output.
   - Drag a whole source by its title bar into the output to insert all its pages there. Dropping it on an empty
     output is the "remove / reorder pages of one PDF" workflow.
   - *Merge all*: the output becomes all pages of all sources, in source order.
   - Drag inside the output to reorder. An insertion marker shows where the pages land.
   - `Del` removes the selected output pages; rotate and duplicate them from the toolbar. Source pages are never changed.
   - Undo / redo (`Ctrl+Z` / `Ctrl+Y`) for every change to the output and to the source list (see §2.6).
3. **Save:** *Save PDF…* / `Ctrl+S` always asks for a file name and writes the new PDF (see D6).

### 1.3 Design principles

| # | Principle |
|---|-----------|
| D1 | **Dark and light, design in dark.** The app ships both themes and follows the OS setting (see §3.1). Design work is done in dark: the main window is shown in both themes (§2), all detail designs (§4) are dark only, and their light version is derived through the colour tokens. |
| D2 | **Pages are the content.** Page thumbnails stay paper-coloured (white; slightly dimmed in dark) and are the brightest thing on screen. The chrome stays quiet. |
| D3 | **Drag & drop first, buttons second.** Getting pages into the output and arranging them is done by dragging. Buttons and shortcuts cover the rest (rotate, duplicate, delete, undo, save) and make actions discoverable and fast. |
| D4 | **Show the result.** The output row always shows exactly what will be saved, in order. |
| D5 | **One accent colour.** Violet means "selected", "drop here", "used in the output" or "primary action" (*Save PDF…* and the *+ Add PDFs* icon), and is not used for anything else. |
| D6 | **Produce once, not edit a document.** The output is a one-off result, not a document the user keeps working on. It has no name until it is saved, every save asks for a file, and there is no "unsaved changes" state or prompt. |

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
| Toolbar = title bar | 48 px | App icon, app name *yPdf* + page count on the left, all actions, then the Windows caption buttons on the right |
| Output row | ~195 px | The output pages, directly on the window background |
| Divider | 1 px | Full-width line between the output and the sources |
| Sources | fills the rest | One card per source PDF, scrolling vertically down to the bottom edge of the window |

**No containers around the two areas.** There is no panel around the output and no panel around the sources.
The output toolbar and row sit directly on the window background (`Surface.Workspace`); the only cards are the
individual source cards. A single full-width divider separates output and sources.

**One toolbar for the whole window.** The output toolbar is the only toolbar. It holds the source actions
(*Add PDFs*, *Merge all*), the page actions and *Save PDF…*. There is no app header and no sources header.

**The toolbar is the title bar.** There is no separate native title bar; the toolbar takes its place (Windows 11 style):
- The Windows **caption buttons** (minimise, maximise/restore, close) sit at the top right, 46 × 48 px each, with
  standard Windows behaviour: hover background, red hover background on close, the snap layouts flyout when hovering
  maximise. The toolbar ends 12 px left of them.
- **Empty toolbar space is the window's drag area**, including the space around *yPdf* and between the button
  groups. Double-click maximises / restores; right-click opens the window's system menu.
- The **app icon** (§4.6, 20 px) sits at the far left, 12 px from the window edge, vertically centred, 10 px before
  the app name *yPdf*. It is part of the drag area and has no click action. Taskbar and Alt+Tab show the icon and
  `yPdf`.
- The toolbar background is the same `Surface.Workspace` as the output area, so the top of the window is one calm
  surface. It does not change colour when the window is inactive; only the caption button glyphs dim.

**Grid.** Space is for pages, not for margins: the window margin is 12 px on the left and right, and content inside
cards has 12 px padding. Every page strip (output and sources)
starts at the same x position, so the first pages line up vertically across the output and all sources.

**Scrolling. Nothing is ever truncated or summarised.** There is no `+ n pages` tile.
- A page strip that is wider than the window scrolls **horizontally**, with its own scroll bar under the row.
  The right edge fades out over 48 px (fully opaque over the last third, so no thin slivers of the next page show)
  to hint that there is more. Page strips are clipped at the inner edge of the card.
- The sources list scrolls **vertically** below the divider when there are more cards than fit. A partly visible
  card at the bottom is normal and hints that there is more. The output toolbar and row never scroll away.
- The output row also scrolls horizontally when it gets long.
- Scroll bars follow the Fluent style: thin (4 px), overlaid, and only shown when the content overflows. The vertical
  scroll bar of the sources list sits inside the 12 px right window margin, so it takes no extra space.
  During a drag, hovering near the left or right end of a strip auto-scrolls it.

### 2.2 Output (top)

- **Toolbar**, left: the app icon, then the app name *yPdf* followed by the output's page count as muted text (`8 pages`). No hint text: the UI
  explains itself through the drop tile and drag feedback.
- **Toolbar**, right, in groups separated by thin dividers. All items are borderless icon + label, except *Save*:
  - *+ Add PDFs* (accent icon, semibold) and *Merge all*:
    - *+ Add PDFs* opens the file dialog. Dropping files anywhere on the window does the same (see §2.6 for drops
      onto the output row).
    - *Merge all* replaces the output with all pages of all sources, in source order (undoable).
  - *Rotate left*, *Rotate right*, *Duplicate*, *Delete*: apply to the selected output pages.
  - *Undo*, *Redo*.
  - **Save PDF…** (the only primary button in the window), at the right end. There is no overflow menu.
  - **Disabled items** are drawn at 40 % opacity: *Merge all* without sources; *Rotate*, *Duplicate*, *Delete*
    without a selection in the output; *Undo* / *Redo* without history; *Save PDF…* with an empty output.
    The mockups show all items enabled for readability (strictly, the shown state has no output selection).
  - **Tooltips** on every toolbar item show its name and shortcut (§2.6).
  - **Narrow windows:** when the labels no longer fit, all toolbar items except *Save PDF…* switch to icon only
    (tooltips still show the name). Minimum window size is 800 × 500 px; the first start opens at 1280 × 800 px,
    centred.
    - *Save PDF…* (`Ctrl+S`) **always** opens the save dialog; there is no "save to the current file".
      The dialog always starts in the user's **Desktop** folder with the file name **`output.pdf`**, every time
      (nothing is remembered). If the file exists, the standard Windows overwrite confirmation appears.
      It is disabled while the output is empty. While saving, the button shows a spinner and `Saving… 42 %` for
      large outputs. After saving, a toast appears at the bottom centre of the window: `✓ Saved output.pdf` with
      *Open* and *Show in folder* links. It hides after ~6 s or on click. The output stays as it is, so it can be
      saved again under another name. Errors use the same toast, with an error icon, and stay until dismissed.
- **Output row** (full width): larger thumbnails (104 px wide) than the sources, because this is where the result is built.
  - **Output position** inside each page, bottom-right corner, exactly like the source page numbers (§2.3):
    Body size, `PageNumber.Text`, with the same hidden backing box.
  - **Origin** centred under each page: source file name and source page number in brackets, `Q3-Report (1)`
    (Caption, `Text.Muted`). If it does not fit the page width, only the file name is shortened with `…` at its end;
    the page number is always shown: `Itinerary_Boston_X… (1)`. The tooltip shows the full path and page.
  - **Hover actions:** hovering over an output page fades in four icon-only round buttons on translucent grey
    backgrounds at the top of the page (*Rotate left*, *Rotate right*, *Duplicate*, *Delete*), acting on that page.
  - A dashed **drop tile** after the last page is always the last item in the row.

### 2.3 Sources (below)

- **One card per loaded PDF**, stacked with a 12 px gap, in the order they were added (reorderable, see below).
  No header above them. The card order is the order *Merge all* uses.
  - **Title bar** (36 px, `Surface.CardHeader`, divider below), from left to right:
    - Drag handle `⠿`. The whole title bar is the drag area for the whole document. What a drop does depends on
      where it lands:
      - **In the output:** inserts all pages of the document at the insertion marker. The drag ghost shows the
        first pages stacked with the page count as badge (`24`). Dropped on an empty output, this is the
        "edit one PDF" workflow: the output becomes a copy of that PDF, ready to remove or reorder pages.
        There is no *Add all* or *Use as base* button; dragging the card does it.
      - **Between source cards:** moves the card to that position in the sources list. A horizontal insertion
        bar between the cards shows where it lands; the list auto-scrolls near its top and bottom edges.
      - Both drops are undoable (`Ctrl+Z`).
    - **Full path** of the file, 12 px: the folder in `Text.Secondary`, the file name in `Text.Primary` semibold.
      No file icon. If the path does not fit, the middle of the folder part is shortened with `…`; the file name
      is never shortened. The tooltip shows the full path.
    - `n pages · size` in `Text.Muted`, 14 px after the path.
    - **Sources without a file on disk** (Outlook attachments, files from a ZIP folder): instead of the folder, a
      muted label `Attachment` is shown before the file name, e.g. `Attachment  Q3-Report.pdf`. The tooltip says
      that the file was dropped from another app and that yPdf works on a temporary copy.
    - Right-aligned: *Remove* (✕, borderless icon button, 24 × 24 px hit area, `Icon` colour; subtle background on
      hover). Removes the source, not its pages in the output.
  - **Page strip** below the title bar, full card width, with thumbnails (82 px wide). There is no label row under
    the pages.
  - **Page number** inside each page, right-aligned in the bottom-right corner (6 px from both edges), Body size (12),
    with no visible box or frame. Its colours are the same in both themes, because the page underneath is always paper.
    - **Hidden backing box:** behind the digits sits a box in exactly the page's paper colour, fully opaque, without
      border (2 px padding, radius 2). On a normal page that corner is blank, so the box is invisible. When the PDF
      has its own page number or other content there, the box covers it and our number stays readable.
    - It is drawn **as part of the page**, i.e. below the dark-theme dimming (§3.1), so it always matches the
      rendered page exactly: pure white in light, the same ~95 % white as the page in dark.
  - **"In output" marker:** the page number of a source page that is used at least once in the output is shown in
    ***violet bold italic*** (`PageNumber.Used`); unused pages show it in regular `PageNumber.Text`. No count. It
    updates live as the output changes. Selection does not change the page number.
- **While a PDF is loading**, its card appears at once with `Loading…` instead of `n pages · size`; pages appear as
  paper-coloured placeholders as soon as the page count is known.
- Source pages are never changed or removed, only copied to the output. A page can be added more than once.

### 2.4 States shown in the mockup

| State | Look |
|-------|------|
| Selected page | Violet outline (1.5 px, 5 px outside the page) on a subtle violet background. The page number does not change |
| Page used in output | Page number in violet bold italic: Q3-Report p1–5, Appendix p1–3. Unused: grey |
| Drag in progress | A ghost of the dragged pages follows the cursor: up to 2 stacked, slightly tilted thumbnails with a violet count badge |
| Insertion point | 4 px violet vertical bar with rounded ends, in the gap where the pages will land. Not shown at the end of the output: there the drop tile lights up instead (next row), because a bar after the last page would point at a gap to a page that does not exist. When reordering source cards, the same bar is horizontal, in the gap between two cards |
| Drop tile | Dashed border tile with a `+` circle and the text *Drop pages here*. While a drag would drop at the end of the output (right of the last page's centre, or anywhere over an empty output), it lights up as the target: violet dashed border (`Accent`, 1.5 px) on `Accent.Selection`, and a filled `Accent` circle with a white `+` |
| Overflowing row | Fade on the right edge, horizontal scroll bar under the row |

### 2.5 Zoom

There is no zoom control on screen. Zoom is done with the keyboard and mouse, like in browsers and Office:

- `Ctrl` + mouse wheel anywhere over the window zooms all thumbnails (output and sources together), centred on the
  page under the cursor. `Ctrl` + `+` / `Ctrl` + `-` do the same in steps; `Ctrl` + `0` resets to 100 %.
- Range 50–200 %, steps of 10 %. Output thumbnails always stay ~1.25× the size of the source thumbnails.
- While zooming, a small overlay shows the level (`125 %`) in the centre of the window and fades out after ~1 s.
- The zoom level is remembered between sessions.
- Thumbnails stay sharp at every zoom level; how they are rendered and cached is in
  [IMPLEMENTATION.md §3](IMPLEMENTATION.md#3-thumbnail-rendering).

### 2.6 Selection, dragging and keyboard

**Selection**
- Click selects a page. `Ctrl`+click adds or removes a page; `Shift`+click selects the range from the last clicked
  page, within the same row.
- A selection always lives in **one row** (the output or one source). Selecting in another row clears the previous
  selection. Clicking empty space or pressing `Esc` clears it.

**Dragging pages**
- Dragging a selected page drags the whole selection; dragging an unselected page selects it and drags only that page.
- From a source into the output: **copies** the pages (sources never change).
- Within the output: **moves** the pages. Holding `Ctrl` while dropping copies them instead (same as in Explorer).
- Dropping anywhere other than the output (or, for source cards, between cards) does nothing. `Esc` cancels a drag.
  Pages are not removed by dragging them out of the output; use `Del`.

**Dropping PDF files from outside** (Explorer, Outlook, ZIP folders)
- **Anywhere except the output row:** the files are added as sources, at the end of the source list.
- **Onto the output row:** the files are added as sources **and** all their pages are inserted into the output at
  the insertion marker, in drop order. While dragging over the output row, the insertion marker shows where they
  will land, exactly as for page drags.
- Either way it is one step for undo: `Ctrl+Z` removes both the new sources and the inserted pages.
- Non-PDF files in a drop are ignored. Files that are already loaded are not added again (§5, question 8); on the
  output row their pages are still inserted, from the existing source.

**Undo** covers every change to the output (add, move, remove, rotate, duplicate, *Merge all*) and to the source
list (add, remove, reorder). Selection and zoom are not undoable. The history is cleared when the app closes.

**Keyboard shortcuts**

| Keys | Action |
|------|--------|
| `Ctrl+O` | *+ Add PDFs* |
| `Ctrl+M` | *Merge all* |
| `Ctrl+A` | Select all pages in the row that has the selection (the output if none) |
| `Del` | Remove the selected output pages |
| `Ctrl+D` | Duplicate the selected output pages (copies are inserted right after them) |
| `Ctrl+L` / `Ctrl+R` | Rotate the selected output pages left / right |
| `Ctrl+Z` / `Ctrl+Y` (also `Ctrl+Shift+Z`) | Undo / redo |
| `Ctrl+S` | *Save PDF…* |
| `Ctrl` + wheel, `Ctrl` + `+` / `-` / `0` | Zoom (§2.5) |
| `Esc` | Clear the selection, or cancel a drag |

---

## 3. Visual language

### 3.1 Theme and colour tokens

The app follows the **OS theme** (Windows: *Settings → Personalization → Colors → Choose your mode*) and switches live when
the OS setting changes. There is no in-app theme setting in v1.

Every colour below is a named token with a dark and a light value. The UI only uses these tokens, never literal
colours; how they become resources is in [IMPLEMENTATION.md §2](IMPLEMENTATION.md#2-architecture).

| Token | Dark | Light | Used for |
|-------|------|-------|----------|
| `Surface.Workspace` | `#0E1015` | `#F3F5F9` | Window content background (output area and behind the source cards) |
| `Surface.Card` | `#1A1D24` / border `#272B35` | `#FFFFFF` / border `#E4E8EF` | Source cards |
| `Surface.CardHeader` | `#1E2129` | `#F8F9FB` | Title bar of a source card |
| `Surface.Hover` | `#232731` | `#E8EBF1` | Hover background of toolbar items, ✕ and caption buttons |
| `Surface.Pressed` | `#2A2E39` | `#DDE1E9` | Pressed background of the same |
| `Divider` | `#252832` | `#EAEDF2` | Output/sources divider, toolbar group separators, card title bar line |
| `ScrollBar` | `#3A3F4D` | `#C9CFDA` | Scroll bar thumbs |
| `Drop.Border` | `#3A3F4D` | `#CDD3DF` | Dashed border of the drop tile |
| `Text.Primary` | `#E8EAF0` | `#1F2633` | Titles, file names |
| `Text.Secondary` | `#C3C8D3` | `#4A5266` | Folder part of a source path |
| `Text.Muted` | `#8D95A8` | `#6E778C` | Metadata: page count, `n pages · size`, origin under output pages, `Attachment` label |
| `Icon` | `#9AA1B3` | `#6A7488` | Monochrome icons |
| `Accent` | `#7C74FF` | `#5B51E5` | Selection outline, insertion bar, drag count badge, lit drop tile (border and `+` circle) |
| `Accent.Text` | `#A29CFF` | `#5146D8` | Violet text and icons (*+ Add PDFs* icon, drop tile `+`) |
| `Accent.Subtle` | `#26234D` | `#EFEEFF` | Icon background in the drop tile |
| `Accent.Selection` | `#1F1C3D` | `#EFEEFF` | Background behind a selected page |
| `Accent.Primary` | `#6258EC → #5146D8` | same | *Save PDF* button |
| `Paper` | `#F2F2F2` | `#FFFFFF` | Page background: placeholder before rendering, backing box behind page numbers. In dark it equals white at the ~95 % page brightness, so placeholder and rendered page match |
| `PageNumber.Text` | `#7A8194` | same | Position inside an output page, page number inside an unused source page (sits on paper in both themes) |
| `PageNumber.Used` | `#5B51E5` | same | Page number inside a source page used in the output |
| `Status.Ok` | `#4CC38A` | `#2F9E6A` | Check icon in the *Saved* toast |
| `Status.Error` | `#F27A75` | `#D9534F` | Error icon in toasts, wrong-password message |
| `Scrim` | `#080A0E` @ 85 % | `#1F2633` @ 80 % | Background behind the large page preview |
| `Overlay.Background` / `Hover` / `Pressed` | `#1E2129` @ 60 % / `#232731` @ 80 % / `#2A2E39` @ 90 % | `#1F2633` @ 60 % / 80 % / 90 % | Translucent grey round backgrounds of hover action buttons on output pages |
| `Shadow` | `#000000` @ 40–55 % | `#1D2A43` @ 8–16 % | Card and page shadows |

Rendered page thumbnails are not recoloured. In light mode they are shown unchanged; in dark mode they are drawn at
~95 % brightness (matching `Paper`), so white pages do not glare.

### 3.2 Typography

Font: **Segoe UI** (the Windows system font).

The app uses exactly **two font sizes**, each with one purpose. Hierarchy within a size comes from weight and
colour (`Text.Primary` / `Text.Secondary` / `Text.Muted` / `Accent.Text`), not from more sizes.

| Role | Size | Weights | Purpose | Used for |
|------|------|---------|---------|----------|
| **Body** | 12 | Regular, Semibold; Bold italic only for "used" page numbers | Everything that controls the app or identifies a document | *yPdf* label (semibold), toolbar labels, *Save PDF…*, page count, source path (file name semibold) and `n pages · size`, drop tile text, toasts, zoom overlay, tooltips, page numbers inside the pages (output and sources) |
| **Caption** | 10 | Regular; Bold for the drag badge | Small labels outside a page thumbnail | Origin under output pages `Q3-Report (1)`, count badge on the drag ghost |

Rules:
- A new text element picks its role by purpose, never by "it needs to be a bit smaller/bigger".
- Semibold marks the important part of a line (button labels, file name). Bold is only used for
  the "used in output" page numbers and the drag badge.
- Text does not scale with the zoom level, including page numbers inside the pages and captions; only thumbnails do.
- There are no headings with a bigger size; *yPdf* is Body semibold, like other labels that matter.
- The two sizes are tokens (`FontSize.Body`, `FontSize.Caption`); the UI never uses a literal font size.

### 3.3 Shape and spacing

| Element | Corner radius |
|---------|---------------|
| Window | 12 |
| Cards | 8 |
| *Save PDF…* button (28 px high) | 7 |
| Toolbar items and the ✕ button (hover background) | 6 |
| Page thumbnails | 2 |

- Base spacing unit: 4 px. All gaps and margins are multiples of 4 (12, 20 …).
- Page thumbnails at 100 % zoom (A4 portrait, 1 : 1.414): **82 × 116 px** in the sources and **104 × 147 px** in the output, with a 20 px gap between pages in both.
  Rows have a fixed height per zoom level. Landscape or odd-sized pages keep their aspect ratio and the row height, so they are wider.
- Window margin left/right: 12 px. Source cards are 180 px high (36 px title bar + page strip) with a 12 px gap.
  Page strips have 12 px inner padding.
- Shadows are soft. Pages have a small drop shadow (`0 2 2.5`, colour `Shadow`) so they lift off the surface.

### 3.4 Icons

Thin, monochrome line icons (1.2–1.5 px stroke, round caps) in `Icon` colour. Save uses the modern "arrow down into a tray" glyph, not a floppy disk. The accent colour is used for icons only when they belong to a selected or primary element.
The icon set used is in [IMPLEMENTATION.md §1](IMPLEMENTATION.md#1-technology).

---

## 4. Detail designs

Each detail gets its own SVG in [`design/`](design/) and its own section here, with the context and rules that the picture alone cannot show.
Detail designs are **dark only** (see D1).

| # | Topic | File | Status |
|---|-------|------|--------|
| – | Main window (overview, see §2) | [`main-window-dark.svg`](design/main-window-dark.svg), [`main-window-light.svg`](design/main-window-light.svg) | Done |
| 4.1 | Empty state (first launch, no sources) | – | Working default, to design |
| 4.2 | Drag feedback: pages, whole document, reordering source cards | – | Working default, to design |
| 4.3 | Large page preview (double-click a page) | – | Working default, to design |
| 4.4 | Errors: password-protected PDFs (prompt), broken or missing files, drops without any PDF, save errors | – | Working default, to design |
| 4.5 | *Saved* toast and save progress | – | Working default, to design |
| 4.6 | App icon (taskbar, Alt+Tab, Explorer) | [`app-icon.svg`](design/app-icon.svg) | Done |

The working defaults that are implemented, until each detail is designed:

- **4.1 Empty state:** the output shows only the drop tile; the sources area shows a document icon, *Drop PDF files
  here* and *or use + Add PDFs (Ctrl+O)*, centred.
- **4.2 Drag feedback:** as in the main window mockup for all drags. Card drags show the card's first two pages with
  the page count as badge. Reordering cards shows a horizontal violet bar between the cards. Files dragged in from
  other apps show the insertion bar over the output row (or light up the drop tile at the end); elsewhere only the
  copy cursor.
- **4.3 Page preview:** double-click opens the page over the window on a dark scrim, as large as fits, with its label
  below (`3 · Q3-Report (6)` for output pages). `←` / `→` show the previous / next page of the same row; `Esc` or a
  click closes it.
- **4.4 Errors:** a password prompt dialog (*Open* / *Cancel*, with "That password is not correct" after a wrong one);
  Cancel adds nothing. Unreadable or missing files and save errors show an error toast that stays until dismissed.
  A drop without any PDF shows an info toast.
- **4.5 Toast and progress:** as described in §2.2.

<!-- Add a row per detail design, and a section 4.x below with the embedded SVG and its notes. -->

### 4.6 App icon

![App icon](design/app-icon.svg)

**Layers:** three flat squares stacked with gaps, seen from above at a corner (bottom `#C9CCD8`, middle the violet
gradient `#7C74FF → #5146D8`, top white `#FFFFFF → #E9EAF1`). The violet square is pulled out to the right: pages
taken from one place and put into another. Drawn with a subtle real perspective (camera at 6 × the square size), so
the far edges are slightly shorter. No shadows: each square stencils a transparent gap (7 of 256 units, at least 1 px
at every size) into the squares below, so the layers stay apart on any background. The artwork fills the icon square
edge to edge (252 of 256 wide), like other taskbar icons. `src/YPdf.App/Assets/yPdf.ico` holds 16, 20, 24, 32, 40,
48, 64, 128 and 256 px, each rendered at its size. The toolbar shows the same icon as vector geometry
(`Styles/AppIcon.axaml`, gap 1 px at 20 px).

How it was chosen: ten proposals, each at 128 px and at the real sizes 48 / 32 / 24 / 16 px on dark and light
backgrounds:

![App icon proposals](design/app-icon-proposals.svg)

Then 9 Layers with the perspective corrected. The first draft (A) used a parallel projection, in which the far edges
look wider than the near ones; E is the result:

![App icon: Layers, perspective correction](design/app-icon-layers.svg)

---

## 5. Open questions

| # | Question | Working default |
|---|----------|-----------------|
| 1 | Output area height: fixed, or make the divider a splitter? | Fixed; the output row height follows the zoom level |
| 2 | Zoom: one zoom level for all rows, or separate for output and sources? | One zoom level (see §2.5). Output thumbnails stay ~1.25× the source size |
| 3 | Keep bookmarks / outlines and internal links of the sources? | Not in v1. Pages only |
| 4 | One output per session, or several (e.g. tabs)? | One output in v1 |
| 5 | Keep the working name *pdf-x*? | Renamed to *yPdf*. Code uses the `YPdf` prefix |
| 6 | What is remembered between sessions? | Window size and position, zoom level, last folder of the *Add PDFs* dialog. Not the save location (always Desktop), the loaded sources or the output (see D6) |
| 7 | Mica (the Windows 11 translucent material) as the window background? | No. Dark Mica is lighter than `Surface.Workspace`, so the source cards would be darker than the background around them and the calm look would get lost. Revisit if the palette changes |
| 8 | The same file added twice? | Not added again: the existing card scrolls into view and briefly highlights |
| 9 | Two sources with the same file name (different folders): the origin label `Q3-Report (1)` is ambiguous | Keep the short label; its tooltip shows the full path |
| 10 | UI language? | English only in v1 |
