# Feedback slice 1 — worker evidence

Placement: a named toolbar action opens a short dialog. Desktop overflow keeps the
entry within two clicks, and the phone layout pins a direct action. This gives Jonas
a visible starting point and lets Peter report a problem without changing or losing
his design. The properties sidebar remains dedicated to the selection.

The German screenshots exercise long labels with the production shell, toolbar,
dialog, commands and an injected failing launcher. Environment values in this
fixture are explicitly `test-build` / `Test OS`. No browser was opened and no issue
was submitted. The error state retains the complete editable draft.

Verification on Windows: `dotnet build CAP.Desktop/CAP.Desktop.csproj --nologo -v q -m:1`
passed with zero errors (existing warnings remain). Serial `scripts/run_tests.py`
runs passed 14 feedback cases plus 51 toolbar, localization and architecture cases.
The feedback cases include the native desktop presenter, real keyboard entry,
clipboard copying, focus restoration, exact payload encoding, 7,999/8,000/8,001 URL
characters, Unicode, duplicate opening, cancellation and retained design content
(excluding the timestamp added by save-payload capture). Screenshot generation uses
`UI_SHOT_DIR` with `FeedbackLayoutTests`. Source-size and whitespace checks passed.
macOS/Linux and live browser handoffs were not run; production uses the existing
cross-platform `IUrlLauncher` abstraction.

## Desktop (1440 px)

![Feedback entry on desktop](1440-entry.png)
![Feedback dialog on desktop](1440-dialog.png)
![Retained draft after launch failure on desktop](1440-error.png)

## Narrow desktop (800 px)

![Feedback entry in toolbar overflow](800-entry.png)
![Feedback dialog on narrow desktop](800-dialog.png)
![Retained draft after launch failure on narrow desktop](800-error.png)

## Compact browser layout (390 px)

![Direct Feedback entry on phone](390-entry.png)
![Feedback dialog on phone](390-dialog.png)
![Retained draft after launch failure on phone](390-error.png)

## Independent customer retest — pending

Customer automation is disabled. Without coaching, Peter/Jonas should find Feedback,
describe a failed route, inspect included data, and reach a GitHub issue draft while
preserving the design. Worker screenshots/tests do not establish discoverability or
customer acceptance.
