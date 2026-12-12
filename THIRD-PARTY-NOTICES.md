# Third-party notices

pdf-x uses the following components.

| Component | Licence | Used for |
|-----------|---------|----------|
| [Avalonia UI](https://avaloniaui.net) 12 | MIT | User interface |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MIT | View models |
| [PDFsharp](https://docs.pdfsharp.net) 6.5 | AGPL-3.0 | Reading PDFs and writing the output PDF |
| [PDFium](https://pdfium.googlesource.com/pdfium/) via [bblanchon/pdfium-binaries](https://github.com/bblanchon/pdfium-binaries) (`bblanchon.PDFium.Win32`) | BSD-3-Clause and Apache-2.0 (PDFium), MIT (packaging) | Rendering page thumbnails |
| [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) | MIT, Copyright (c) 2020 Microsoft Corporation | Toolbar and UI icons (path data in `src/PdfX.App/Styles/Icons.axaml`) |
| [System.Security.Cryptography.Pkcs](https://github.com/dotnet/runtime) | MIT | Pinned to a current version (dependency of PDFsharp) |
