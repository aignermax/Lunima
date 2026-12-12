# Preview failure recovery

Placement: the existing library hint stays beside the affected previews. It opens the
existing console, settings page or component editor without another dialog layer.
This keeps Peter's workflow short and gives Jonas an applicable next step.

The count uses distinct render identities, shared by library and canvas previews.
Ambiguous or no-longer-editable definitions fall back to the console rather than
opening an unrelated component. Unrecognized diagnostic messages also use only
the console. No timeout or retry threshold changes.

![Definition failure: component editing](01-definition.png)

![Mixed failures: count and applicable actions](02-mixed.png)

![Unknown failure: console only](03-unknown.png)

Generated from the real library view by `Issue1743PreviewHintScreenshotTests` with
`CAP_UPDATE_PR_MEDIA=1`; Python rendering is stubbed for deterministic failures.
