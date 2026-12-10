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
| `noiseFigureDb` | dB, at least the 10·log10(2) ≈ 3.01 dB quantum limit |
| `wavelengthNm` | nm, strictly positive; documents where the values hold and sets the ASE photon energy. Not checked against the simulation wavelength. |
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

    P_ASE = n_sp · h·ν · (G − 1) · B_o · m,    n_sp = (NF·G − 1) / (2·(G − 1))

with the linear noise figure NF (from NF = (1 + 2·n_sp·(G − 1)) / G; n_sp → NF/2 at
high gain) and m = 2 polarization modes for an unpolarized receiver. The stated NF is
taken as independent of the operating gain.

Not modelled: gain dynamics and patterning, wavelength dependence of G0,
polarization dependence, back-reflections into the amplifier.

## Generic default (source label: generic)

`SoaModel.Generic`: G0 = 20 dB, P_out,3dB = 10 dBm, NF = 7 dB at 1550 nm. These are
values typical of published SOAs, not one measured device and not foundry data.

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

Gain alone does not make optical logic cascadable: it amplifies a "0" as much as a
"1". Level restoration needs a nonlinear element (#1689).
