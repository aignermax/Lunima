# S-matrix exchange

The component S-matrix viewer exports **`.smatrix`** files. Choose **Export S-matrix…**,
then use **Load S-matrix** to load the file into a component with matching port names.
The viewer remains a nonmodal window owned by the editor that opened it.

The file is UTF-8 JSON using the native `ComponentSMatrixData` representation:

- `SourceNote`: original provenance, or `null` for the PDK default.
- `Dimensionality`: original `2D`/`3D` tag, or `null`.
- `Wavelengths`: object keyed by positive integer wavelengths in nanometers.
- Each wavelength contains `Rows`, `Cols`, `PortNames`, `Real` and `Imag`.
- `Real` and `Imag` are flat row-major arrays: **S[output, input]**.
  Port names identify both row and column order. All wavelengths describe the same ports.

JSON numbers retain the full double precision of the effective numeric matrix.
The export includes definition wavelengths plus stored overrides; overrides take
precedence at matching wavelengths. The source note follows the active override,
otherwise the component definition. This is the existing matrix-set provenance
model, not independent provenance per wavelength.

Slider-only models export the current numeric values. Field-dependent models
cannot be represented as fixed matrices and display an explanation instead.
File writing runs in the background and replaces the destination only after a
complete validated write. No solver run is required to export.
