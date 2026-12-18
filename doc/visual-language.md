# Visual Language

Part of [yPdf Design & Architecture](README.md). Defines colour tokens, typography, shapes, spacing, and icons.

---

## Theme and colour tokens

The app follows the **OS theme** (Windows: *Settings → Personalization → Colors → Choose your mode*) and switches live when the OS setting changes. There is no in-app theme setting in v1.

Every colour below is a named token with a dark and a light value. The UI only uses these tokens (`DynamicResource` in Avalonia, never literal colours).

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
| `Icon` | `#9AA1B3` | `#6A7488` | Monochrome icons and cut marks; uncut scissors use 65 % opacity |
| `Accent` | `#7C74FF` | `#5B51E5` | Selection outline, insertion bar, drag count badge, lit drop tile (border and `+` circle), source drop outline |
| `Accent.Text` | `#A29CFF` | `#5146D8` | Violet text and icons (*+ Add PDFs* icon, drop tile `+`) |
| `Accent.Subtle` | `#26234D` | `#EFEEFF` | Icon background in the drop tile |
| `Accent.Selection` | `#1F1C3D` | `#EFEEFF` | Background behind a selected page or the source drop label |
| `Accent.Primary` | `#6258EC → #5146D8` | same | *Save PDF* button |
| `Paper` | `#F2F2F2` | `#FFFFFF` | Page background: placeholder before rendering, backing box behind page numbers. In dark it equals white at the ~95 % page brightness, so placeholder and rendered page match |
| `PageNumber.Text` | `#7A8194` | same | Position inside an output page, page number inside an unused source page (sits on paper in both themes) |
| `PageNumber.Used` | `#5B51E5` | same | Page number inside a source page used in the output |
| `Status.Ok` | `#4CC38A` | `#2F9E6A` | Check icon in the *Saved* toast |
| `Status.Error` | `#F27A75` | `#D9534F` | Error icon in toasts, wrong-password message |
| `Scrim` | `#080A0E` @ 85 % | `#1F2633` @ 80 % | Background behind the large page preview |
| `Overlay.Background` / `Hover` / `Pressed` | `#1E2129` @ 60 % / `#232731` @ 80 % / `#2A2E39` @ 90 % | `#1F2633` @ 60 % / 80 % / 90 % | Translucent grey round backgrounds of hover action buttons on output pages |
| `Shadow` | `#000000` @ 40–55 % | `#1D2A43` @ 8–16 % | Card and page shadows |

Rendered page thumbnails are not recoloured. In light mode they are shown unchanged; in dark mode they are drawn at ~95 % brightness (matching `Paper`), so white pages do not glare.

---

## Typography

Font: **Segoe UI** (the Windows system font).

The app uses **two main font sizes**, each with one purpose. Hierarchy within a size comes from weight and colour (`Text.Primary` / `Text.Secondary` / `Text.Muted` / `Accent.Text`). The About window app name is the one larger-size exception.

| Role | Size | Weights | Purpose | Used for |
|------|------|---------|---------|----------|
| **Body** | 12 | Regular, Semibold; Bold italic only for "used" page numbers | Everything that controls the app or identifies a document | *yPdf* label (semibold), toolbar labels, *Save PDF…*, page count, source path (file name semibold) and `n pages · size`, drop tile text, toasts, zoom overlay, tooltips, page numbers inside the pages (output and sources) |
| **Caption** | 10 | Regular; Bold for the drag badge | Small labels outside a page thumbnail | Origin under output pages `Q3-Report (1)`, count badge on the drag ghost |
| **About title** | 18 | Semibold | App name in the About window | *yPdf* |

Rules:
- A new text element picks its role by purpose, never by "it needs to be a bit smaller/bigger".
- Semibold marks the important part of a line (button labels, file name). Bold is only used for the "used in output" page numbers and the drag badge.
- Text does not scale with the zoom level, including page numbers inside the pages and captions; only thumbnails do.
- The toolbar *yPdf* label is Body semibold; only the About window uses the larger app name.
- The sizes are tokens (`FontSize.Body`, `FontSize.Caption`, `FontSize.AboutTitle`); the UI never uses a literal font size.

---

## Shape and spacing

| Element | Corner radius |
|---------|---------------|
| Window | 12 |
| Cards | 8 |
| *Save PDF…* button (28 px high) | 7 |
| Toolbar items and the ✕ button (hover background) | 6 |
| Page thumbnails | 2 |

- Base spacing unit: 4 px. All gaps and margins are multiples of 4 (12, 20 …).
- Page thumbnails at 100 % zoom (A4 portrait, 1 : 1.414): **82 × 116 px** in the sources and **104 × 147 px** in the output, with a 20 px source gap and a 28 px output gap. Rows have a fixed height per zoom level. Landscape or odd-sized pages keep their aspect ratio and the row height, so they are wider.
- Window margin left/right: 12 px. Source cards are 180 px high (36 px title bar + page strip) with a 12 px gap. Page strips have 12 px inner padding.
- Shadows are soft. Pages have a small drop shadow (`0 2 2.5`, colour `Shadow`) so they lift off the surface.

---

## Icons

Thin, monochrome line icons (1.2–1.5 px stroke, round caps) from **Fluent System Icons** (MIT) in `Icon` colour. Save uses the modern "arrow down into a tray" glyph, not a floppy disk. The accent colour is used for icons only when they belong to a selected or primary element.
