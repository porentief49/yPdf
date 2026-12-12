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
| 1. Design and architecture | **In progress.** Main window, interaction, visual language and architecture are done. Six detail designs are still open ([DESIGN.md §4](DESIGN.md#4-detail-designs)); open questions have working defaults ([DESIGN.md §5](DESIGN.md#5-open-questions)) |
| 2. Implementation | Next. One shot, see §3 |
| 3. Distribution and packaging | Later. A separate topic, not planned yet (§3.3) |

No code exists yet.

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
self-contained publish for Windows, "Open with pdf-x" from Explorer (command-line arguments), installer, code signing.

---

## 4. Setup

Prerequisites: .NET 10 SDK (installed), VS Code with the **C# Dev Kit** extension.

The repository root (`pdf-x/`) is already a git repository with the company-standard `.gitignore`, `.gitattributes` and
`.editorconfig`. Do not regenerate or replace them. Run from the repository root, in PowerShell:

```powershell
# 1. Avalonia project templates (once per machine)
dotnet new install Avalonia.Templates

# 2. Projects
dotnet new sln -n PdfX -o src
dotnet new classlib    -n PdfX.Core  -o src/PdfX.Core  -f net10.0
dotnet new avalonia.mvvm -n PdfX.App -o src/PdfX.App
dotnet new xunit       -n PdfX.Tests -o src/PdfX.Tests -f net10.0

# 3. Wire them together
dotnet sln src/PdfX.slnx add src/PdfX.Core src/PdfX.App src/PdfX.Tests
dotnet add src/PdfX.App   reference src/PdfX.Core
dotnet add src/PdfX.Tests reference src/PdfX.Core

# 4. Libraries
dotnet add src/PdfX.Core package PDFsharp
dotnet add src/PdfX.Core package PDFtoImage
# CommunityToolkit.Mvvm is already included by the avalonia.mvvm template

# 5. Bring the template code in line with .editorconfig (brace style, naming, usings)
dotnet format src/PdfX.slnx

# 6. Build and run
dotnet build src/PdfX.slnx
dotnet run --project src/PdfX.App
```

Then:
- Check that `PdfX.App` targets `net10.0` (the template may pick another version). Change
  `<TargetFramework>` if needed.
- Remove the template's demo content.
- Add `src/Directory.Build.props` and set the project properties from
  [IMPLEMENTATION.md §4](IMPLEMENTATION.md#4-code-conventions) (`Nullable`, `EnforceCodeStyleInBuild`;
  `TreatWarningsAsErrors` in Core and Tests).
- Add a short `README.md` (what pdf-x is, how to build and run, links to the docs).
- Known technical pitfalls are in [IMPLEMENTATION.md §5](IMPLEMENTATION.md#5-known-pitfalls) and
  [§3.9](IMPLEMENTATION.md#39-known-pitfalls).

---

## 5. Definition of done

The implementation is done when all of the following hold:

- [ ] Every behaviour in [DESIGN.md](DESIGN.md) §1.2, §2 (including selection, dragging and shortcuts, §2.6) and the
      detail designs in §4 works, in both the dark and the light theme, and the window matches the mockups.
- [ ] Merge 3 PDFs, drop 2 pages, reorder 5 pages and save in **under 30 seconds** of user time.
- [ ] Opening a 300-page PDF shows the first thumbnails in under 1 s; the UI never freezes.
- [ ] Saved PDFs open correctly in Acrobat, Edge and SumatraPDF.
- [ ] PDFs can be dropped from Explorer, from an Outlook mail and from a ZIP folder.
- [ ] The toolbar works as the title bar: drag, double-click, snap layouts, system menu.
- [ ] Core logic is covered by unit tests ([IMPLEMENTATION.md §4](IMPLEMENTATION.md#4-code-conventions)), and they pass.
- [ ] The *To verify* items in IMPLEMENTATION.md are resolved and their results written down.
- [ ] DESIGN.md and IMPLEMENTATION.md describe what was built; open questions show the decision that was taken.

---

## 6. Working with an AI assistant

- **Design work:** *"Change X in the main window; update the SVGs and DESIGN.md."*
- **Implementation:** *"Implement pdf-x following doc/PLAN.md §3.2. Work until the definition of done (§5) is met."*
