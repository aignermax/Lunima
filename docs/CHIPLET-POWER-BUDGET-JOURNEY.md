# Chiplet power-budget journey

Issue #1643 / PR #1672 now exercises a positive **hybrid MCP/service integration
journey**, after integrating the attachment repair from #1674 and persistent leaf
component identities from #1671. This is worker verification, not independent
customer acceptance. #1643 remains open and Stage 2 stays gated pending review.

## Fixture and coverage boundary

The registered headless MCP tools load `Two Chiplets - Edge-Coupler Link.lun`
and save a temporary native copy. Only its receiver outline changes initially:
width 230 → 500 µm and height 69 → 300 µm, giving x=310..810, y=-25..275 µm.
Restoring those two fields must make the adapted JSON equal to the original.
The original process, components and coincident link endpoints (310, 9.5) µm
are preserved. No shipped example or production code is changed.

MCP `place_component` attaches an explicit Demo PDK photodetector named
`budget_receiver` to `Receiver Chiplet.b_wg_b0`, with `pin=in`, `gap_um=5`.
It starts at x=520 µm, belongs to the receiver die, and gets the requested
connection. The obsolete unowned-placement characterization is gone.

A same-chiplet control is authored with the same tool: a Demo PDK Grating Coupler
named `control_source`, attached geometrically to `Receiver Chiplet.b_wg_b0`
using `pin=fiber`, `gap_um=100`, `connect=false`; then `control_receiver` is
attached to `control_source.waveguide` using `pin=in`, `gap_um=5`.
Both belong to the receiver die. The local launcher is optically independent of
the shipped chain, with its receiver at x=720 µm. Receiver process identity is
unchanged. No receiver or connection is injected directly into the model.

The four classified light sources (original grating coupler, two edge couplers,
and control grating coupler) receive unit normalized power and 1 mW (0 dBm)
absolute launch power in the temporary persisted model, reloaded via MCP.
Nested-source configuration is **not MCP authoring coverage**. Align uses the
existing `ChipletAlignmentService`, also **not MCP Align coverage**. Load,
placement/attachment, movement, budget, save and reopen use registered tools.

## Proved behavior

`ChipletPowerBudgetAdaptedFixtureTests` and its fixture/assertion helpers verify:

1. Nonempty budgets include both crossing paths to `budget_receiver` and an
   independent non-crossing path to `control_receiver`. All baseline paths pass.
2. Every path's itemized dB losses sum to its total; received dBm equals launch
   dBm minus loss; margin equals received dBm minus sensitivity. Chiplet coupling
   is a separate `chiplet_link` entry with model provenance, also present in the
   report's link breakdown.
3. MCP `move_die` shifts the receiver by (0, 1) µm. The independent oracle uses
   equal Gaussian waists w=1.5 µm (the Demo couplers declare 3 µm diameter),
   zero axial gap, and `L = 10 / ln(10) * d² / w²`: 1.930197697 dB at d=1 µm.
   It does not call the production coupling functions. Every crossing path gains
   exactly that loss and loses that margin; every non-crossing path is unchanged.
4. Service Align restores zero coupling loss and every baseline path margin.
5. All four sources are persisted at 0.1 mW (-10 dBm). Every launch and margin
   drops exactly 10 dB; losses stay unchanged. The fixed assumptions throughout
   are the generic illustrative -20 dBm sensitivity and **3 dB required margin**.
   These are synthetic acceptance inputs, not foundry-qualified receiver data.
   The weakest crossing receiver switches from pass to fail and is named by the
   report; its margin equals the minimum of all path margins. The independent
   local receiver still passes. Status is checked against the threshold on every
   path, rather than assuming every receiver must fail.
6. Native MCP save/reopen preserves source/detector/wavelength-keyed paths,
   launch/received power, loss totals and items, sensitivity assumptions, model
   provenance, status, weakest endpoint, warnings and analysis scope. Numerical
   tolerance is 1e-8 dB. Path enumeration is not treated as identity.

Leaf component GUIDs and identifiers survive reopen, including the authored
receivers. Group identifiers and parent ownership survive; group runtime GUIDs
still regenerate. Connection endpoints are compared using leaf GUIDs and pin
names. Generated connection GUIDs and ordinal report path IDs are not asserted
as persistent identities. This replaces the overly broad historical claim that
all runtime component GUIDs regenerate.

## Retained controls

`ChipletPowerBudgetJourneyTests` retains the uninstrumented
`Logic Gate Across Two Chiplets.lun` control: empty paths, null weakest path,
and the explicit no-source-to-receiver-path warning. Its loaded leaf matrices
have no inner-loop nonlinear function; no unsupported-nonlinear result is claimed.

The original edge-coupler example retains its 230 × 69 µm receiver outline. The
same detector attachment cannot fit and must return the current explicit error:
`The exact attachment position is occupied or off the target die.` Components,
connections and outline must remain unchanged. The obsolete generic free-space
error is not retained.

## Verification

Run serially according to `CLAUDE.md`:

```powershell
dotnet build -m:1
py scripts/run_tests.py ChipletPowerBudget
py scripts/run_tests.py
```

The standard helper excludes Slow/Heavy. Current-head counts, log paths and CI
links belong in the PR body. Windows local evidence does not establish local
Linux/macOS execution. This tests/docs slice has no UI change or new screenshot
claim. The cumulative diff excludes unrelated `.agent.toml`, `docs/TESTING.md`
and `scripts/tests/test_run_tests.py` changes.

The budget remains a simple-path analysis without coherent interference or
repeated round trips. Full MCP source-configuration/Align coverage and independent
customer acceptance are not established by this journey.
