# yPdf Design & Architecture

Central index for yPdf's product design, visual language, technical architecture, and working rules.
For end-user documentation, see the root [README.md](../README.md).

## Documentation map

| Document | Contents |
|----------|----------|
| **[ui-design.md](ui-design.md)** | Product scope, user workflow, main window layout & mockups, selection/drag/keyboard behaviour, detail designs, and design decisions |
| **[split-output.md](split-output.md)** | *(Proposal)* Cut marks and exporting the output as multiple PDFs |
| **[page-editor.md](page-editor.md)** | *(Draft sketch)* Separate-window page markup editor (text notes, shapes, freehand, PDF annotations) |
| **[visual-language.md](visual-language.md)** | Dark/light colour tokens, typography, shape & spacing, and icon style |
| **[architecture.md](architecture.md)** | Technology stack, licences, solution/project structure, key architectural invariants, code conventions, and known pitfalls |
| **[thumbnails.md](thumbnails.md)** | PDFium render worker, 512 px fixed resolution, 256 MB LRU cache, and measured performance |
| **[windows-integration.md](windows-integration.md)** | Custom Windows 11 title bar (`WindowDrawnDecorations` + `WM_NCHITTEST`) and virtual file drops (Outlook / ZIP) |
| **[releases-and-packaging.md](releases-and-packaging.md)** | Installer options, Explorer "Open with" integration, code signing, single-digit versioning, and release automation |
| [`media/`](media/) | Source SVG mockups and app icon studies |

---

## Project status

| Phase | Status |
|-------|--------|
| 1. Design and architecture | **Done**, except the detail designs in [ui-design.md](ui-design.md#detail-designs) (implemented with working defaults) |
| 2. Implementation | **Done** (2026-12-12); remaining: manual checks in the definition of done below |
| 3. Distribution and packaging | Planned in [releases-and-packaging.md](releases-and-packaging.md): portable framework-dependent `.zip`, local `release.ps1` + `gh` CLI, and `LICENSE` (MIT) |

---

## Working rules

These rules apply to everyone working on yPdf, including AI assistants (referenced from [`.github/copilot-instructions.md`](../.github/copilot-instructions.md)).

- **Read before changing anything:** this hub, [ui-design.md](ui-design.md) / [visual-language.md](visual-language.md) for anything visible or interactive, and [architecture.md](architecture.md) (plus the relevant topic page) for anything technical. Follow them; do not invent alternatives.
- **Each document owns its topic.** Product and UI decisions go to [ui-design.md](ui-design.md) / [visual-language.md](visual-language.md); technical decisions go to [architecture.md](architecture.md), [thumbnails.md](thumbnails.md), or [windows-integration.md](windows-integration.md); process and status live here.
- **Decisions are written down in the same change.** When a decision changes, update the owning document together with the code. Open questions have a working default so work can continue; update the default when a decision is made.
- **Commits:** small, one topic each, imperative message (`Add OutputDocument.Move`). Code and the docs it affects go into the same commit.
- **Design changes** go through the mockups: update the SVGs in [`media/`](media/) and [ui-design.md](ui-design.md) together.

---

## Setup

Prerequisites: .NET 10 SDK on Windows, VS Code with the **C# Dev Kit** extension.

From the repository root in PowerShell:

```powershell
.\run.ps1                                        # Release build + start; optionally followed by PDF paths
dotnet build src/YPdf.slnx
dotnet run --project src/YPdf.App                # optionally followed by PDF paths to add as sources
dotnet test src/YPdf.Tests
dotnet format src/YPdf.slnx --verify-no-changes   # code style per .editorconfig
```

The company-standard `.gitignore`, `.gitattributes`, and `.editorconfig` are kept as-is; shared MSBuild settings live in [`src/Directory.Build.props`](../src/Directory.Build.props).

---

## Definition of done (v1)

- [x] Every behaviour in [ui-design.md](ui-design.md) and [visual-language.md](visual-language.md) works in both dark and light themes, and the window matches the mockups *(verified with a headless UI harness and on the real window)*.
- [ ] Merge 3 PDFs, drop 2 pages, reorder 5 pages and save in **under 30 seconds** of user time *(manual)*.
- [x] Opening a 300-page PDF shows the first thumbnails in under 1 s; the UI never freezes *(~180 ms measured)*.
- [ ] Saved PDFs open correctly in Acrobat, Edge and SumatraPDF *(re-read by PDFsharp in unit tests; viewer checks are manual)*.
- [ ] PDFs can be dropped from Explorer, from an Outlook mail and from a ZIP folder *(Explorer drops and synthetic Outlook data object verified; real Outlook and ZIP drops are manual)*.
- [x] The toolbar works as the title bar: drag, double-click, snap layouts, system menu *(verified via `WM_NCHITTEST`; visual snap-layouts flyout check is manual)*.
- [x] Core logic is covered by unit tests and passes *(35 unit tests)*.
- [x] Technical *To verify* items resolved and recorded.
- [x] Documentation matches what was built.
