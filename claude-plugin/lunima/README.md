# Lunima plugin for Claude Code

Lunima's photonic design engine as a Claude Code plugin. It contains:

- **MCP server `lunima`**: the full Lunima application without a window (`lunima mcp`). It has about 70 tools covering:
  - circuits, placement and routing
  - user component source inspection and validated repair (`get_component_source`, `set_component_source`)
  - S-matrix simulation, parameter and wavelength sweeps, design checks (DRC-lite)
  - GDS analysis and import, Nazca/GDS export, netlists (gdsfactory YAML, SAX, Verilog-A)
  - floorplanning and chiplets
  - logic gates and networks, and the 4-bit ISA on photonic hardware
- **Skills:**
  - `photonic-circuit-design`
  - `gds-layout`
  - `logic-and-cpu`
  - `chiplet-assembly`

## Install

1. Install Lunima from <https://lunima.org> (Windows, macOS, Linux).
2. Put the `lunima` launcher on your PATH. The launcher forwards to your Lunima installation:

   ```bash
   # Linux
   /path/to/Lunima/CAP.Desktop agent install
   # macOS
   /Applications/Lunima.app/Contents/MacOS/CAP.Desktop agent install
   # Windows (PowerShell)
   & "C:\Program Files\Lunima\CAP.Desktop.exe" agent install
   ```

   The launcher is written to `~/.local/bin` (Linux, macOS) or `%LOCALAPPDATA%\Lunima\bin` (Windows). If that folder is not on PATH, the command says so. Alternatively, set `LUNIMA_EXE` to the full path of `CAP.Desktop`.

3. In Claude Code:

   ```
   /plugin marketplace add aignermax/Lunima
   /plugin install lunima@lunima
   ```

Without the plugin, `CAP.Desktop agent install --register` registers the same server directly with Claude Code as `lunima-headless`.

The headless engine reads a private copy of your Lunima preferences, so you get your PDKs and Python environment. It never changes the desktop app's settings. To watch an agent edit a design live, use the desktop app's own agent bridge instead (Settings → Agent bridge), as described in `docs/AGENT_BRIDGE.md`.

Source repair works headlessly: select a library `type` (optional `pdk`) or an
instance `id`, read the stored source, then submit replacement `code` and inspect
preview/validation diagnostics. Definition writes save managed user PDKs through
the editor; bundled definitions require its normal fork path. Instance overrides
are undoable and persist with `save_design`. Missing source is reported explicitly.
Reads include existing recovery pin errors in `pin_diagnostics` before any write;
`diagnostics` separately records the last bridge write attempt.
See [the bridge source contract](../../docs/AGENT_BRIDGE.md#reading-and-repairing-component-source).

## Inspect the window the user is discussing

Connect to the running desktop app's bridge, then call `list_windows`. Each open
app-owned window has an opaque `id`, current `title`, and `kind` (`component_editor`,
`fdtd`, `main`, or `window`). IDs remain stable for the lifetime of that window,
including title changes; do not persist them across app restarts.

Call `screenshot` with `{"window":"<id>"}` to receive its current client-area PNG
at native pixel size. This uses Avalonia rendering, not operating-system desktop
capture. It does not open or activate windows. Closed/unknown IDs return an error
instructing you to call `list_windows` again. Capture and closing are serialized
on the UI dispatcher; cancellation prevents a canceled request publishing an image.

Without `window`, `screenshot` still captures the design canvas and accepts its
existing region and `width_px` options. These options cannot be combined with a
window ID. The windowless plugin/CLI returns `[]` for `list_windows` and a clear
unsupported-window error for window capture; connect to the desktop bridge to
inspect the user's editor or FDTD window.
