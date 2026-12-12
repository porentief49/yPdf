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
| D5 | **One accent colour.** Violet means "selected", "drop here" or "primary action", and is not used for anything else. |

---

## 2. Main window

Both themes show the same state: two source PDFs loaded, 8 pages in the output, one page selected, a drag in progress.

**Dark**

![Main window, dark theme](design/main-window-dark.svg)

*Source: [`design/main-window-dark.svg`](design/main-window-dark.svg)*

**Light**

![Main window, light theme](design/main-window-light.svg)

*Source: [`design/main-window-light.svg`](design/main-window-light.svg). Same layout, only the colours change (see §3.1).*

### 2.1 Layout

From top to bottom:

| Region | Height | Content |
|--------|--------|---------|
| Title bar | 33 px | App icon, name, window controls |
| Header | 76 px | Logo and name, global actions (*Add PDFs*, *Merge all*, *Use as base*), primary *Save PDF* split button, overflow menu `⋮` |
| Work area | fills the rest | Two panels side by side, 20 px outer margin, 16 px gap |
| Status bar | 48 px | State, page/document count, contextual hint, shortcut hint |

The work area is split into the **Source PDFs** panel (left, ~47 %) and the **Output document** panel (right, ~53 %).
The output panel is wider because it is where the user spends most of their time.

### 2.2 Source PDFs panel (left)

- Header: title, subtitle hint, a chip with the number of loaded files.
- One **document card** per loaded PDF:
  - Collapse chevron, PDF icon, file name, `n pages · size`.
  - Card actions: *Add all pages to output* (≡) and *Remove from sources* (✕).
  - Thumbnail grid with the page number under each page.
  - When pages are hidden for space, a `+ n pages` tile is shown.
- Pages in the source panel are never changed or removed, only copied to the output.

### 2.3 Output document panel (right)

- Header: title, subtitle hint, output file name drop-down (`Output.pdf ▾`), page count chip.
- **Toolbar:** *Add selection*, *Select all*, *Duplicate*, *Delete*, *Undo*, *Redo*, and a zoom slider on the right.
- **Page grid**, labelled *PAGE ORDER*:
  - Each page shows a **source label strip** at the top (e.g. `Q3-Report`, `Appendix`) so the origin of every page is clear.
  - A **page number pill** in the bottom-right corner shows the position in the output.
  - A dashed **drop tile** after the last page invites adding more pages.

### 2.4 States shown in the mockup

| State | Look |
|-------|------|
| Selected page | Violet outline (1.5 px) around the page with a subtle violet background, violet page number pill |
| Drag in progress | Selected page shows a `+` badge (copy) at its top-right corner |
| Insertion point | 4 px violet vertical bar with a dot on top, between the two pages where the drop will land |
| Empty drop target | Dashed border tile with a `+` circle and two lines of hint text |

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
| `Surface.Window` | `#14161C` | `#FFFFFF` | Header, window background |
| `Surface.Workspace` | `#0E1015` | `#F3F5F9` | Background behind the panels |
| `Surface.Panel` | `#15171D` / border `#23262F` | `#FFFFFF` / border `#E1E5ED` | Source and output panels |
| `Surface.Card` | `#1A1D24` / border `#272B35` | `#FFFFFF` / border `#E4E8EF` | Document cards, output toolbar |
| `Surface.Control` | `#1F222A` / border `#2F3340` | `#FFFFFF` / border `#DCE1EA` | Buttons, drop-downs |
| `Surface.PageStrip` | `#262A34` | `#F5F6F9` | Source label strip on output pages |
| `Surface.Pill` | `#2A2E39` | `#ECEEF3` | Page number pill, count chip |
| `Divider` | `#252832` | `#EAEDF2` | Lines inside panels and cards |
| `Text.Primary` | `#E8EAF0` | `#1F2633` | Titles, file names |
| `Text.Secondary` | `#C3C8D3` | `#4A5266` | Title bar text |
| `Text.Muted` | `#8D95A8` | `#6E778C` | Hints, metadata, page numbers |
| `Icon` | `#9AA1B3` | `#6A7488` | Monochrome icons |
| `Accent` | `#7C74FF` | `#5B51E5` | Selection, insertion bar, slider |
| `Accent.Text` | `#A29CFF` | `#5146D8` | Violet text and icons |
| `Accent.Subtle` | `#26234D` | `#EFEEFF` | Chips and icon backgrounds |
| `Accent.Selection` | `#1F1C3D` | `#EFEEFF` | Background behind a selected page |
| `Accent.Primary` | `#6258EC → #5146D8` | same | *Save PDF* button, logo (gradient) |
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
| App name | 19 | Bold |
| Panel title | 15 | Semibold |
| File name, buttons | 13 | Semibold / Regular |
| Subtitles, status bar | 12 | Regular |
| Metadata, captions, page numbers, toolbar labels | 11 | Regular / Semibold |
| Section label (`PAGE ORDER`) | 11 | Semibold, uppercase, letter spacing 0.4 |

### 3.3 Shape and spacing

| Element | Corner radius |
|---------|---------------|
| Window | 12 |
| Panels | 10 |
| Cards, buttons, primary button | 8–9 |
| Toolbar buttons, small icon buttons | 5–6 |
| Chips and pills | fully rounded |
| Page thumbnails | 2–3 |

- Base spacing unit: 4 px. Common gaps are 8, 12, 16 and 20 px.
- Page thumbnails use the A4 aspect ratio (1 : 1.414). At 100 % zoom they are 91 × 129 px in the source panel and 105 × 146 px in the output panel.
- Shadows are soft. Pages have a small drop shadow (`0 2 2.5`, colour `Shadow`) so they lift off the surface.

### 3.4 Icons

Thin, monochrome line icons (1.2–1.5 px stroke, round caps) in `Icon` colour. The accent colour is used for icons only when they belong to a selected or primary element.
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
| 1 | Should the source panel show all pages, or truncate long documents with a `+ n pages` tile? | Show all pages in a virtualized grid. The `+ n` tile in the mockup is only a placeholder |
| 2 | Split layout: fixed ratio or user-resizable splitter? | Resizable splitter, default ~47 / 53 |
| 3 | Do the source label strips on output pages stay visible all the time? | Yes. Possibly a toggle later |
