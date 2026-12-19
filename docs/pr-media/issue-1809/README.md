# Compact feedback walkthrough

The 390 × 860 captures render the current shell in browser compact mode with the
headless Avalonia/Skia harness. The desktop captures cover 1024 and 1440 px.

Placement: feedback remains a dismissible right-edge overlay, keeping Peter's
design and report draft intact while Jonas can inspect the exact payload before
opening a browser draft. The inherited compact status strip (#1718) scrolls
horizontally so its fields do not overlap; desktop widths retain the fixed strip.

`FeedbackCompactScreenshotTests` verifies pointer hit targets for entry, close,
review, edit and draft controls; pairwise status-field bounds; panel/status
separation; horizontal wheel scrolling to the process indicator; attachment
choices and text across dismissal; and serialized design equality apart from
the export timestamp. The 1024/1440 cases verify fixed status height and no field
overlap.

![390-px entry](01-390-entry.png)

![390-px open panel](02-390-open.png)

![390-px exact preview and reachable actions](03-390-preview.png)

[Draft outcome](04-390-draft.png) · [Restored design](05-390-restored.png) ·
[Scrolled process status](06-390-status-scrolled.png)

To regenerate the ordered PNGs and `manifest.json` for the PR embedding tool:

```powershell
$env:UI_SHOT_DIR = Join-Path $PWD 'artifacts/ui-screenshots/issue-1809'
py scripts/run_tests.py FeedbackCompactScreenshotTests
```

The draft transport is an offline recording double. These images do not establish
relay deployment, unauthenticated GitHub issue creation, real-browser touch
behavior, or independent customer acceptance. #1822 stays open for deployment and
staging evidence; customer automation remains disabled.
