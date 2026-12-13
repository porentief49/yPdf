# Rename Checklist: `pdf-x` / `PdfX` → `yPdf`

Checklist for renaming the application consistently to **yPdf** across code, files, assets, scripts, and documentation.

---

## 1. Naming conventions to apply

| Context | Old | New | Notes |
|---------|-----|-----|-------|
| Display / product / UI name | `pdf-x`, `PdfX` | `yPdf` | Window title, toolbar label, docs, PDF creator metadata |
| Executable / assembly / icon | `pdf-x.exe`, `pdf-x.ico` | `yPdf.exe`, `yPdf.ico` | Or lowercase `ypdf` if preferred for CLI/folders |
| C# namespaces, projects, solution | `PdfX.*`, `PdfX.slnx` | `YPdf.*`, `YPdf.slnx` | PascalCase per .NET naming conventions |
| AppData & Temp folders | `pdf-x` | `yPdf` | `%APPDATA%\yPdf\settings.json`, `%TEMP%\yPdf\` |

---

## 2. Solution, projects, and build/run files

- [x] Rename `src/PdfX.slnx` → `src/YPdf.slnx` and update `<Project Path="..." />` entries
- [x] Rename project directories and `.csproj` files:
  - [x] `src/PdfX.Core/` → `src/YPdf.Core/` (`YPdf.Core.csproj`)
  - [x] `src/PdfX.App/` → `src/YPdf.App/` (`YPdf.App.csproj`)
  - [x] `src/PdfX.Tests/` → `src/YPdf.Tests/` (`YPdf.Tests.csproj`)
- [x] Update `src/YPdf.App/YPdf.App.csproj`:
  - [x] `<ApplicationIcon>Assets\yPdf.ico</ApplicationIcon>`
  - [x] `<AssemblyName>yPdf</AssemblyName>`
  - [x] `<Product>yPdf</Product>`
  - [x] `<ProjectReference Include="..\YPdf.Core\YPdf.Core.csproj" />`
- [x] Update `src/YPdf.Tests/YPdf.Tests.csproj`:
  - [x] `<ProjectReference Include="..\YPdf.Core\YPdf.Core.csproj" />`
- [x] Update `src/YPdf.App/app.manifest`:
  - [x] `<assemblyIdentity version="1.0.0.0" name="YPdf.App.Desktop"/>`
- [x] Update `run.ps1`:
  - [x] `.SYNOPSIS` comment (`Builds yPdf in Release and starts it.`)
  - [x] `$project` path (`src\YPdf.App\YPdf.App.csproj`)
  - [x] `$exe` path (`src\YPdf.App\bin\Release\net10.0\yPdf.exe`)
- [x] Delete old `bin/` and `obj/` folders under `src/PdfX.*` (or clean before renaming) so stale `pdf-x.exe` / `PdfX.*` build outputs do not remain

---

## 3. Assets, XAML, and UI

- [x] Rename `src/YPdf.App/Assets/pdf-x.ico` → `src/YPdf.App/Assets/yPdf.ico`
- [x] Update `src/YPdf.App/Styles/WindowDecorations.axaml`:
  - [x] `x:Key="PdfXWindowDecorations"` → `x:Key="YPdfWindowDecorations"`
- [x] Update `src/YPdf.App/Views/MainWindow.axaml`:
  - [x] `Title="pdf-x"` → `Title="yPdf"`
  - [x] `Icon="/Assets/pdf-x.ico"` → `Icon="/Assets/yPdf.ico"`
  - [x] `WindowDecorationsTheme="{StaticResource PdfXWindowDecorations}"` → `YPdfWindowDecorations`
  - [x] Toolbar `<TextBlock Text="PdfX" FontWeight="SemiBold" />` → `Text="yPdf"`

---

## 4. C# namespaces and XAML bindings

- [x] Replace `namespace PdfX.*` and `using PdfX.*` across all `.cs` files in `YPdf.Core`, `YPdf.App`, and `YPdf.Tests`
- [x] Replace `x:Class="PdfX.App..."` and `xmlns:*="using:PdfX.App..."` across all `.axaml` files:
  - [x] `App.axaml`
  - [x] `Views/MainWindow.axaml`
  - [x] `Views/PasswordDialog.axaml`
  - [x] `Controls/PageThumbnail.axaml`
  - [x] `Styles/AppStyles.axaml`

---

## 5. Runtime strings, paths, metadata, and comments

- [x] `src/YPdf.Core/Impl/PdfSharpComposer.cs`:
  - [x] Temp file prefix: `$"~yPdf-{Guid.NewGuid():N}.tmp"`
  - [x] PDF metadata: `output.Info.Creator = "yPdf";`
- [x] `src/YPdf.Core/Impl/PdfLoader.cs`:
  - [x] Error message: `"The PDF is damaged or uses features yPdf cannot copy: "`
- [x] `src/YPdf.App/Services/Settings.cs`:
  - [x] Settings folder: `Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "yPdf", "settings.json"` *(note: existing `%APPDATA%\pdf-x\settings.json` will not be read unless migrated)*
  - [x] XML doc comment (`%APPDATA%\yPdf\settings.json`)
- [x] `src/YPdf.App/Platform/Windows/VirtualFileDropReader.cs`:
  - [x] Temp root/session folder: `Path.Combine(Path.GetTempPath(), "yPdf")`
  - [x] `IsOwnerAlive` process name check: `process.ProcessName.StartsWith("yPdf", StringComparison.OrdinalIgnoreCase)` (covers both `yPdf` and `YPdf`)
- [x] `src/YPdf.App/ViewModels/SourceCardViewModel.cs`:
  - [x] Tooltip text: `"... yPdf works on a temporary copy."`
- [x] `src/YPdf.Tests/SamplePdf.cs`:
  - [x] Temp test directory: `"yPdf-tests"`
- [x] Update XML doc comments mentioning `pdf-x`:
  - [x] `src/YPdf.Core/Model/SourceDocument.cs`
  - [x] `src/YPdf.Core/Impl/PdfSharpReader.cs`
  - [x] `src/YPdf.Core/Impl/Pdfium/PdfiumNative.cs`

---

## 6. Documentation and mockups

- [ ] `README.md` — title, description, build/run commands (`YPdf.slnx`, `YPdf.App`, `YPdf.Tests`), licence section
- [ ] `THIRD-PARTY-NOTICES.md` — app name and path `src/YPdf.App/Styles/Icons.axaml`
- [ ] `.github/copilot-instructions.md` — title and description
- [ ] `doc/PLAN.md` — title, prose, setup commands (`src/YPdf.slnx`, `src/YPdf.App`, `src/YPdf.Tests`), §3.3 ("Open with yPdf")
- [ ] `doc/DESIGN.md` — title, prose, `*yPdf*` toolbar label, `src/YPdf.App/Assets/yPdf.ico`, §5 decision #5 (update working name to *yPdf* and code prefix to `YPdf`)
- [ ] `doc/IMPLEMENTATION.md` — title, prose, solution/folder tree, namespace/project references, `YPdfWindowDecorations`, `%TEMP%\yPdf\...`
- [ ] `doc/design/main-window-light.svg` & `doc/design/main-window-dark.svg` — toolbar label `PdfX` → `yPdf` (and optionally the sample file path `\\fileserver\projects\pdf-x\`)
- [ ] `doc/design/app-icon-proposals.svg` & `doc/design/app-icon-layers.svg` — update titles/descriptions to `yPdf` (or mark `pdf-x` as historical working name in `app-icon-proposals.svg`)

---

## 7. Repository & external items (optional / out-of-repo)

- [ ] Local sandbox folder / GitHub repository name (`y-pdf` → `yPdf` if desired)
- [ ] Future packaging/installer items tracked in `doc/PLAN.md` §3.3

---

## 8. Verification

- [ ] Search the repo (`grep -i "pdf-\?x"`) to confirm no unintended references remain
- [x] `dotnet build src/YPdf.slnx` succeeds with zero warnings/errors
- [x] `dotnet test src/YPdf.Tests` passes all tests
- [x] `dotnet format src/YPdf.slnx --verify-no-changes` passes
- [ ] `.\run.ps1` launches `yPdf.exe`; verify window title, taskbar/Alt+Tab icon, toolbar `yPdf` label, `%APPDATA%\yPdf\settings.json`, and `%TEMP%\yPdf\`
