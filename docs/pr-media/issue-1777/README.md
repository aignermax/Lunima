# Custom PDK recovery — worker screenshots

Windows Avalonia headless captures from `PdkRecoveryScreenshotTests`, using the actual
PDK rail, flyout and editor host. External editor geometry is deterministic; library
thumbnails use the schematic fallback. These are not independent customer acceptance.

The recovery entry remains readable at the minimum library width:

![Recovery entry](01-recovery-entry.png)

The compact flyout reports the component, pin coordinate and bounds in µm:

![Precise validation reason](02-validation-reason.png)

The existing editor retains the original target and accepts the corrected code:

![Editor correction](03-editor-correction.png)

The recovered guide and valid sibling are both available in the existing library:

![Recovered library](04-recovered-library.png)
