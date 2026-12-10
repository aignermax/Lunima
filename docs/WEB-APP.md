# Lunima in the browser

The web app runs the same editor as the desktop app — canvas, component library, routing and the
S-matrix light simulation — compiled to WebAssembly. It needs no installation and no server
beyond static file hosting.

## Run it locally

```bash
dotnet workload install wasm-tools      # once: links Skia/HarfBuzz into the WebAssembly binary
python3 scripts/web/run_web.py          # publish to artifacts/web, serve on :8080, open a browser
python3 scripts/web/run_web.py --no-publish   # serve the last publish again
```

The same script boot-tests the app headless (`--smoke`; needs Node.js, Chrome and
`npm ci --prefix scripts/web`). CI runs it on every pull request (`.github/workflows/web.yaml`)
and uploads the published site as the `lunima-web` artifact.

## How it is put together

| Piece | Where | Why |
|---|---|---|
| Browser host | `CAP.Browser` (`Microsoft.NET.Sdk.WebAssembly`) | Avalonia's browser backend renders into `<div id="out">`. Native Skia/HarfBuzz are linked only on publish, so building the solution needs no workload. |
| Editor shell | `CAP.Avalonia/Views/Shell/MainShellView` | The whole editor as a view. The desktop `MainWindow` hosts it in a window; the browser host makes it the single main view. Shortcuts are registered on the top level, so they work in both. |
| Host capabilities | `CAP.Avalonia/Services/HostCapabilities` | The browser cannot launch processes or update itself. Startup checks and Python previews ask this instead of failing. |
| Bundled PDKs | `CAP.Browser/BundledPdkInstaller` | Embedded in the app and written to `PDKs/` in the in-memory file system, where the shared loader finds them. |
| Synchronization context | `CAP.Browser/BrowserSynchronizationContextGuard` | The WebAssembly runtime drops the UI context after thread-pool work; Avalonia's animations need it in resize and input callbacks. |
| Dialogs | `CAP.Avalonia/Views/Shell/Hosting` | Dialogs go through `IShellDialogPresenter`: windows on the desktop, draggable in-page frames (`InPageWindowFrame`) in the browser. Message boxes, text input, the process picker and the settings use it. |
| Desktop-only prompt | `CAP.Avalonia/Views/Shell/DesktopOnly` | Features that need their own window or a local tool offer the desktop download and a `.lun` download of the current design instead of doing nothing. |
| Files | `CAP.Browser/BrowserFileBridge`, `BrowserDownloads` | The editor reads and writes paths. Opening copies the picked file into the in-memory file system; saving writes there and hands each new version to the user as a download (`wwwroot/lunima-host.js`). |
| Host services | `App.ConfigureHostServices` → `CAP.Browser/BrowserHostServices` | Replaces the link launcher, file picker and settings pages after the shared registrations. |
| Example designs | `CompressWebExamples` (project file) → `CAP.Browser/BrowserExamples` | Publish writes the examples gzipped to `wwwroot/examples` (36 MB → 2.7 MB) with an index, smallest first. After the shell is up they are fetched into `examples/`, where the shared catalog finds them; the Home card and learning path then list them. |
| Preferences | `CAP.Browser/BrowserPreferences` | The preferences file (language, grid, chip size, routing) is restored from the browser's local storage before the app starts and copied back whenever it changes. |
| CJK font | `CAP.Browser/Assets/Fonts`, `scripts/web/build_cjk_font.py` | The browser has no system fonts. A 542 KiB subset of Noto Sans CJK JP (SIL OFL 1.1) with exactly the UI's Japanese and Chinese characters is the fallback font; `CjkWebFontCoverageTests` fails when a translation needs a character it lacks. |
| Share links | `CAP.Avalonia/Services/DesignShareLink`, `ViewModels/Sharing/ShareLinkViewModel` → `CAP.Browser/BrowserShareLink` | The toolbar's link button copies a link carrying the whole design: compact JSON, gzip, base64url, in the fragment (`#design=…`). Browsers never send the fragment to a server, so nothing is uploaded or stored. The web app opens such a link as an unsaved copy at start; a damaged or cut-off link says so in the error console. Links made on the desktop point at `https://lunima.org/app/`. Links stop at 64 KB and designs at 1 MiB of JSON (the 4-bit adder is refused with a hint to send the `.lun`); serializing and compressing run off the UI thread. |

## Publishing on lunima.org

`.github/workflows/pages.yaml` builds the website from `docs/` with the same Jekyll as the
branch build, publishes the web app into `/app/` and deploys both on every push to `main`
(that is, with each release). The landing page shows "Try it in your browser" only once
`app/index.html` answers, so the site never links to a missing app.

Switching lunima.org over is a one-time step in the repository settings:

1. *Settings → Pages → Build and deployment → Source*: **GitHub Actions** (the custom domain
   `lunima.org` stays).
2. *Settings → Secrets and variables → Actions → Variables*: `LUNIMA_PAGES_FROM_ACTIONS` = `true`.
3. Run the workflow once (*Actions → Website and web app → Run workflow* on `main`), or merge
   the next release.

Until both are set the branch build keeps serving `docs/` exactly as before, and the
workflow's build job still proves on every release that the combined site builds. To go back,
set the source to *Deploy from a branch* (`main`, `/docs`) again.

Share links made on the desktop point at `https://lunima.org/app/`; they open once the app
is deployed there.

## What does not run in the browser

Everything that launches an external tool or opens its own window stays desktop-only and says so
with a "Download Lunima / Download design (.lun)" prompt: Nazca/gdsfactory GDS export and
previews, the mode solver, Docker/Meep and Tidy3D FDTD, PDK import and editing, the component
editor, openEBL and PDK checks, the ONA window, the AI assistant, the ISA playground and the agent
bridge. Settings open in-page with the pages that work there (grid, routing, chip size,
interconnects, language). Progress is tracked in #1679.
