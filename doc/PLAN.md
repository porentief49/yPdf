# pdf-x: Plan

How the work on pdf-x is done: working rules, phases, setup and definition of done.
This file contains **no product or technical content**; that lives in the documents below.

| Document | Contents |
|----------|----------|
| [DESIGN.md](DESIGN.md) | What: product scope, UI, interaction |
| [IMPLEMENTATION.md](IMPLEMENTATION.md) | How it is built: technology, architecture, strategies, code conventions |
| **PLAN.md** (this file) | How the work is done: working rules, phases, setup |

---

## 1. Status

| Phase | Status |
|-------|--------|
| 1. Design and architecture | **Done**, except the detail designs ([DESIGN.md §4](DESIGN.md#4-detail-designs)): they are implemented with working defaults and still to be designed |
| 2. Implementation | **Done** (2026-12-12). Remaining: the manual checks open in the definition of done (§5) |
| 3. Distribution and packaging | Later. A separate topic, not planned yet (§3.3) |

---

## 2. Working rules

These rules apply to everyone working on pdf-x, including AI assistants (GitHub Copilot, Claude, …).
[`.github/copilot-instructions.md`](../.github/copilot-instructions.md) only points here.

- **Read before changing anything:** this file, [DESIGN.md](DESIGN.md) for anything visible or interactive,
  and [IMPLEMENTATION.md](IMPLEMENTATION.md) for anything technical. Follow them; do not invent alternatives.
- **Each document owns its topic.** Product and UI decisions go to DESIGN.md, technical decisions to
  IMPLEMENTATION.md, process and status to PLAN.md. Never put content into this file.
- **Decisions are written down in the same change.** If a decision changes, update the document that owns the topic
  together with the code. Open questions have a working default, so work can continue; change the default when a
  decision is made.
- **Commits:** small, one topic each, imperative message (`Add OutputDocument.Move`). Code and the docs it affects
  go into the same commit.
- **Design changes** go through the mockups: change the SVGs in [`design/`](design/) and DESIGN.md together.

---

## 3. Phases

### 3.1 Design and architecture

- The main window and the visual language are designed ([DESIGN.md §2–3](DESIGN.md#2-main-window)).
- The architecture and the thumbnail strategy are written down ([IMPLEMENTATION.md](IMPLEMENTATION.md)).
- Remaining: the detail designs listed in [DESIGN.md §4](DESIGN.md#4-detail-designs).
  Implementation can start before they are done; open details are built from their working defaults and
  refined afterwards.

### 3.2 Implementation (one shot)

The whole app as described in DESIGN.md and IMPLEMENTATION.md is built in one go. There are no intermediate
milestones or partial releases.

1. **Set up** the solution (§4).
2. **Build** everything in DESIGN.md (§1.2 workflow, §2 main window, §3 visual language, §4 detail designs) with the
   architecture and strategies in IMPLEMENTATION.md. Keep the build green and the tests passing throughout.
3. **Verify** against the definition of done (§5). Resolve the *To verify* items in IMPLEMENTATION.md and write the
   results there.
4. **Update the docs** so they describe what was built, and set the status in §1.

### 3.3 Distribution and packaging (later)

Not part of the implementation. Planned separately once the app is done. Topics to plan then:
self-contained publish for Windows, "Open with pdf-x" from Explorer (pdf-x already accepts PDF paths on the command
line), installer, code signing, and a `LICENSE` file with the AGPL-3.0 (pdf-x must be distributed under the AGPL
because of PDFsharp 6.5, see [IMPLEMENTATION.md §1](IMPLEMENTATION.md#1-technology)).

---

## 4. Setup

Prerequisites: .NET 10 SDK on Windows, VS Code with the **C# Dev Kit** extension.

The solution exists (`src/PdfX.slnx`). From the repository root, in PowerShell:

```powershell
.\run.ps1                                    # Release build + start; optionally followed by PDF paths
dotnet build src/PdfX.slnx
dotnet run --project src/PdfX.App            # optionally followed by PDF paths to add as sources
dotnet test src/PdfX.Tests
dotnet format src/PdfX.slnx --verify-no-changes   # code style per .editorconfig
```

How the solution was created (for reference): `dotnet new` for the three projects (`classlib`, `avalonia.mvvm`,
`xunit`), project references, the packages from [IMPLEMENTATION.md §1](IMPLEMENTATION.md#1-technology),
`src/Directory.Build.props` with the shared settings from [IMPLEMENTATION.md §4](IMPLEMENTATION.md#4-code-conventions),
and `dotnet format`. The company-standard `.gitignore`, `.gitattributes` and `.editorconfig` were kept as they are.
Known technical pitfalls are in [IMPLEMENTATION.md §5](IMPLEMENTATION.md#5-known-pitfalls) and
[§3.9](IMPLEMENTATION.md#39-known-pitfalls).

---

## 5. Definition of done

The implementation is done when all of the following hold. Checked items were verified on 2026-12-12; how is noted.

- [x] Every behaviour in [DESIGN.md](DESIGN.md) §1.2, §2 (including selection, dragging and shortcuts, §2.6) and the
      working defaults of §4 works, in both the dark and the light theme, and the window matches the mockups.
      *Verified with a headless UI harness (simulated mouse and keyboard, 39 checks, screenshots in both themes) and on
      the real window.*
- [ ] Merge 3 PDFs, drop 2 pages, reorder 5 pages and save in **under 30 seconds** of user time. *Manual.*
- [x] Opening a 300-page PDF shows the first thumbnails in under 1 s; the UI never freezes. *~180 ms measured.*
- [ ] Saved PDFs open correctly in Acrobat, Edge and SumatraPDF. *Saved files are re-read correctly by PDFsharp in the
      unit tests; opening them in the three viewers is manual.*
- [ ] PDFs can be dropped from Explorer, from an Outlook mail and from a ZIP folder. *Explorer drops and the virtual-
      file reader (with a synthetic Outlook-style data object) are verified; real Outlook and ZIP drops are manual.*
- [x] The toolbar works as the title bar: drag, double-click, snap layouts, system menu. *Verified through
      `WM_NCHITTEST`: caption area, client buttons and the three caption buttons report the right hit-test codes.
      Seeing the snap layouts flyout is a quick manual check.*
- [x] Core logic is covered by unit tests ([IMPLEMENTATION.md §4](IMPLEMENTATION.md#4-code-conventions)), and they pass.
      *41 tests.*
- [x] The *To verify* items in IMPLEMENTATION.md are resolved and their results written down.
- [x] DESIGN.md and IMPLEMENTATION.md describe what was built; open questions show the decision that was taken.

---

## 6. Working with an AI assistant

- **Design work:** *"Change X in the main window; update the SVGs and DESIGN.md."*
- **Implementation:** *"Implement pdf-x following doc/PLAN.md §3.2. Work until the definition of done (§5) is met."*
