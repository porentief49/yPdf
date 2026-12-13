# yPdf

A fast, lightweight Windows desktop tool to **merge, remove, and rearrange PDF pages** by drag & drop.

![yPdf main window](media/screenshot.png)

yPdf works like a film-strip editor: your **output document** is the row at the top, and your **source PDFs** sit stacked below it. Drag pages—or whole documents—up into the output, arrange them, and save a new PDF.

---

## Walkthrough

### 1. Add source PDFs

- **Drag & drop** one or more PDFs anywhere onto the window from Windows Explorer, directly from **Outlook** emails, or from inside **ZIP folders**.
  - Dropping files onto the **source area** loads them as sources at the bottom.
  - Dropping files directly onto the **output row** loads them as sources *and* inserts all their pages at the drop position.
- Click **+ Add PDFs** (`Ctrl+O`) to pick files via the file dialog.
- Pass PDF paths on the command line when launching: `yPdf.exe a.pdf b.pdf`.
- Password-protected PDFs prompt for a password when opened. Source files are never modified or locked on disk.

### 2. Compose your output

- **Drag individual pages:** click a page in a source card (use `Ctrl`+click or `Shift`+click to select multiple) and drag them into the output row. An insertion bar shows exactly where they will land.
- **Drag a whole document:** grab a source card by its title bar (`⠿`) and drag it into the output row to insert all of its pages at once.
- **Merge all:** click **Merge all** (`Ctrl+M`) to replace the output with all pages of all loaded sources in card order.
- **Reorder sources:** drag a source card's title bar (`⠿`) up or down between other cards to change their order.
- **Track what's used:** source pages that appear in the output show their page number in **violet bold italic**; unused pages stay grey.

### 3. Arrange, edit, and preview pages

- **Reorder:** drag pages within the output row to move them (hold `Ctrl` while dropping to copy instead).
- **Rotate, duplicate, or remove:** select one or more output pages and use the toolbar buttons—or hover over any output page for quick action buttons:
  - **Rotate left / right** (`Ctrl+L` / `Ctrl+R`)
  - **Duplicate** (`Ctrl+D`)
  - **Delete** (`Del`)
- **Full-size preview:** double-click any page (in the output or a source) to open a large preview. Use `←` / `→` to step through pages in that row, or press `Esc` / click to close.
- **Undo & redo:** every change to the output or source list can be undone (`Ctrl+Z`) and redone (`Ctrl+Y` / `Ctrl+Shift+Z`).

### 4. Zoom and themes

- **Zoom:** hold `Ctrl` and scroll the mouse wheel anywhere over the window (or press `Ctrl++`, `Ctrl+-`, `Ctrl+0`) to scale thumbnails between 50 % and 200 %.
- **Dark & light themes:** yPdf automatically follows your Windows light/dark mode setting.

### 5. Save

- Click **Save PDF…** (`Ctrl+S`) to choose a destination file and write your new PDF.
- When saving completes, a notification at the bottom lets you **Open** the PDF or **Show in folder** right away. Your output stays open so you can keep editing or save another copy.

---

## Keyboard shortcuts

| Shortcut | Action |
|----------|--------|
| `Ctrl+O` | Add PDFs |
| `Ctrl+M` | Merge all sources into output |
| `Ctrl+A` | Select all pages in the active row |
| `Del` | Remove selected output pages |
| `Ctrl+D` | Duplicate selected output pages |
| `Ctrl+L` / `Ctrl+R` | Rotate selected output pages left / right |
| `Ctrl+Z` | Undo |
| `Ctrl+Y` / `Ctrl+Shift+Z` | Redo |
| `Ctrl+S` | Save PDF… |
| `Ctrl` + wheel / `Ctrl++` / `Ctrl+-` / `Ctrl+0` | Zoom in / out / reset |
| `Esc` | Clear selection or cancel drag |

---

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows:

```powershell
.\run.ps1                          # Build Release and launch yPdf
dotnet build src/YPdf.slnx
dotnet test src/YPdf.Tests
```

---

## Licence

yPdf uses PDFsharp 6.5 (AGPL-3.0) and is therefore distributed under the **AGPL-3.0** as well.
Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
