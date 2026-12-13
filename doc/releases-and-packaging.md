# Releases, Packaging & Installer

Part of [yPdf Design & Architecture](README.md). Discussion page for how yPdf is packaged, installed on Windows, versioned, and released.

---

## 1. System footprint & hooks

yPdf is intentionally minimal and **does not hook into Windows**:
- **No registry writes, no shell extensions, no "Open with yPdf" integration, no background services, no scheduled tasks.**
- The only disk locations yPdf writes to at runtime are:
  1. `%APPDATA%\yPdf\settings.json` — window position/size, zoom level, and last *Add PDFs* folder.
  2. `%TEMP%\yPdf\<pid>\` — temporary copies when dropping virtual files from Outlook or ZIP folders (deleted on exit).

---

## 2. Framework-dependent vs. self-contained

| Mode | Unpacked size | Zipped size | User experience on a fresh PC |
|------|---------------|-------------|-------------------------------|
| **Framework-dependent** (`--self-contained false`) | ~30–40 MB *(app + Avalonia + SkiaSharp + PDFsharp + `pdfium.dll`)* | ~12–15 MB | If **.NET 10 Desktop Runtime** is missing, launching `yPdf.exe` shows Windows/.NET's built-in prompt (*"Would you like to download it now?"*) linking straight to Microsoft's one-time installer. |
| **Self-contained** (`--self-contained true`) | ~100–120 MB *(includes .NET 10 runtime)* | ~40–50 MB | Runs immediately with zero prerequisites. |

- **Native libraries (`pdfium.dll`, `libSkiaSharp.dll`, `libHarfBuzzSharp.dll`, `av_libglesv2.dll`):** keeping them alongside `yPdf.exe` in a folder (rather than `PublishSingleFile`) avoids extracting native DLLs into `%TEMP%\.net\` on startup and starts faster.
- **Licence requirement:** because yPdf uses PDFsharp 6.5 (AGPL-3.0), a root `LICENSE` file (AGPL-3.0) and `THIRD-PARTY-NOTICES.md` must be included in the repository and in every release package.

---

## 3. Distribution options (portable vs. modern installer)

| Option | UX & system footprint | Updates | Code signing | Tradeoffs |
|--------|-----------------------|---------|--------------|-----------|
| **Portable `.zip`** *(recommended)* | **Zero hooks, zero installer:** extract anywhere and run `yPdf.exe`. No registry, no Start Menu, no uninstaller needed. | Manual (download new zip) | Works unsigned (SmartScreen *Run anyway* on first launch) or signed | Simplest, cleanest, smallest download (~12?15 MB framework-dependent). |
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

## 5. Versioning & release automation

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

## 6. Decisions to make

| # | Question | Options | Decision |
|---|----------|---------|----------|
| 1 | Distribution format | **Portable `.zip`** (recommended, zero hooks) / Velopack / MSIX | **Portable `.zip`** |
| 2 | .NET 10 runtime | **Framework-dependent** (~12–15 MB zip, one-time prompt if missing) / Self-contained (~40–50 MB zip) | **Framework-dependent** |
| 3 | "Open with yPdf" in Explorer | Not needed | **No** |
| 4 | Release trigger | **One-click `workflow_dispatch`** (recommended) / Every push to `main` | *Open* |
| 5 | Publish immediately vs Draft release | Publish immediately / Create as Draft for quick sanity check | *Open* |
| 6 | Code signing | Unsigned for now / SignPath / Azure Trusted Signing | **Unsigned for now** |
