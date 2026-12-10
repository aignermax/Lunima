# Open in the desktop app (web → desktop handoff)

A design opened in the browser (a shared link, an example, a sketch) can continue in the
installed desktop app with one click, and a visitor without the app is led to install it. The
desktop app is where all features run (GDS, Nazca, Python models, AI assistant); the web app is
the zero-install front door. This document is the analysis, UX design and architecture plan
the implementation follows.

## 1. Who it is for

| Persona | Need | Consequence |
|---|---|---|
| Ingrid (demo path) | A link from a founder opens instantly; "get the real thing" must be obvious. | The handoff is a visible toolbar button and a banner on shared designs, never buried. |
| Jonas (learnability) | Starts in the browser, outgrows it, must not lose his work. | The current design travels with the handoff; installing is one guided step. |
| Peter (precision, no interruptions) | Links from colleagues land in *his* installed app, in the window he already has open. | Single-instance forwarding; no modal on success; the unsaved-changes guard still applies. |
| Priya / Mirko (open formats) | Double-click a `.lun`, script `lunima://` links, no vendor service in the loop. | `.lun` file association and a documented URL scheme; nothing is uploaded. |

## 2. How others do it, and what constrains us

Notion, Figma, Slack, Zoom and VS Code all use the same pattern: the installer registers a
custom URL scheme (`notion://`, `vscode://`), the web page offers "Open in app", calls the scheme,
and falls back to "Download the app" when nothing happens. Browsers offer **no API to ask whether
an app is installed** (`getInstalledRelatedApps` covers PWAs and Android only), so every product
uses the same heuristic: if the page does not lose focus within ~1.5 s, no app took the link.

Constraints found for Lunima:

| # | Constraint | Consequence |
|---|---|---|
| C1 | Chromium on Windows refuses external URLs over 2,048 characters (the `ShellExecute` limit); a Mach-Zehnder link is already ~3,000. | The design can ride in `lunima://` only when tiny. Larger designs need a side channel. |
| C2 | The first launch shows a browser prompt ("Open Lunima?"), with an "always allow" option. | Copy must say what happens; the success state waits for the prompt rather than claiming success. |
| C3 | Firefox replaces the page with an error for an unhandled scheme on top-level navigation; Safari shows an alert. | Launch through a hidden iframe so the web session is never lost. |
| C4 | Writing the clipboard needs a user gesture (Safari strictest); reading it from a native app needs none. | The click writes the design link to the clipboard synchronously, then launches; the desktop app reads it. |
| C5 | macOS hands a URL or file to the *running* app (Apple Events); Windows and Linux start a new process with it as an argument. | Windows/Linux need single-instance forwarding; macOS needs `IActivatableLifetime` events. |
| C6 | Registration differs per install type: MSI is per-machine, the Windows zip and Linux tarball are portable, macOS reads `Info.plist`. | MSI writes HKLM at install; portable copies register for the current user at start (HKCU / XDG); macOS declares it in the bundle. |
| C7 | No server: links carry designs in the fragment and nothing is uploaded (privacy promise). | The side channel must be local: the clipboard, guarded by a hash. |

## 3. UX design

### Entry points (web app only)

| Where | What | Why there (CLAUDE.md §5) |
|---|---|---|
| Toolbar, right end next to Settings | Outlined accent pill with a monitor icon: **"Open in app"** (like Notion's "Open in app") | Frequent action → toolbar; labelled and always in the same place, so it is found in one click (Ingrid's demo path, Jonas). An icon among the file buttons was too easy to miss. |
| Canvas banner on a design opened from a link | "Shared design — running in your browser. Lunima Desktop adds the PDK editor, mode solver and every export." **Not now** / **Open in Lunima Desktop** | Contextual and transient → canvas banner (`banner accent`), dismissible, no modal (Peter). |
| "Only in the desktop app" prompt | New primary action "Open in Lunima Desktop"; "Download Lunima" stays as secondary. After the click the prompt shows the same handoff states in place. | The user just hit a desktop feature; the fastest path is the installed app. |

The web app hides all three on phones and tablets, where there is no desktop app to open.

### The handoff flyout (anchored to the clicked button)

As built (headless renders in `docs/pr-media/desktop-handoff/card-*.png`):

```
 ┌──────────────────────────────────────┐   ┌──────────────────────────────────────┐
 │ ◐  Opening Lunima Desktop…            │   │ ✓  Continue in Lunima Desktop        │
 │    Your browser may ask for           │   │    Your design was handed over.      │
 │    permission — choose "Open".        │   │    If nothing opened, install below. │
 │                                       │   │                       [ Done ]       │
 └──────────────────────────────────────┘   └──────────────────────────────────────┘
        Opening (≤ 2.5 s)                          Opened (page lost focus)

 ┌──────────────────────────────────────┐
 │ ⬇  Get Lunima Desktop                 │   Not detected (no focus change):
 │    Free · Windows, macOS, Linux.      │   one primary action, the right file for
 │    Your design comes along: open it   │   this OS (MSI / DMG Apple silicon or Intel
 │    here again after installing.       │   / tar.gz), resolved from the latest release.
 │  [ Download for Windows (.msi) ]      │
 │    Other platforms · Try again        │
 │    or download this design (.lun)     │
 └──────────────────────────────────────┘
```

- States: `Idle → Opening → Opened | NotDetected | Failed`; "Try again" returns to `Opening`,
  "Nothing opened?" goes from `Opened` to `NotDetected`, and a late focus loss (the app took
  longer than the grace period) still turns `NotDetected` into `Opened` — until the user acts on
  the offer (download, other platforms, design file, "Nothing opened?"): a download prompt or a
  new tab also takes the focus, so from then on the pending launch no longer reports.
- A click while `Opening` starts no second launch; a new launch ends the page's previous watch.
- `Failed` covers a refused or stalled (5 s) clipboard write and any error while preparing or
  launching: the design is offered as a `.lun` download instead, never an endless spinner.
- macOS gets the Apple-silicon DMG as the primary download; Intel Macs use "Other platforms".
- The click itself writes the clipboard and launches (C4); there is no `await` before either.
- Copy is three short sentences at most; icons from the design system; one primary action per
  state (`Button.primary`), the rest `link`/`ghost`.

### Desktop side

- Cold start from a link: the window opens with the shared design as an **unsaved copy** (like
  an example), status bar: "Opened the design handed over from the browser."
- App already running: the existing window comes to the front and opens the design; the
  unsaved-changes prompt guards the current work as for any open.
- Clipboard missing or changed (the user copied something else in between): status bar says so
  and nothing is replaced — the user clicks again.
- Settings → **Desktop integration**: shows whether `lunima://` links and `.lun` files open with
  this copy, with a "Register this copy" button (portable installs, or after moving the app).

## 4. Architecture

### Link and argument formats

| Form | Meaning |
|---|---|
| `lunima://open#design=<payload>` | Direct: the design in the fragment, same payload as share links (gzip + base64url). Used when the whole link fits 2,000 characters (C1). |
| `lunima://open?handoff=clipboard&sha=<16 hex>` | Clipboard handoff: the clipboard holds a share link; its SHA-256 must start with `sha`. |
| `https://…/#design=<payload>` | A share link passed as an argument (scripts, "Open with"). |
| `<path>.lun` | File association and command line, as today. |

### Components (vertical slice)

```
CAP.Avalonia/Services/DesktopHandoff/
  DesktopLaunchLink        create/parse lunima:// links (direct vs clipboard, hash)      [pure]
  LaunchRequest            what a start or activation asks for: file | design | handoff   [pure]
  LaunchRequestParser      args → LaunchRequest (.lun, lunima://, https share link)       [pure]
  SharedDesignFile         writes a received design JSON to a temp .lun (browser + desktop)
  LaunchRequestOpener      resolves a request (reads the clipboard for a handoff) and opens it
                           as copy / file through HomeViewModel, reporting in the status bar
  IDesktopLauncher         web boundary: launch a DesktopLaunch, report Opened / NotDetected /
                           ClipboardFailed; ClientPlatform of the visitor
  DesktopDownloads         latest-release asset for the visitor's OS (same suffixes as the
                           landing page)                                                  [pure]
CAP.Avalonia/ViewModels/Sharing/
  OpenInDesktopViewModel   state machine, builds the handoff (fast gzip), asks the launcher,
                           looks up the installer only after "not detected"
  OpenInDesktopState       Idle | Opening | Opened | NotDetected | Failed
CAP.Avalonia/Views/Sharing/
  OpenInDesktopCard        the states, shown in the toolbar and banner flyouts and the prompt
  OpenInDesktopBanner      canvas banner for a design opened from a share link
CAP.Avalonia/ViewModels/Settings/DesktopIntegration/   status page + register command
CAP.Desktop/Integration/
  SingleInstanceChannel    named pipe per user (CurrentUserOnly): second process forwards its
                           LaunchRequest to the first and exits
  WindowsShellRegistration HKCU\Software\Classes (lunima, .lun, Lunima.Design) for portable copies
  LinuxShellRegistration   ~/.local/share/applications/lunima.desktop + MIME package, xdg-mime
  MacActivation            IActivatableLifetime OpenUri / File → LaunchRequest
CAP.Browser/BrowserDesktopLauncher + lunima-host.js launchExternal(url, clipboardText, onOutcome)
                           and clientPlatform()
Installer/Product.wxs      HKLM classes at install; scripts/build_macos_bundle.sh Info.plist
```

`IDesktopLauncher` (web: focus heuristic; desktop: not offered) and `IShellRegistration`
(per OS) are the substitutable boundaries; everything else is concrete.

### Decisions

1. **Clipboard handoff instead of a relay server** (C1, C7). No upload, no service to run, works
   for every design size the editor can serialize. The hash binds the clipboard content to the
   click, so stale or foreign clipboard text is never opened.
2. **Register at start for portable copies, but never steal a working registration.** A copy
   registers itself only when no handler exists or the registered executable is gone. Settings
   can re-point it explicitly. MSI and macOS register at install.
3. **Forward only requests, not plain starts.** Starting Lunima from the menu still opens a new
   window as today; a link or file goes to the running instance.
4. **Handed-over designs open as unsaved copies**, so a link never overwrites a file on disk and
   never lands in the recent list until saved.
5. **Clipboard first, then the link.** `launchExternal` writes the clipboard in the click's own
   turn. Chromium, which keeps a click's permission for seconds, opens `lunima://` once the write
   succeeded, with a top-level navigation (it shows "Open Lunima?" and stays on the page).
   Firefox and Safari get a hidden frame at once — WebKit honours a click only within its own
   turn — which fails quietly when the app is missing; the app re-reads the clipboard for a
   moment and opens only text whose hash matches, so it never takes a stale clipboard.
6. **Focus as the only signal.** Browsers report neither success nor failure for an external
   link. Losing focus within 2.5 s (prompt or app) counts as opened; otherwise the card offers
   the installer, and keeps listening for 20 s in case the prompt was read slowly.
7. **GitHub is asked only when needed.** The installer lookup (`IReleaseCatalog`, the GitHub
   releases API) runs only after "not detected", never on a plain visit; offline, the generic
   button opens the release page.

### Security

- The app opens only designs (JSON, no code). Direct links reuse the share-link decoder with its
  size caps; clipboard handoffs open only text whose hash matches the link.
- The single-instance pipe accepts connections from the same user only and carries the parsed
  request; the receiver re-validates it.
- Registration writes only the current user's classes or desktop entries (portable) or the
  installer's own keys (MSI), and removes nothing it did not write.

## 5. Verification plan

| Area | How |
|---|---|
| Link formats, parser, hash, caps | Unit tests (all OS in CI) |
| Single-instance forwarding | Two channels in one test process over a real pipe |
| Linux registration | Integration test with temporary `XDG_DATA_HOME`/`XDG_CONFIG_HOME`: `xdg-mime query default x-scheme-handler/lunima` resolves to the written entry |
| Windows registration | Unit tests on the registry plan; MSI built by CI; manual click-through on Windows |
| macOS | Bundle `Info.plist` checked by script; manual click-through on a Mac |
| Web flyout | Unit tests of the state machine and download choice; headless renders of all states; headless Chrome on the published web app: banner, "Open in app", not-detected path, clipboard content and hash of a large design |
| Web → desktop | `WebToDesktopHandoffTests`: a design open in one editor is handed over by the web flow and arrives complete in a second editor (direct link and clipboard) |
| Desktop receive | Headless editor: a handoff request opens the design as a copy; stale clipboard is refused |

Release checklist section 18b lists the manual passes per OS.
