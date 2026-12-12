# FDTD port-width warning walkthrough

The headless Avalonia/Skia harness renders the actual instance settings window and
component definition editor, using their shared `FdtdRun` pipeline. Steps 1–6
cover local runs in English; steps 7–16 cover cloud estimation, explicit
confirmation, progress and completion in German. Geometry and solver boundaries
use deterministic test doubles; no paid Tidy3D job is submitted.

Placement: the warning stays in each existing FDTD status surface so Priya and
Mirko can inspect the assumed pin width before submission and after completion.
The screenshots are developer visual evidence, not independent customer acceptance.

The Python Meep bridge test checks width arguments at a mocked `add_port`
boundary. It does not validate real gplugins extension geometry or a live solver.
Actual solver/physics acceptance and native desktop checks remain separate.

Regenerate with `UI_SHOT_DIR=artifacts/ui-screenshots` and the repository test
helper selecting `Issue1768PortWidthWarningTests`; `manifest.json` lists the steps.
