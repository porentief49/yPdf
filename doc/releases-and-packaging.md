# Releases, Packaging & Installer

Part of [yPdf Design & Architecture](README.md). Discussion page for how yPdf is packaged, installed on Windows, versioned, and released.

---

## 1. System footprint & hooks

yPdf is intentionally minimal and **does not hook into Windows**:
- **No registry writes, no shell extensions, no "Open with yPdf" integration, no background services, no scheduled tasks.**
- The only disk locations yPdf writes to at runtime are:
  1. `%APPDATA%\yPdf\settings.json` — window position/size, zoom level, last *Add PDFs* folder, and last signature scale.
  2. `%APPDATA%\yPdf\signature.png` — saved transparent signature image (created when importing a signature in the Page Editor).
  3. `%TEMP%\yPdf\<pid>\` — temporary copies when dropping virtual files from Outlook or ZIP folders (deleted on exit).

---

## 2. Framework-dependent vs. self-contained

| Mode | Unpacked size | Zipped size | User experience on a fresh PC |
|------|---------------|-------------|-------------------------------|
| **Framework-dependent** (`--self-contained false`) | ~30–40 MB *(app + Avalonia + SkiaSharp + `pdfium.dll`)* | ~12–15 MB | If **.NET 10 Desktop Runtime** is missing, launching `yPdf.exe` shows Windows/.NET's built-in prompt (*"Would you like to download it now?"*) linking straight to Microsoft's one-time installer. |
| **Self-contained** (`--self-contained true`) | ~100–120 MB *(includes .NET 10 runtime)* | ~40–50 MB | Runs immediately with zero prerequisites. |

- **Native libraries (`pdfium.dll`, `libSkiaSharp.dll`, `libHarfBuzzSharp.dll`, `av_libglesv2.dll`):** keeping them alongside `yPdf.exe` in a folder (rather than `PublishSingleFile`) avoids extracting native DLLs into `%TEMP%\.net\` on startup and starts faster.
- **Licence requirement:** include a root `LICENSE` file (MIT) and `THIRD-PARTY-NOTICES.md` in the repository and in every release package.

---

## 3. Distribution options (portable vs. modern installer)

| Option | UX & system footprint | Updates | Code signing | Tradeoffs |
|--------|-----------------------|---------|--------------|-----------|
| **Portable `.zip`** *(recommended)* | **Zero hooks, zero installer:** extract anywhere and run `yPdf.exe`. No registry, no Start Menu, no uninstaller needed. | Manual (download new zip) | Works unsigned (SmartScreen *Run anyway* on first launch) or signed | Simplest, cleanest, smallest download (~12–15 MB framework-dependent). |
| **Velopack** *(modern Squirrel successor)* | **Modern & instant:** borderless splash/progress, zero Win95 wizard, installs to `%LocalAppData%\yPdf` (no UAC). | Built-in automatic background updates from GitHub Releases | Works unsigned or signed | Only worth adding if you want Start Menu shortcuts and automatic in-app updates. |
| **MSIX** *(Windows 10/11 native)* | Native Windows 11 single-click modal; sandboxed install & uninstall. | Automatic via `.appinstaller` or Store | **Strictly required** (Windows blocks unsigned MSIX) | Impractical without a paid code-signing cert or Microsoft Store account. |

> **Note:** "Open with yPdf" Explorer integration is **not needed** and will not be added.
---

## 4. Code signing & Windows SmartScreen

- Unsigned `.exe` / installer downloads from GitHub trigger **Windows SmartScreen** ("Windows protected your PC" → *More info → Run anyway*) on other users' machines until enough users run it or it is signed.
- **Options:**
  1. **Start unsigned** (common for small open-source/personal tools; document *More info → Run anyway* in `README.md`).
  2. **SignPath.io** (free code signing for qualifying open-source projects) or **Azure Trusted Signing** (~$10/month).

---

## 5. Versioning & local release script (`release.ps1` + `gh`)

### Single-digit versioning (`v1`, `v2`, `v3`, …)

- Git tags and GitHub Releases use **`v1`, `v2`, `v3`, …** directly.
- Windows PE/assembly metadata (`<Version>` in `.csproj`) requires `Major.Minor.Patch`, so **`vN` maps to `N.0.0`** (e.g. tag `v1` → assembly version `1.0.0`, `v2` → `2.0.0`), passed at publish time via `-p:Version=$N.0.0` with no version bump committed to `main`.
- The package build date is embedded as `ReleaseDate` assembly metadata in `yyyy-MM-dd` format and shown in About. This is the build date, not the later GitHub draft publication date; builds without it show that the release date is unavailable.

### Local `release.ps1` workflow

Running `.\release.ps1` from PowerShell automates building, packaging, and uploading a **Draft** GitHub Release (use `.\release.ps1 -dryrun` to test the build and `.zip` locally without touching Git or GitHub).

1. **Pre-flight checks:** verifies the working tree is clean, you are on `main`, `gh` is authenticated, and fetches tags (`git fetch --tags`).
2. **Verify:** runs `dotnet test src/YPdf.slnx` and `dotnet format src/YPdf.slnx --verify-no-changes`.
3. **Next version:** finds the highest `v<number>` tag (`git tag -l "v*"`) and sets `N = max + 1` (starting at `v1`).
4. **Publish & package:** runs `dotnet publish src/YPdf.App/YPdf.App.csproj -c Release -r win-x64 --self-contained false -p:Version=$N.0.0 -p:ReleaseDate=<build-date>`, copies `LICENSE` and `THIRD-PARTY-NOTICES.md` into the output folder, builds the Velopack installer (`yPdf-v$N-win-Setup.exe`, with Desktop & Start Menu shortcuts and `.NET 10 Desktop` prerequisite check), and also creates a portable zip (`yPdf-v$N-win-x64-portable.zip`).
5. **Upload Draft release:** pushes `main` and creates a **Draft** GitHub Release (`gh release create "v$N" ... --draft --generate-notes`) with both the installer `.exe` and portable `.zip` attached, without pushing the `vN` tag yet, then prints the URL to review and publish (or delete) on GitHub.

---

## 6. Decisions

| # | Question | Options | Decision |
|---|----------|---------|----------|
| 1 | Distribution format | **Velopack installer** (`yPdf-vN-win-Setup.exe`) + portable `.zip` | **Velopack + portable `.zip`** |
| 2 | .NET 10 runtime | **Framework-dependent** (~12–15 MB zip, one-time prompt if missing) / Self-contained (~40–50 MB zip) | **Framework-dependent** |
| 3 | "Open with yPdf" in Explorer | Not needed | **No** |
| 4 | Release mechanism | **Local `release.ps1` + `gh` CLI** (single-digit `vN` tags, no CI needed) | **Local `release.ps1` + `gh`** |
| 5 | Publish immediately vs Draft release | Always create as Draft (publish or delete on GitHub) | **Always Draft** |
| 6 | Code signing | Unsigned for now / SignPath / Azure Trusted Signing | **Unsigned for now** |
