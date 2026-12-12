# Fab-Check developer evidence

Placement: the bottom Analysis dock because Jonas needs an accessible explanation of a whole-design failure, and Mirko needs the same reproducible report as `cascade_check`. Fab-Check is a regular tab next to Logic in the Logic and System workspaces, one click away; other workspaces reach it through "Show all tabs". Peter can keep working without a modal analysis dialog; only choosing an export destination opens a picker. The selection-properties sidebar and canvas interactions were deliberately excluded; spatial interactions remain in #1751.

The shipped Full Adder, with explicit defaults (1550 nm, 1 mW input, bias and reference), produces first failure depth **1**, weakest output **H2N2.Y**, and weakest margin **−9.997322188975623 dB**. Coverage is exhaustive: **8/8 combinations**, within the existing maximum of 64. These are actual core results, pinned in `FabCheckAcceptanceTests`, not illustrative expectations. The [complete JSON report](full-adder-report.json) preserves sources, assumptions, thresholds, levels, coverage and explicit nonfinite/missing-class states using the existing MCP formatter.

## Walkthrough

![Full Adder failure in the Analysis dock](01-full-adder.png)

The report keeps its verdict visible after export. Sourced assumptions are available immediately above the scrollable per-output table. Original report assumptions remain verbatim to preserve their meaning across UI languages.

![Unsupported register with an actionable explanation](03-unsupported.png)

![Passive signal-attenuation help content](04-help.png)

The help control is hosted in `HelpFlyoutButton`; the image captures its content. The moving pulse shrinks and fades through passive gates. It does not imply regeneration or hardware signoff.

![Busy state with Cancel](05-busy-cancel.png)

![Cancelled state without an old verdict](06-cancelled.png)

## Language evidence

![German](02-inputs-de.png)
![Spanish](02-inputs-es.png)
![Japanese](02-inputs-ja.png)
![Simplified Chinese](02-inputs-zh-Hans.png)

## Verification and limits

- Windows desktop build and focused tests passed: actual desktop loader, dock command/binding, real core evaluation, registered MCP comparison, actual JSON file export, invalid input, unsupported registers/nonlinear models, explicit infinities/missing classes, cancellation, UI responsiveness, stale publication/export suppression, document retirement, live language switching and CJK font coverage.
- Screenshot generation uses the existing Avalonia headless/Skia runtime. Busy-state timing is controlled by an injected runner; normal failure uses the actual shipped Full Adder and core report. The file picker may be mocked; report generation is not mocked in the normal scenario.
- No external solver or hardware was used. Linux/macOS execution and the full suite were not run locally; CI remains responsible for broader coverage.
- These tests and screenshots are **developer evidence**, not independent customer acceptance or discoverability proof. Customer automation is disabled and no recent independent UX report exists. When it returns, the independent customer role must retry the exact load/find/explain/export goal on the PR.

The ordered capture manifest is [manifest.json](manifest.json). Working artifacts also live under `artifacts/ui-screenshots/issue-1746/` for automatic PR embedding.
