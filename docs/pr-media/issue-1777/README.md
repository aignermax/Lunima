# Custom PDK recovery — worker screenshots

Windows Avalonia headless captures from `PdkRecoveryScreenshotTests`, using the actual
PDK rail, flyout and editor host. External editor geometry is deterministic; library
thumbnails use the schematic fallback. These are not independent customer acceptance.

The recovery entry and complete source/count metadata fit the 248 px minimum rail width:

![Recovery entry](01-recovery-entry.png)

The compact flyout reports the component, pin coordinate and bounds in µm:

![Precise validation reason](02-validation-reason.png)

The existing editor retains the original target and accepts the corrected code:

![Editor correction](03-editor-correction.png)

The recovered guide and valid sibling are both available in the existing library:

![Recovered library](04-recovered-library.png)

German source/count text wraps at the same minimum width, with row actions visible on hover:

![Long name and German metadata](05-long-name-german-entry.png)

The long PDK name uses deliberate ellipsis with its full name exposed through a tooltip and accessibility label:

![German validation reason](06-long-name-german-reason.png)

The screenshot test asserts rail width, metadata line bounds and height, control bounds,
and the full-name tooltip/accessibility label for every PDK row.
The ordered capture manifest is also generated under `artifacts/ui-screenshots/issue-1777/`.
