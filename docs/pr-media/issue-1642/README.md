# Receiver noise walkthrough

Placement: the existing Eye / BER analysis dock tab. Mirko can inspect the received
power and detector assumptions beside BER; Jonas can compare power changes without
opening another surface.

All frames are actual Avalonia/Skia headless renders of `EyeDiagramPanel`, driven by
real PRBS solves. The fixture has a lossless source-to-receiver path, a custom receiver
(R = 0.8 A/W, dark current 10 nA), and a disconnected laser with RIN = -100 dB/Hz.
The connected laser has RIN = -145 dB/Hz; bitrate is 25 Gb/s.

1. `01-before.png`: reviewed EyeAnalysisRequest from `086fa913` and the unchanged
   pre-feedback Eye UI, rendered before the UI edits. Connected mark power is 10 uW.
   The canvas-wide RIN maximum incorrectly gives Q = 0.58 and BER = 0.28.
2. `02-receiver-assumptions.png`: corrected receiver-specific RIN at the same 10 uW
   mark power. Q = 1.60 and BER = 0.0546. Power and assumptions are inspectable.
3. `03-increased-received-power.png`: connected source changed to 1 mW using the
   real laser configuration, then Eye Analysis rerun. The disconnected laser remains.

Refresh the current-state frames with PowerShell:

```powershell
$env:UI_SHOT_DIR = Join-Path $PWD 'artifacts/ui-screenshots/issue-1642'
py scripts/run_tests.py ReceiverNoiseScreenshotTests
```

The harness writes current-state PNGs and a manifest there. The historic before
frame is retained here; do not overwrite it with a current-head render. Screenshots
prove presentation, while `ReceiverRinCaptureTests` prove noise invariance and
connected-source behavior and `NoiseBudgetJourneyTests` proves the registered-tool
save/reopen seam. Independent human customer acceptance remains outstanding.

## Localized presentation

The refreshed current-state renders use a 280 px plot height so the full received-power
axis title, including W, fits above the tick labels in the existing analysis dock.
New receiver copy is localized in English, German, Spanish, Japanese and Simplified
Chinese through `LocalizationService`; detector source citations and machine JSON remain
unchanged. Display numbers follow the selected UI language.

The step-ordered [manifest](../../../artifacts/ui-screenshots/issue-1642/manifest.json)
contains six current-state frames: English and German at 1040 × 720, followed by both
languages in a constrained 760 × 640 dock. All show the complete receiver assumptions.
The original `01-before.png` remains historical evidence only. Customer automation
is disabled; these renders prove presentation, not customer acceptance or physics.

Local verification (Windows, 2026-12-08): `dotnet build UnitTests/UnitTests.csproj`
passed; `py scripts/run_tests.py` passed 11,140 tests with 12 skips and no failures
(log: `TestResults/local/tests-20261208-210721-66728.log`). Slow/Heavy were excluded
by the standard filter. Physics and MCP tests are retained unchanged. Native Linux
and macOS execution is covered by CI rather than claimed as a local run.
`py scripts/run_tests.py --filter` for receiver screenshots, receiver localization, plot chrome and localization completeness passed all 20 tests (log: `TestResults/local/tests-20261208-211814-41348.log`); all six final PNGs were visually inspected.

Final screenshot-only refresh: `TestResults/local/tests-20261208-212120-51380.log`.
