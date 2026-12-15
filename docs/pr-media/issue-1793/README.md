# Agent window capture (#1793)

These are PNG payloads returned by the real `screenshot(window=...)` bridge tool
in `AppWindowSnapshotsTests.RealDispatch_ListsCapturesAndRetiresEditorAndFdtdWindows`.
The test opens the existing editor and FDTD hosts in Avalonia's headless renderer,
then discovers them through the production application lifetime and tool catalog.
No solver job or customer automation is started.

![Component editor captured through the bridge](01-component-editor.png)

![FDTD host captured through the bridge](02-fdtd.png)

Regenerate with `UI_SHOT_DIR=docs/pr-media` and the repository test helper filtered
to `AppWindowSnapshotsTests`. These developer artifacts verify capture, not
customer discoverability or a completed customer automation retry.
