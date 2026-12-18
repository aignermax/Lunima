# Changelog

All completed features and milestones in Lunima's development.

---

## 0.27.0

- Live code view (experimental): a split pane shows the design as editable Lunima YAML (`lunima: 1`) next to generated gdsfactory and Nazca code. Ctrl+Enter applies text edits as one undo step; invalid edits are refused with a line number. Open it from the toolbar, the canvas-edge button or Ctrl+Shift+Y; full screen, separate window and drag-to-close are supported.
- Optical interconnect link analysis: link budget, BER with finite extinction ratio, required launch power and energy per bit.
- New designs choose their fabrication process on the die itself: a badge with an anchored flyout replaces the dialog, and only the waiting die refuses placement.
- The active canvas tool is visible: per-tool cursor, a cursor label outside Select, Esc steps back to Select, and dragging on empty canvas starts a selection box from any tool.
- Home screen shows the real chapter count and closes via X, Esc or a click outside.
- GDS import review: Apply finishes on the first press instead of jumping back to an earlier step; an edit reopens only its own step and the later ones.
- Landing page in five languages (English, German, Spanish, Japanese, Simplified Chinese) generated from one text source.

## 0.26.0

- Product scope narrowed to linear, passive photonic integrated circuits: layout, linear S-matrix simulation, interference (MZIs, couplers, rings, phase shifters), chiplets and tape-out. Lunima now has three workspaces: Layout, Optics and System.
- Removed the Logic workspace with everything built on it: Make gate, truth tables, the Logic panel and tab, the gate library and gate view, the ISA playground, the cascade check, the logic guided tours and the logic gate examples. Their agent tools and the `logic-and-cpu` plugin skill are gone too.
- Removed field-dependent (nonlinear) S-matrix formulas that referenced pin fields; slider-driven linear formulas are unchanged.
- README, landing page, roadmap, personas, release checklist and media updated to match.

## 0.20.0

- Guided GDS import with visual layer review, reusable layer profiles, component grouping, explicit port interpretation and simulation-model assignment.
- Large-layout previews and canvas rendering use cached overviews, spatial culling and zoom-dependent detail. Selection and route warnings respect overview detail limits.
- Imported components use their actual outlines for placement and routing collisions. Embedded source hierarchies can be exposed as editable children when their geometry and interfaces can be preserved safely.
- Preserved GDS routes have a visible conversion action. Conversion prepares geometry off the UI thread and retains source bend-radius intent.
- Route conversion preserves crossing topology through undo/redo, keeps independent edits separate and stops the whole batch when cancelled.
- Ctrl+A selects the current editable scope in every workspace without overriding text-field selection.
- GDS export supports a separate file per die.
- Tutorials choose a compatible fabrication process and highlight the NAND entry point. Grating-coupler fiber ports are distinguished from routable on-chip ports.

## Core Features

### Physical Design System
- [x] Physical coordinate system (µm positioning)
- [x] Components positioned in micrometers instead of fixed grid tiles
- [x] Physical pins with µm offsets and angle definitions
- [x] Component rotation (0°, 90°, 180°, 270°)
- [x] Grid snapping with configurable grid size

### UI & UX
- [x] Avalonia-based cross-platform UI
- [x] Component placement and connection
- [x] Multi-select (box select + Shift+click)
- [x] Copy/paste (Ctrl+C/V or context menu)
- [x] Delete components and connections
- [x] Keyboard shortcuts (S/C/D/R/G/F/L/P, Ctrl+Z/Y, Ctrl+S) — global, work regardless of focus
- [x] Pin alignment guides (Figma-style visual guides during component placement)
- [x] Zoom to Fit (F key)
- [x] Element locking — Lock components/connections to prevent accidental modification

### Undo/Redo System
- [x] Command pattern implementation
- [x] Full undo/redo support for all operations
- [x] Keyboard shortcuts (Ctrl+Z, Ctrl+Y)

### File Management
- [x] Save/Load designs (.lun JSON format)
- [x] Save As support
- [x] Auto-save support

### Waveguide Routing
- [x] Explicit waveguide routing with S-bends, straight segments, and Manhattan routing
- [x] Automatic routing between physical pins
- [x] Three routing strategies: Straight, S-Bend, Manhattan
- [x] Dynamic loss calculation based on actual path geometry
- [x] Incremental routing — Preserves valid routes when circuit changes

### Component Library
- [x] PDK JSON format — Define JSON schema for PDK component libraries with physical pins
- [x] PDK Loader — Load PDK JSON files and add components to UI library
- [x] Component library search — Fulltext search by name, category, PDK source, or Nazca function
- [x] Component preview — Miniature schematics in component panel showing pin layout
- [x] PDK Management Panel — Toggle PDKs on/off with component count display

### PDK Integration
- [x] SiEPIC EBeam PDK — 12 real components with measured S-parameters, auto-loaded at startup
- [x] Demo PDK with basic components
- [x] Grating Coupler Component — Vertical fiber coupling with Nazca GDS export
- [x] Multi-wavelength S-matrices — Per-wavelength S-matrix data with nearest-wavelength fallback

### Simulation
- [x] S-Matrix light propagation simulation
- [x] Light simulation visualization — Power overlay on connections with color-coded power levels
- [x] Auto-recalculation — Simulation auto-updates when circuit changes while overlay is active
- [x] Per-source laser config — Wavelength and power settings per light source
- [x] Multi-wavelength simulation support
- [x] Parameter sweep — Systematic analysis of component parameter variations

### GDS Export
- [x] Nazca Python export
- [x] Nazca GDS Export Fixes — Chained waveguide segments (no gaps), component rotation, Y-axis transform
- [x] Nazca Integration Tests — Python syntax validation, GDS generation, property-based tests
- [x] Demofab 1:1 Matching — Built-in components match Nazca demofab dimensions exactly with correct origin offsets

### Hierarchical Design
- [x] ComponentGroups & Prefabs — Reusable component groups with external pins
- [x] Frozen waveguide paths in groups
- [x] Hierarchical editing support
- [x] Save groups as prefabs/templates in component library

### Analysis Tools
- [x] Routing Diagnostics Panel — Real-time path validation with JSON export
- [x] Component Dimension Validation — Verify component bounds match pin positions
- [x] Parameter Sweep — Systematic parameter variation analysis

### AI Assistant
- [x] AI Assistant with Claude integration
- [x] Natural language circuit design
- [x] Tool-calling API integration
- [x] AI tools:
  - [x] `get_grid_state` — Inspect current canvas state
  - [x] `place_component` — Place components by type and position
  - [x] `connect_pins` — Connect components via pins
  - [x] `remove_component` — Delete components
  - [x] `group_components` — Create component groups
  - [x] `ungroup` — Break apart groups
  - [x] `save_as_prefab` — Save groups to library
  - [x] `inspect_group` — View internal structure of groups
  - [x] `copy_component` — Duplicate components and groups

### Development Infrastructure
- [x] Dependency Injection — `Microsoft.Extensions.DependencyInjection` with constructor injection
- [x] 1600+ xUnit tests
- [x] Python-based testing tools (`smart_test.py`)
- [x] Semantic code search (`semantic_search.py`)
- [x] Agent development guide ([CLAUDE.md](CLAUDE.md))

---

## Historical Notes

### Project Evolution

Lunima originated from [Connect-A-PIC](https://github.com/Akhetonics/Connect-A-PIC) and has evolved significantly:

- **Decoupled from Godot** — No game engine dependency, pure .NET solution
- **Physical coordinate system** — Move from fixed grid tiles to µm-based positioning
- **Real PDK integration** — SiEPIC EBeam PDK with measured S-parameters
- **AI collaboration** — Built-in AI assistant for natural language design

### Recent Milestones

- **2024-12** — AI Assistant integration with Claude
- **2024-11** — ComponentGroups and hierarchical design
- **2024-10** — SiEPIC EBeam PDK integration
- **2024-09** — Nazca GDS export fixes
- **2024-08** — Physical coordinate system implementation
- **2024-07** — Avalonia UI migration from Godot

---

For upcoming features and roadmap, see [README.md](README.md#roadmap).
