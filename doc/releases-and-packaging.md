# Releases, Packaging & Installer

Part of [yPdf Design & Architecture](README.md). Discussion page for how yPdf is packaged, installed on Windows, versioned, and released.

---

## 1. Publishing the .NET 10 / Avalonia app

Before any installer wraps it, the app is published as a self-contained Windows x64 binary so users do not need the .NET 10 runtime installed:

```powershell
dotnet publish src/YPdf.App/YPdf.App.csproj -c Release -r win-x64 --self-contained
```

- **Native dependency (`pdfium.dll`):** comes from `bblanchon.PDFium.Win32` (`runtimes/win-x64/native/pdfium.dll`). If `PublishSingleFile=true` is used, `IncludeNativeLibrariesForSelfExtract=true` is needed (or keep a clean app folder inside the installer, which starts faster and avoids temp-folder extraction).
- **Licence requirement:** because yPdf uses PDFsharp 6.5 (AGPL-3.0), a root `LICENSE` file (AGPL-3.0) and `THIRD-PARTY-NOTICES.md` must be included in the repository and packaged output.

---

## 2. Modern installer options (no Win95 wizards)

Goal: a clean, modern, one-click / minimal-UI Windows install experience, with Start Menu shortcut, clean uninstall, and **"Open with yPdf"** in Explorer's context menu for `.pdf` files (without hijacking the user's default PDF viewer).

| Option | Install UX | Updates | "Open with yPdf" | Code signing | Tradeoffs |
|--------|------------|---------|-------------------|--------------|-----------|
| **Velopack** *(modern Squirrel successor)* | **Modern & instant:** borderless splash / progress (or silent), zero Next→Next→Finish wizard | Built-in automatic background updates from GitHub Releases | Supported via install/uninstall hooks (writes `HKCU` `OpenWithProgids`, no admin needed) | Works unsigned (SmartScreen warning until trusted) or signed | Best fit for GitHub Releases + .NET desktop apps; per-user install (`%LocalAppData%\yPdf`) requires no UAC prompt |
| **MSIX** *(Windows 10/11 native)* | **Native Windows 11 modal:** single *Install* button, clean sandboxed install & uninstall | Automatic via `.appinstaller` file or Microsoft Store | Declarative in `Package.appxmanifest` (`uap:FileTypeAssociation`) | **Strictly required:** Windows refuses to install unsigned MSIX (users would have to manually trust a self-signed cert) | Cleanest OS integration, but practically unusable for outside users without a paid code-signing cert or Microsoft Store account |
| **WiX v5** *(MSI / Burn)* | Standard MSI has dated UI unless suppressed (`/qn`) or wrapped in a custom Avalonia/WPF Burn bootstrapper | Manual or custom | Declarative registry entries in WiX XML | Works unsigned (SmartScreen) or signed | Industry standard for enterprise/per-machine (`Program Files`), but much more boilerplate for a modern UI |
| **Portable `.zip`** *(complement)* | No installer; extract and run `yPdf.exe` | Manual | None (user can still drop files onto `yPdf.exe`) | Same as `.exe` | Great as a secondary download alongside an installer |

### Recommendation
- **Primary installer:** **Velopack** (plus an optional portable `.zip` on the same GitHub Release). It gives a fast, modern one-click experience, per-user install without UAC, easy `HKCU` "Open with yPdf" registration, and seamless GitHub Releases auto-updates later if desired.
- **If you have / get a code-signing cert or Store account:** **MSIX** becomes very attractive because Windows 11's native installer UI and file-association handling are first-class.

---

## 3. Code signing & Windows SmartScreen

- Unsigned `.exe` / installer downloads from GitHub trigger **Windows SmartScreen** ("Windows protected your PC" → *More info → Run anyway*) on other users' machines until enough users run it or it is signed.
- **Options:**
  1. **Start unsigned** (common for small open-source/personal tools; document *More info → Run anyway* in `README.md`).
  2. **SignPath.io** (free code signing for qualifying open-source projects) or **Azure Trusted Signing** (~$10/month).

---

## 4. Versioning & release automation

### Single-digit versioning (`v1`, `v2`, `v3`, …)

- Git tags and GitHub Releases can use **`v1`, `v2`, `v3`, …** directly.
- Windows PE/assembly metadata (`<Version>` in `.csproj`, MSIX, Velopack/NuGet package versions) require `Major.Minor.Patch` (or `Major.Minor.Build.Revision`), so **`vN` maps cleanly to `N.0.0`** (e.g. tag `v1` → assembly/package version `1.0.0`, `v2` → `2.0.0`).

### How automatic should releasing be?

Comparing **"every push to `main` automatically releases"** vs **"one-click manual trigger (`workflow_dispatch`)"**:

| Aspect | Auto-release on every push to `main` | One-click `workflow_dispatch` (GitHub Actions button) |
|--------|--------------------------------------|--------------------------------------------------------|
| **Effort** | Zero — `git push` ships a release | One click in GitHub Actions (or `gh workflow run release.yml`) |
| **Version hygiene** | **Downside:** every typo fix, doc tweak, or CI fix on `main` burns a version number (`v4`, `v5`, `v6`…) and notifies/updates users | You only increment `vN` when `main` is actually ready to ship |
| **Branch protection & loops** | **Downside:** if CI commits a version bump back to `main`, it can fail branch protection or trigger another build unless `[skip ci]` / bot tokens are configured | **Clean:** CI computes `N = latest_tag + 1` from Git tags (`git tag`), passes `-p:Version=$N.0.0` at build time, and never needs to commit back to `main` |
| **Broken releases** | **Downside:** a broken build or packaging glitch can publish half-baked releases if not gated on tests + draft mode | Can run `dotnet test` first and create a **Draft Release** (or publish directly after tests pass) |

### Recommended workflow (best of both worlds)
1. **No version numbers committed in `main`** — keep `YPdf.App.csproj` unpinned and pass `/p:Version=$N.0.0` during CI build.
2. **One-click GitHub Actions workflow (`release.yml` via `workflow_dispatch`):**
   - Runs `dotnet test src/YPdf.slnx`
   - Reads the highest `v<number>` tag on GitHub and computes `N = max + 1` (single incrementing integer)
   - Publishes `yPdf` (`win-x64`, self-contained) and builds the installer + portable `.zip`
   - Creates tag `vN` at `main` HEAD and publishes (or drafts) the GitHub Release with the installer & zip attached.
3. *(Optional)* If you still prefer **fully automatic on push to `main`**, the exact same workflow can trigger on `push: branches: [main]` instead of `workflow_dispatch` — without committing back to `main`, so there are no loops.

---

## 5. Decisions to make

| # | Question | Options | Decision |
|---|----------|---------|----------|
| 1 | Installer technology | **Velopack** (recommended) / MSIX / WiX v5 / Portable ZIP only | *Open* |
| 2 | Also attach a portable `.zip`? | Yes / No | *Open* |
| 3 | "Open with yPdf" in Explorer | Register `HKCU` `OpenWithProgids` for `.pdf` during install | *Open* |
| 4 | Release trigger | **One-click `workflow_dispatch`** (recommended) / Every push to `main` | *Open* |
| 5 | Publish immediately vs Draft release | Publish immediately / Create as Draft for quick sanity check | *Open* |
| 6 | Code signing | Unsigned for now / SignPath / Azure Trusted Signing | *Open* |
