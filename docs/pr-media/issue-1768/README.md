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

`Issue1768PortWidthJourneyTests` checks application continuity separately from
these screenshots: serialized 0.8 → 1.2 µm taper preview → production parser →
instance request factory → real Tidy3D service serialization → local process
fixture response → instance result application → native `.lun` save/reload.
It checks mapped names and distinct widths in the child process's captured
estimate/solve requests, all four complex matrix entries on the reloaded target,
and an unchanged neighbouring instance. Declared widths, polygon-derived widths,
and the missing-width German warning use the same host commands. The subprocess
uses only Python's standard library; it does not run Tidy3D, Meep or gplugins.
Run with `py scripts/run_tests.py Issue1768PortWidthJourneyTests` on Windows
(`python3` on Linux/macOS). Replacing the factory's resolved widths with a fixed
0.5 must fail the serialized-request assertions.

Regenerate with `UI_SHOT_DIR=artifacts/ui-screenshots` and the repository test
helper selecting `Issue1768PortWidthWarningTests`; `manifest.json` lists the steps.
