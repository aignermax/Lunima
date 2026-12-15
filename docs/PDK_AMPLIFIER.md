# Optional component amplifier (declared gain element)

Every Lunima component is passive by default: the simulation rejects any component
whose S-matrix outputs more light than it receives. A component with an
`amplifier` section is a **declared gain element**. It may amplify up to its
declared small-signal gain, and the passivity check still rejects it above that
bound. Existing PDKs need no changes.

This is part of the virtual production check (#1638). It is a model and
a declaration, not a new simulator: Lunima models the amplifier only as a linear
small-signal gain inside the S-matrix simulation. Gain saturation, noise and other
power-dependent behaviour are not simulated.

```json
{
  "name": "Generic SOA",
  "category": "Amplifiers",
  "nazcaFunction": "my_pdk.soa",
  "widthMicrometers": 500,
  "heightMicrometers": 20,
  "pins": [
    { "name": "in",  "offsetXMicrometers": 0,   "offsetYMicrometers": 10, "angleDegrees": 180 },
    { "name": "out", "offsetXMicrometers": 500, "offsetYMicrometers": 10, "angleDegrees": 0 }
  ],
  "sMatrix": {
    "wavelengthNm": 1550,
    "connections": [ { "fromPin": "in", "toPin": "out", "magnitude": 10.0, "phaseDegrees": 0 } ]
  },
  "amplifier": {
    "smallSignalGainDb": 20.0,
    "saturationOutputPowerDbm": 10.0,
    "noiseFigureDb": 7.0,
    "wavelengthNm": 1550,
    "provenance": "generic",
    "source": "Illustrative values typical of the literature; not a measured device."
  }
}
```

The S-matrix of an amplifier carries the **field** gain: |S21| = sqrt(G0). With
G0 = 20 dB (100×) that is 10.

All fields inside a present section are required. All numbers must be finite.

| Field | Units and constraint |
|---|---|
| `smallSignalGainDb` | Unsaturated power gain G0 in dB, at least 3.02 dB (G0 > 2) |
| `saturationOutputPowerDbm` | Informational only (not simulated): datasheet 3-dB output saturation power, dBm |
| `noiseFigureDb` | dB, at least the 10·log10(2) ≈ 3.01 dB quantum limit |
| `wavelengthNm` | nm, strictly positive; documents where the values hold. Not checked against the simulation wavelength. |
| `provenance` | `generic`, `literature`, `custom` or `foundry` |
| `source` | Nonempty citation or assumption statement; for `foundry`, the qualification document and conditions |

`foundry` is an explicit assertion by the PDK author, not certification by Lunima.
Invalid or incomplete sections fail PDK loading. Placement, save/load, groups and
prefabs keep the description with the component.

## Model

Lunima treats the declared gain as a constant, linear small-signal gain. The
saturation-related fields in the `amplifier` section are kept for file compatibility
and documentation only; they do not change any simulation result.

## What the passivity checks do with declared gain

These rules apply wherever Lunima solves the multi-hop closure: group S-matrices, the
time-domain simulation and the eye/Monte Carlo analyses built on it.

- **Component block**: a declared amplifier passes up to sqrt(G0) field gain and fails
  above it with "exceeds its declared amplifier gain". A group passes up to the
  product of the amplifiers inside it. Undeclared components keep the strict check.
- **Connections** never amplify, also a connection from an amplifier back into itself.
- **Energy guard** at the circuit's ports: a transfer may reach the product of the gains
  of the declared amplifiers on its paths. A transfer with no amplifier on any path keeps
  the bound 1, so tolerated measurement noise in passive parts is still caught.
- **Feedback loops**: a loop that contains a declared amplifier is rejected when its
  spectral radius (the per-hop growth of a circulating field) exceeds 1: it would
  oscillate (lase), so no linear steady state exists. Below that threshold the loop is
  solved exactly and transfers through it are not bounded by the gain product, because
  the resonant enhancement G/(1 − loop gain) is real. Loops of up to 128 pins are decided
  exactly; for larger loops the spectral radius is estimated to about 1e-4, and a loop
  within that band of the threshold is rejected as well (conservatively).

Known limitations:

- The main steady-state canvas simulation does not detect lasing yet; it reports the last
  iterate of a non-converging field (#1695).
- A group containing an amplifier inside a sub-threshold feedback loop can exceed its
  declared product gain; a parent group then rejects it (#1696).
