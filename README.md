# pdf-x

A small, fast Windows desktop tool to **merge, remove and rearrange PDF pages** by drag & drop.
Drop PDFs into the window, drag their pages (or whole documents) into the output row, arrange them, and save.

- Dark and light theme, following Windows.
- PDFs can be dropped from Explorer, straight from Outlook mails and from ZIP folders.
- Every change can be undone (`Ctrl+Z`).

## Build and run

Requires the .NET 10 SDK on Windows.

```powershell
.\run.ps1                                    # Release build + start; optionally followed by PDF paths
dotnet build src/PdfX.slnx
dotnet run --project src/PdfX.App            # optionally followed by PDF paths to add as sources
dotnet test src/PdfX.Tests
```

## Documentation

| Document | Contents |
|----------|----------|
| [doc/DESIGN.md](doc/DESIGN.md) | What: product scope, UI, interaction, mockups |
| [doc/IMPLEMENTATION.md](doc/IMPLEMENTATION.md) | How it is built: technology, architecture, strategies, code conventions |
| [doc/PLAN.md](doc/PLAN.md) | How the work is done: working rules, status, definition of done |

## Licence

pdf-x uses PDFsharp 6.5, which is licensed under the AGPL-3.0, so pdf-x is distributed under the AGPL-3.0 as well.
Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
