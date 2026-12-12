# Copilot instructions for pdf-x

pdf-x is a C# / .NET 10 / Avalonia desktop app for merging, removing and rearranging
PDF pages by drag & drop.

- **The plan is in `doc/PLAN.md`.** Read it before making changes. It defines the
  goals, architecture (§4), milestones (§5), setup steps (§8) and conventions (§9).
  PLAN.md is being phased out: topics move to `doc/IMPLEMENTATION.md` and `doc/DESIGN.md` one at a time.
- **The implementation strategy is in `doc/IMPLEMENTATION.md`** (so far: thumbnail rendering). For topics covered
  there, it wins over PLAN.md.
- **The UI design is in `doc/DESIGN.md`**, with SVG mockups in `doc/design/`. Follow it for
  all UI work (dark and light themes following the OS, colour tokens, typography, spacing).
- Work one milestone at a time, in order. Tick the checkboxes in `doc/PLAN.md` §5 when items are done.
- Libraries: Avalonia, CommunityToolkit.Mvvm, PDFsharp (read and write PDFs), PDFtoImage (render thumbnails).
  Use only permissively licensed libraries (MIT/Apache/BSD). No iText or other AGPL code.
- `PdfX.Core` has no UI dependencies. PDF library types stay in `PdfX.Core/Impl`.
- The output document is a list of `PageRef` records. The real PDF is only built on save.
- Never block the UI thread. Rendering and file I/O are async.
- If a decision changes, update the document that owns the topic (PLAN, DESIGN or IMPLEMENTATION) in the same change.
