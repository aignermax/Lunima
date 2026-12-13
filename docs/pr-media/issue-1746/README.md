# Cascade check developer evidence (formerly “Fab-Check”)

The tab answers one question: **do 0 and 1 stay distinguishable after every gate?** It runs every input combination (at most 64) of a passive logic design through generic passive gate models (no gain, no level restoration), compares each gate output's worst-case 0 and 1 power with the gate's threshold, and reports the margins over logic depth. It is a model check, not hardware signoff. The data is the unchanged core report also returned by the MCP tool `cascade_check`; the exported JSON is byte-for-byte that payload.

Placement: a regular tab of the bottom Analysis dock in the Logic and System workspaces (whole-design analysis, §5 of `CLAUDE.md`), one click from Logic; other workspaces reach it through “Show all tabs”. No modal dialog interrupts Peter; only choosing an export destination opens a picker.

The shipped Full Adder, with explicit defaults (1550 nm, 1 mW logical-1, bias and threshold reference), fails after the **first** gate: 28 of 32 gate outputs can no longer tell 0 from 1. The weakest output is **H2N2.Y** at depth 5, where a logical 0 arrives **10.0 dB above** the threshold (weakest margin −9.99732218897562 dB) and reads as 1. Coverage is exhaustive: **8/8 combinations**. These are actual core results, pinned in `FabCheckAcceptanceTests`. The [complete JSON report](full-adder-report.json) keeps sources, assumptions, thresholds, levels, coverage and explicit nonfinite/missing-class states.

## Walkthrough

![Ready state](01-ready.png)

Before the first run: the question in plain language, labelled inputs with units (each has a tooltip) and one sentence on what to do.

![Full Adder failure in the Analysis dock](02-full-adder-fail.png)

The verdict card leads with the answer in words; the chart shows each gate output's weaker margin over its logic depth. Red dots fail, green dots pass, the dashed line is the 0 dB threshold with the fail zone tinted below it, the grey line follows the weakest output per depth, the dashed red marker shows the first failing depth and the weakest output is ringed and named. Exact values per output stay in the table below; column headers carry tooltips explaining each margin.

![300 px dock](03-full-adder-dock-300.png)

At a 300 px dock the verdict and the top of the chart stay visible; the page scrolls for the rest.

![Selected output](04-selected-output.png)

Clicking a dot or a table row selects that output: an accent ring marks it in the chart and its gate is selected on the canvas (gate view and physical view both draw the canvas selection).

![A passing design](06-pass.png)

A passing design: margins shrink with depth but stay above 0 dB; the card names the tightest output.

![Unsupported register](07-unsupported.png)
![Help content](08-help.png)

The help, hosted in `HelpFlyoutButton`, is three short sentences plus the attenuating-pulse animation.

![Busy state with Cancel](09-busy-cancel.png)
![Cancelled state without an old verdict](10-cancelled.png)

## Language evidence

![German](05-full-adder-de.png)
![Spanish](05-full-adder-es.png)
![Japanese](05-full-adder-ja.png)
![Simplified Chinese](05-full-adder-zh-Hans.png)

## Verification and limits

- Captured headlessly with the existing Avalonia/Skia runtime (`FabCheckScreenshotTests`, `UI_SHOT_DIR`). The busy state uses an injected delayed runner; the failure uses the shipped Full Adder and the real core report; the passing case is a synthetic chain of passive gates.
- No external solver or hardware was used. These screenshots are **developer evidence**, not independent customer acceptance or discoverability proof.

The ordered capture manifest is [manifest.json](manifest.json).
