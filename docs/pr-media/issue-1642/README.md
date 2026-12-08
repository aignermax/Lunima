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
