# Optional component amplifier (declared gain element)

Every Lunima component is passive by default: the simulation rejects any component
whose S-matrix outputs more light than it receives. A component with an
`amplifier` section is a **declared gain element**. It may amplify up to its
declared small-signal gain, and the passivity check still rejects it above that
bound. Existing PDKs need no changes.

This is stage 3, slice 1 of the digital production run (#1638). It is a model and
a declaration, not a new simulator: the linear (S-matrix) simulation uses the
small-signal regime, and gain saturation and ASE noise are available as headless
core functions for absolute-power analyses.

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
| `saturationOutputPowerDbm` | Output power at which gain is 3 dB below G0, dBm |
| `noiseFigureDb` | dB, at least the 3 dB quantum limit |
| `wavelengthNm` | nm, strictly positive |
| `provenance` | `generic`, `literature`, `custom` or `foundry` |
| `source` | Nonempty citation or assumption statement; for `foundry`, the qualification document and conditions |

`foundry` is an explicit assertion by the PDK author, not certification by Lunima.
Invalid or incomplete sections fail PDK loading. Placement, save/load, groups and
prefabs keep the description with the component.

## Model (source label: literature)

Gain saturation of a homogeneously broadened amplifier, CW, one wavelength
(G. P. Agrawal, *Fiber-Optic Communication Systems*, chapter on semiconductor optical
amplifiers; M. J. Connelly, *Semiconductor Optical Amplifiers*, 2002):

    G = G0 · exp(−(G − 1) · Pin / Ps)
    P_out,3dB = G0 · ln 2 / (G0 − 2) · Ps

`SoaModel.SaturatedGain` solves the first equation for G on [1, G0] by bisection;
`SoaModel.OutputPowerMw` returns G · Pin. The 3-dB point is exact: at an output of
P_out,3dB the gain is G0 / 2.

Amplified spontaneous emission within an optical bandwidth B_o:

    P_ASE = n_sp · h·ν · (G − 1) · B_o · m,    n_sp = NF / 2

with the linear noise figure NF (high-gain approximation NF ≈ 2·n_sp) and m = 2
polarization modes for an unpolarized receiver.

Not modelled: gain dynamics and patterning, wavelength dependence of G0,
polarization dependence, back-reflections into the amplifier.

## Generic default (source label: generic)

`SoaModel.Generic`: G0 = 20 dB, P_out,3dB = 10 dBm, NF = 7 dB at 1550 nm. These are
values typical of published SOAs, not one measured device and not foundry data.

## What the passivity checks do with declared gain

- **Component block**: a declared amplifier passes up to sqrt(G0) field gain and fails
  above it with "exceeds its declared amplifier gain". A group passes up to the
  product of the amplifiers inside it. Undeclared components keep the strict check.
- **Connections** between components can never amplify; unchanged.
- **Energy guard** at the circuit's ports: with declared gain the bound is the product
  of every declared field gain (a conservative bound for feed-forward paths) instead of 1.
- **Feedback loops**: with declared gain, a loop whose round-trip gain reaches 1 is
  rejected. It would oscillate (lase), so no linear steady state exists.

Gain alone does not make optical logic cascadable: it amplifies a "0" as much as a
"1". Level restoration needs a nonlinear element (#1689).
