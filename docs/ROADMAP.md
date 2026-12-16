# Lunima Roadmap — Linear PIC Design, Simulation and Tape-Out

> Tracks the overarching goal of the project and how the open issues fit into it.
> Meta-issue: [#537](https://github.com/aignermax/Lunima/issues/537)

## Vision

Enable anyone — including people without a photonics background — to **design,
simulate, check and eventually manufacture a passive, linear photonic integrated
circuit**:

- Place components, route waveguides, watch the light propagate through the whole
  circuit (already works at PIC level).
- Build sub-circuits from components, chips from sub-circuits and systems from
  chiplets — the same nesting operation at every level (Figma-style components).
- Explore interference directly: Mach-Zehnder interferometers, couplers, rings and
  networks of them, tuned with phase shifters in a linear model.
- Pass a **virtual production check** (rung 8): a model-based check that the design
  would physically work — power budget, noise, variation, DRC/LVS — so anyone can
  verify it without paying for a fab run.
- Tape out the design on an MPW run and hold a real photonic chip in your hands.

Positioning: education first — a Tiny-Tapeout-style learning path for photonic
integrated circuits. The learning, and an honest model of what would come back from
the fab, is the product.

## Product scope: linear photonics only

Lunima is a design and simulation tool for **linear photonic integrated circuits**.
This is a fixed product decision, not a backlog priority:

- **In scope:** passive and actively tuned linear circuits (waveguides, couplers, MMIs,
  interferometers, rings, filters, phase shifters, modulators and detectors as linear
  S-matrix elements), layout, routing, DRC-lite, linear frequency- and time-domain
  simulation, GDS/netlist export.
- **Out of scope:** optical digital logic (gates, adders, latches, memories, processors,
  truth tables, logic levels) and nonlinear optics (saturable absorbers, Kerr or
  intensity-dependent elements, nonlinear thresholds). Do not add these under another
  name, as examples, as simulation modes or through migrations of old designs.

Receiver-side decision thresholds in eye/BER analysis evaluate linear signals and stay in
scope. Issues and PRs that need an out-of-scope capability are closed as not planned.

## Guiding principles

1. **Figma-simple.** Every rung must stay usable for non-photonics people.
2. **Every rung ships standalone.** Each step below is a useful product on its own.
3. **Never build more than the next rung.** Users pull us to the rung after.
4. **Linear simulation, honestly labelled.** The circuit is a network of S-matrices
   solved as one linear system; device data comes from PDKs, FDTD or measurement.
   Every model carries a source label (`foundry` / `literature` / `generic`).

## Rungs

| # | Rung | Status | Notes |
|---|------|--------|-------|
| 0 | PIC canvas, S-matrix sim, light propagation, GDS export (Nazca), S-param import, metal routing, component groups | ✅ exists | |
| 1 | **GDS import with pin detection + optional auto-connect** | 🟡 mostly shipped | Port detection from port layers/labels (#878) and the edge-heuristic fallback (#879) are merged; imported cells arrive as black-box components with real pins, and the full journey (import → pins → route → simulate → save/load → re-export) is pinned as an E2E test (#1001/#1006). Still open: the opt-in "auto-connect all pins" pass (#880). Manual geometry stays the default (#807). Serves external users (Peter) and the vision (cells as reusable building blocks). |
| 2 | **DRC-lite** | ✅ v1 shipped | Design Validation covers bend radius, blocked paths, overlaps, bounds, PDK compatibility — plus min spacing (#899/#915), PDK-driven min width (#926/#931), foundry-cited Cornerstone limits (#920/#924), and per-connection rule sets from each chiplet's own process (#936). Unconnected pins / pin mismatch shipped with #894, and Design Validation is reachable as a menu item (#897/#908). Only the rules that kill real tapeouts — not a full foundry DRC. Added since: component/group footprint overlap (#1308/#1314), waveguide crossings (#1380/#1385), blocked wires frozen inside groups (#1410/#1416), and every finding localized (#1390/#1395). |
| 3 | Hierarchy done right | ✅ core proven | Group → reusable component with exposed pins, prefab library, instances all work; the chiplet-composition journey (#927) proved two group prefabs compose pin-to-pin, simulate and round-trip with correct physics. Load binds groups by Guid; nested duplicate-identifier groups bind their actual child (#1049, #1060/#1065). |
| 4 | Length matching and phase-accurate routing | ✅ shipped | Length matching (#753): kernel (#1003/#1007), canvas actuator (#1008/#1013) and UI (#1021/#1029). Matters for interferometer arms and any phase-sensitive network. |
| 5 | Measurement in the loop | 🟡 partial | Measured S-matrices load back onto drawn components; ONA sweeps, Monte-Carlo and eye/BER analyses run on the same linear model. Open: closing the loop from lab data to PDK parameters. |
| 6 | System / multi-chip layer | 🟡 chiplet foundation complete | Chiplets carry their own process identity: per-chiplet placement scope + per-connection bend floors (#935/#937), persisted process bindings in .lun (#938), per-chiplet DRC rule sets (#936), and per-process GDS interconnects — every routed waveguide exports on its own chiplet's cross-section (#939/#960), closing the multi-process journey #933. The whole chain is pinned by one E2E proof: two chiplets, two processes → per-chiplet DRC → per-process export → Cornerstone pre-DRC (#1010/#1016). Edge-coupler links: facet gap and lateral offset cost coupling (Gaussian overlap, #1238/#1243, #1228), DRC-lite warns on misaligned links with a one-click Align fix (#1219/#1224, #1248/#1253), Two-Chiplets example (#1255/#1261) and guided tour (#1288/#1294). Boards, fibres between chips and photonic I/O devices remain future. |
| 7 | Manufacturing path | 🟡 validation shipped (Cornerstone + openEBL) | MPW tapeout. First target: Cornerstone SiN — the open KLayout pre-DRC deck is vendored with a headless runner and gated proof fixtures (#932), and the bundled SiN PDK carries the foundry-cited gap/width/bend limits (#920/#924). CI installs the KLayout CLI (#1017/#1026), so the foundry-deck proofs run fleet-wide, including the multi-process chiplet proof (#1010/#1016). SiEPIC is a consortium, not a fab — fabrication runs via partner fabs (e.g. the openEBL runs). Student-facing target shipped: SiEPIC EBeam PDK with EBeam MZI and add-drop ring examples (#1310/#1316, #1359/#1364), EBeam-layer export with SiEPIC waveguide cells incl. frozen group paths (#1309/#1315, #1336/#1347, #1351/#1356), DFT markers (#1320/#1325), and a headless openEBL submission/verification check in the Export flyout behind a Lunima pre-flight (#1350/#1355, #1361/#1368, #1384). For other foundries, the fab provides the data (typically under NDA), we build the Lunima PDK JSON and ship it with the software / registry. Connects to #620 (AI-assisted PDK import). |
| 8 | **Virtual production check** | 🟡 stage 1 shipped | Until a real MPW run is affordable, Lunima earns credibility by checking linear designs against physics. Stages, each standalone: (1) absolute power, photodetector, power budget and noise/BER via MCP `power_budget` (see [CHIPLET-POWER-BUDGET-JOURNEY.md](CHIPLET-POWER-BUDGET-JOURNEY.md), [PDK_PHOTODETECTOR.md](PDK_PHOTODETECTOR.md)); (2) declared small-signal amplifiers in the linear model ([PDK_AMPLIFIER.md](PDK_AMPLIFIER.md)); (3) variation and yield over the whole design; (4) one reproducible report: DRC, LVS, budget, noise and variation over N virtual dies. Tracking: #1638. |

## How open issues map to the rungs

- **Rung 8 (virtual production check, #1638).** Rules: every model carries a source
  label (`foundry` / `literature` / `generic`); prefer reusing open source
  (license-checked against MIT, GPL/AGPL only as an external cross-check); absolute
  power is an additional view and never weakens the normalized simulation or its tests.
- Routing quality is still the demo-path risk, but an honest one: every
  blocked-fallback wire in a shipped example is visible to DRC-lite, including wires
  frozen inside groups (#1416). The router detour fix shipped (#1418/#1423), its cost
  is bounded per blocked wire (#1426/#1428), and Design Checks explain blocked wires
  with a sealed-pin / no-free-lane animation (#1421/#1427).
- Rung 1 remainder: #880 (opt-in auto-connect after import); #725 (routing rework:
  direct-first, anytime-A*).
- Rung 7 next: Cornerstone outreach with a DRC-clean artifact (maintainer task).
- PDK strategy (rung 7): #620 (AI-assisted PDK import), #773, #740 (registry/library);
  #772 shipped (#1091) — the Component-Library search links online-registry hits. The
  registry only pays off once it holds content — population (#740/#773) is the real
  bottleneck.
- Onboarding (principle 1): #1048 (one-click Examples) and #768 (examples in release
  bundles) shipped; the Home Examples section starts with the interferometer and ring
  examples; #769 (first-steps tutorial) — guided place → connect → simulate tour from
  the Home "Learn Lunima" entry, plus the chiplet and manufacturing tours.
