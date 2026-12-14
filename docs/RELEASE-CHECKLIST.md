# Release Checklist — Lunima

> Complete the list before every release. Copy it into the release issue, tick items off, and link any failing item to a follow-up issue.
>
> Verification: `auto` = covered by a named test; `manual` = needs a human with the UI. Unmarked items default to `manual`.

## Maintenance rule

Every PR that adds, removes, or materially changes a user-facing feature must update this file. Reviewers should check that the relevant checkbox is present and the expected result still matches the merged behavior.

## Responsive toolbar

- [ ] **auto/manual Feedback:** Toolbar → Feedback (or More tools → Feedback) opens a focused dialog; phone layout keeps a direct entry. Bug/Idea/Praise, optional version/OS, editable exact preview, explicit GitHub draft opening, retained text on failure, full copy fallback above 8,000 encoded URL characters. No issue is submitted by Lunima. Check all five languages, keyboard focus, 390/800/1440 px, and unchanged New/Open/Save access (`FeedbackJourneyTests`, `FeedbackLayoutTests`, `GitHubFeedbackTransportTests`, `ResponsiveToolbarTests`). [Screenshots](pr-media/issue-1819/README.md).
- [ ] **manual — pending independent acceptance, customer automation disabled:** Without coaching, Peter/Jonas finds Feedback while designing, describes a failed route, inspects included data and reaches a GitHub issue draft without losing the design. Worker tests and screenshots do not prove discoverability or customer acceptance.

- [ ] **auto/manual** File actions appear first; desktop toolbar collapses lower-priority groups into one overflow without horizontal scrolling. Probe is direct when space permits. Verify 800–1920 px, English/German, both themes, tour targets and phone swiping (`ToolbarLayoutTests`, `ResponsiveToolbarTests`; manual: browser 1280 px).

## Locked PDK recovery

- [ ] **auto/manual** Locked PDK rows show both process names without hover; keyboard/click opens a flyout with chiplet creation, preselected File → New and PDK help. Chiplet creation is undoable and unlocks the selected PDK; save cancellation preserves the design. (`LockedPdkActionsTests`, `Issue1781LockedPdkScreenshotTests`; manual: native macOS/Linux)

## Component FDTD entry points

- [ ] **auto/manual** Component preview lists invalid pin positions/directions and width warnings below the code; known source lines and Python traceback lines are underlined. Both FDTD hosts reject invalid pins before local solving or cloud estimation, in five languages (`PinGeometryCheckTests`, `PythonDiagnosticLocationTests`, `Issue1782PinGeometryTests`; manual: native desktop on macOS/Linux).
- [ ] **auto/manual** A Meep click submits one run; repeated execution while busy is ignored. Solver chatter stays out of the console (at most five lines for a normal success/error), and Details beside the run status opens the retained raw log. (`Issue1784FdtdLoggingTests`, `FdtdRunLogTests`, `scripts/tests/test_fdtd_logging.py`; manual: real MPI and native file opening on Windows/macOS/Linux.)

- [ ] **auto/manual** Tidy3D records bounded real Hz time samples on the core plane of the first existing task only; estimate and solve use identical monitors. The existing field viewer plays, steps and seeks with physical time in ps, a global-peak field legend and a sampling limitation in five languages. Missing/malformed time data preserves static wavelength maps, mode-power checks and S-parameters (`Tidy3dTimePipelineTests`, `Issue1758TimePlaybackScreenshotTests`, `scripts/tests/test_tidy3d_time_capture.py`, `scripts/tests/test_tidy3d_field_capture.py`). Developer evidence: [issue-1758](pr-media/issue-1758/README.md). No live cloud run or physical-accuracy claim.
- [ ] **independent customer retry pending** Customer automation is disabled. When re-enabled, the independent customer role must retry inspect-result → play/seek → explain source/time/limits on the PR; developer proofs do not establish discoverability acceptance.

- [ ] **auto/manual** Port widths follow declared preview pin widths, then the connected core cross-section; declared-width mismatches remain visible in the shared run status and error console through preparation, estimate, confirmation, progress and completion. Pins without a core end face block preflight. Straight/taper geometry, precedence, rotations, layer selection, preview JSON, all five warning translations, invariant numeric serialization, and bridge port/stub/monitor widths are covered (`ComponentFdtdPortWidthTests`, `Issue1768PortWidthWarningTests`, `scripts/tests/test_fdtd_port_widths.py`; manual: real Meep/Tidy3D runs and native macOS/Linux). The Meep bridge unit test stops at mocked `add_port` arguments; it does not prove actual gplugins extension geometry or a live solver result.

- [ ] **auto/manual** “Check setup” in both FDTD hosts builds a cancellable Meep 2D/3D or local Tidy3D preview, without stepping or cloud upload. Cell/PML, actual source direction and labelled port planes align with geometry; the field overlay defaults on and can be hidden. Cell size includes PML; proximity hints use the free-space centre wavelength and full plane spans. (`FdtdSetupTests`, `FdtdSetupCommandTests`, `Issue1755FdtdSetupScreenshotTests`, `scripts/tests/test_fdtd_setup.py`; manual: real installed Meep/Tidy3D and native Windows/macOS/Linux)

- [ ] Right-click a SiEPIC Y-Branch and a user Nazca raw-code component: the editor shows the same 2D/3D selector, memory estimate/block, progress/cancel and field view as instance settings. 2D stays the default; computed definitions require Save changes. `(auto: Issue1739FdtdSurfaceTests, EditorSMatrixFlowTests)`
- [ ] Cancel an active run: the solver stops, its Docker container disappears, and the previous S-matrix remains unchanged. `(auto: Issue1739FdtdSurfaceTests, Issue1739DockerCancellationTests; manual: real Docker cleanup on each supported OS)`
- [ ] Both component windows continue to share one FDTD request/solve/progress/cancel implementation. `(auto: Issue1739SingleFdtdPipelineTests)`
- [ ] **Layout:** "Component settings…" (≈1120 × 760, min 900 × 600) and the definition editor (≈1280 × 820, min 960 × 640) open as two panes: inspector cards on the left (S-matrix with source chip, Import… / Export… / Reset; editor: definition card whose code editor takes the free height), the shared "FDTD simulation" card (solver, 2D | 3D segmented control, run time · memory · resolution · cell metrics, Tidy3D key inline) and, pinned under the scrolling inspector, an action bar (Check setup, Run FDTD with a solver chevron, run status incl. fallback port-width warnings, progress + Cancel while running, Tidy3D credit confirmation inline) that stays visible however many stored results the S-matrix card lists and the light-field viewer on the right with an empty state before the first run. The splitter resizes the panes; nothing is clipped at minimum size in en/de/ja. `(auto: FdtdWindowRedesignScreenshotTests, Issue1739FdtdSurfaceTests, Issue1742FdtdModeScreenshotTests; manual: drag the splitter, resize to minimum on each OS)`
- [ ] **Playback:** with an animation (Meep or Tidy3D time samples) the viewer toolbar switches heat map | animation and offers play/pause, step and a seek slider; the legend shows the frame's physical time and the sampling note. `(auto: Tidy3dTimePipelineTests, FdtdWindowRedesignScreenshotTests)`
- [ ] **Zoom & pan:** in the light field, the mouse wheel zooms at the cursor (1–32×), dragging pans, double-click fits; the overlay buttons − / % / + / fit do the same around the centre. Outline, setup planes and labels move with the field; a new run, setup preview or the "Show setup" toggle returns to the fitted view; zooming does not stutter on a large 3D field. `(auto: FieldViewportTests, FdtdFieldViewerStateTests, FdtdFieldCanvasZoomTests; manual: trackpad pinch/scroll on macOS, wheel on Windows/Linux)`

## How to use at release time

- [ ] **auto/manual** After restart, a managed custom PDK with one raw-code pin-bounds failure offers “Recover component…” on its PDK row. The localized flyout names the component and exact coordinates in µm; its existing editor opens the stored code. Cancel and invalid saves preserve bytes; correction restores the guide alongside its sibling through placement and `.lun` reload (`CustomPdkSaveJourneyTests`, `PdkRecoveryTests`, `PdkRecoveryScreenshotTests`). Independent customer retry remains pending while customer automation is disabled; worker screenshots do not prove discoverability.

- [ ] Library preview failures show a count and a console link, without duplicated diagnostics. Missing Python/Nazca/gdsfactory offers environment settings; definition errors offer the affected component editor; unknown errors offer only the console. Retry and definition changes clear stale counts. `(auto: PreviewFailureHintViewModelTests, Issue1743PreviewHintScreenshotTests; manual: native desktop on Windows/macOS/Linux)`

- [ ] **auto** Declared-gain steady-state non-convergence reports no valid result and possible lasing feedback, with gain/loss guidance in all five locales; English/German console text wraps without clipping and cancellation stays silent (`NonConvergentCircuitMessageFormatterTests`, `DeclaredGainSteadyStateTests`, `Issue1695DeclaredGainScreenshotTests`).

- [ ] Fresh profile: the first desktop start prepares managed Python and the same preview/export packages as Settings in the background, with an unobtrusive progress indicator. Editing remains available; failure exposes Retry and details; only full health activates the environment and refreshes previews. Reopening retries a failed setup, explicit external interpreters remain unchanged, and exit cancels owned setup processes. `(auto: PythonStartupTests, PythonStartupJourneyTests, ManagedPythonProvisionerTests, UvBootstrapperTests; manual: fresh-machine online download on supported OSes)`

1. Open a release issue / draft PR and paste the checklist below into it.
2. Walk through every manual item in a fresh build on each supported OS (Windows, Linux, macOS) where feasible.
3. Tick an item only after you have observed the expected result.
4. If a manual item fails, file a blocker issue and do not ship the release.
5. For `auto` items, rely on CI unless you touched the related area — then re-run the named tests locally.

---

## Cascade check (passive digital logic, formerly “Fab-Check”)

- [ ] **auto** `FabCheckAcceptanceTests`: load the shipped Full Adder through the desktop loader, open the dock entry, run explicit MCP defaults, compare the complete registered `cascade_check` payload, export and parse JSON. Expected first failure depth: 1; weakest output: H2N2.Y; coverage: 8/8; verdict “Fails after the first gate” naming H2N2.Y (depth 5), where a logical 0 arrives 10.0 dB above the threshold.
- [ ] **auto** `FabCheckViewModelTests`, `FabCheckLifetimeTests`, `FabCheckVerdictTests` and `MarginDepthChartModelTests`: invalid powers/wavelength, unsupported registers/nonlinear models, the 64-combination bound, responsiveness, cancellation, document/input changes, retirement and delayed file-picker completion never publish/export stale success. Infinite margins and missing classes stay explicit. Verdict sentences (fail after the first gate / after N gates, a 0 read as 1 versus a 1 read as 0, pass, partial coverage), chart range/ticks/clamping/hit testing and row → gate selection.
- [ ] **manual** In the Logic and System workspaces, “Cascade check” is a regular Analysis tab next to Logic (one click); other workspaces show it via “Show all tabs”. The tab asks “Do 0 and 1 stay distinguishable after every gate?”. Run the Full Adder: the verdict card answers in one sentence, the margin-over-depth chart shows the first failing depth and rings H2N2.Y, hovering a dot names it, clicking a dot or table row selects that gate on the canvas. Input and column tooltips explain units and meaning. Verify the one-sentence “model check, not hardware signoff” limitation, the collapsible expert assumptions, the help animation and JSON export in all five UI languages (no clipped text at dock heights 300–580 px). Developer screenshots: [issue-1746](pr-media/issue-1746/README.md).
- [ ] **independent customer retry pending** When customer automation returns, retry the exact load/find/explain/export goal on the PR. Developer tests/screenshots are not independent acceptance or discoverability proof.

## Component S-matrix viewer

- [ ] Stored-row provenance wraps across the card without touching Size, including at 400 px width; accepted and rejected overrides export and reimport the matrix actually used with honest provenance. Export stays outside the shared FDTD panel and is disabled without a file dialog. `(auto: ComponentSettingsViewerTests, ComponentSettingsExportTests)`

- [ ] **auto/manual** From Edit Component, open stored S-matrices: viewer belongs to the editor and activates; definition/override/PDK sources agree. Export `.smatrix`, reload, and compare values, ports and provenance (`ComponentSettingsViewerTests`, `ComponentSettingsExportTests`, `ComponentSettingsDialogProvenanceTests`). Check Windows, Linux and macOS window activation.

## Receiver noise and absolute power

- [ ] **auto** A disconnected noisy laser cannot alter the receiver's eye/Q or Monte Carlo eye height; connected-source RIN affects both (`ReceiverRinCaptureTests`).
- [ ] **auto** Registered MCP tools open, configure, simulate, report noise, save and reopen a bundled design with identical complete receiver reports (`NoiseBudgetJourneyTests`).
- [ ] **manual** The existing Eye / BER analysis tab shows received power in W, receiver provenance, responsivity, dark current, bandwidth and effective RIN beside Q/BER, with the full W axis title readable in English and German at 1040 × 720 and 760 × 640 (`EyeReceiverLocalizationTests`, `ReceiverNoiseScreenshotTests`; `docs/pr-media/issue-1642/`).

## 1. Application startup & project lifecycle

- [ ] **auto** Placement ghosts disappear when leaving the canvas, changing tools, disarming/replacing templates or replacing the canvas main model. Continuous placement remains armed inside the canvas; the optical Connect step shows a single detector name (`PlacementPreviewLifecycleTests`, `VisualLearningJourneyTests`).

- [ ] **auto** Optical guidance reveals the exact virtualized library row after layout without duplicate/overlapping containers. Stopping guidance, changing targets or replacing the library cancels pending reveals. Library titles retain their width when row actions appear; Photodetector does not wrap its last letter onto another line (`VisualLearningJourneyTests`, `VisualGuideOverlayTests`).

- [ ] **auto** First-gate guidance demonstrates real kit marquee selection, Group, Make gate, Simulate, NAND, Save and Build. Next cannot skip actions; dies/unrelated groups cannot satisfy them. Closing the editor, losing selection, changing the function and undoing Save expose a valid recovery action; observers detach when dismissed (`FirstGateTourViewModelTests`, `FirstGateVisualJourneyTests`).

- [ ] **auto** First-use optical guidance demonstrates the real compatible library item, placement, pin drag and simulation controls; actions advance only when performed, dismissal is remembered, resume preserves work, and Show target reveals offscreen targets without editing the design. Hidden guidance stops polling and animation. (`VisualLearningJourneyTests`, `VisualGuideOverlayTests`, `OpticalTutorialActionTests`, first-steps onboarding tests.)

- [ ] **auto** Run-program guidance advances only after building/opening/selecting/enabling and three actual photonic ADD results; status text or Next cannot bypass actions. The compact English/German cues point to real ISA controls, an explicit button opens/reopens the ISA window without losing progress, lost prerequisites lead back to the required action, Done acknowledges success, and closed windows release their playback subscription (`RunProgramTourViewModelTests`, `IsaVisualJourneyTests`).

- [ ] **auto** Adaptive crossings default to enabled for fresh/unset preferences; saved true/false values survive restart. Restoring the policy on startup does not start routing or repair (`RoutingSettingsPreferencesTests`, `RoutingSettingsPersistenceTests`, `AdaptiveCrossingToggleTests`).

- [ ] Reopen the 4-bit adder over an existing design, then switch Logic/System repeatedly: unchanged hierarchy subtrees stay intact, replaced nodes release model subscriptions, and removed die surfaces release cached parts even when old model parent links remain. `(auto: HierarchyLifecycleTests, DieSurfaceLifetimeTests, RepeatedExampleLoadTests [Slow])`
- [ ] **auto** Component previews recover after activating a working Python environment without restarting. A shared localized library hint opens Python settings and shows failure details; it clears on recovery. Old in-flight failures cannot block retries, and disk-cache reads retain no completed work (`PreviewEnvironmentRecoveryTests`, `PreviewRecoveryHintTests`).

- [ ] Windows MSI is an x64 package with ICE80 architecture validation enabled, and requires a successful .NET 10 core-runtime compatibility check matching the application's minor roll-forward policy; .NET 8-only and .NET 11-only machines are not accepted. Existing installations remain uninstallable without the runtime. `(auto: WindowsInstallerWorkflowTests; manual: clean-machine prerequisites)`

- [ ] Windows installed-app update uses basic MSI progress (UAC only), preserves its registered install directory, waits for app exit, and relaunches only after installer success. Canceling the unsaved-change prompt launches no updater; portable copies retain manual installation. `(auto: WindowsInstallerWorkflowTests, WindowsUpdaterExecutionTests, UpdateViewModelTests)`

- [ ] Open the 4-bit adder, ALU + RAM, and ALU + RAM + ACC examples: both carry-copy input wires have cached routes through real crossings, the adder's top-level wires have no red fallbacks, and opening needs no routing search. Shifted gates remain clear of crossing bodies and retain their logical connections. `(auto: AdderCachedRoutingTests, LogicGateFourBitAdderExampleTests, AluRamChipExampleTests, AluRamAccChipExampleTests)`

- [ ] Two rotated SiN Edge Couplers connected at their left-facing o2 ports route around the target's left side, entering opposite its outward normal. Bend and Auto reject wrong-way S primitives; ordinary recalculation repairs unedited cached generated arcs, while manual edits and valid quantized A* fallbacks remain preserved. `(auto: SiNEdgeCouplerDirectionTests)`

- [ ] System → New die → Create works through the actual flyout button, closes after creation, and can be undone. The Chiplets list contains real dies; a new or legacy single-chip design shows Die 1 rather than its logic groups. `(auto: NewDieButtonTests, WorkspaceContextTests)`
- [ ] Routing status identifies crossing insertion, route refinement, and conflict repair while elapsed time continues; speculative repair searches do not increment completed connections or retain the initial complex-search label. Cancelled/finished passes ignore late phase updates. `(auto: RoutingPhaseProgressTests, RoutingOrchestratorProgressTests)`

- [ ] Start Lunima without a command-line file → Home screen appears with recent projects and example tiles. `(manual)`
- [ ] Open an example project from the Home screen → design loads and canvas is usable; gate groups sit apart with their pins on their bodies. `(auto: HomeExamplesTests, LogicExamplesLayoutTests)`
- [ ] Home guided tours: first steps (place → connect → simulate), "Watch it compute" (Counter), and "Run a program on your chip" (4-bit adder → ISA playground → photonic multiply) each start from the Home card and advance only on the real user actions. `(auto: TutorialViewModelTests, WatchComputeTourViewModelTests, RunProgramTourViewModelTests)`
- [ ] Home "Learn Lunima" → "Your first gate" (second entry, before "Watch it compute") opens the gate kit (four loose, wired NAND parts) and walks 7 steps: group → Make gate… → Simulate → pick NAND (automatic threshold) → Save as gate → Open in Logic + Build; every step advances on the real action. `(auto: FirstGateTourViewModelTests, HomeLearnTourListTests, MakeGateScreenshotTests)`
- [ ] Golden-design regression gate — every example in `UnitTests/Regression/golden/manifest.json` loads, re-routes, passes DRC-lite, and matches its pinned simulation reference. `(auto: GoldenDesignTests)`
- [ ] Create a new project → an empty canvas with the chosen process / playground is shown. `(auto: FileOperationsProjectLifecycleTests)`
- [ ] Reopen the last project on startup → previous file opens automatically if preference is enabled. `(auto: HomeReopenLastProjectTests)`
- [ ] Save a design as `.lun`, close, and reopen → layout, components, and settings are restored. `(auto: FileOperationsProjectLifecycleTests)`
- [ ] **Save As** writes a new file and makes it the current document (title + later Save target switch to it, standard Save-As semantics); the typed file name arrives complete (first keystroke not lost). `(manual)`
- [ ] Dirty-state marker (`*`) appears in title bar after an edit and clears on save. `(auto: WindowTitleTests)`
- [ ] Check for update banner appears when a newer release is available. `(manual)`
- [ ] Settings → Software Updates → "Receive pre-release versions" is off by default; switched on, the update check offers the newest of the latest stable release and the latest signed `-dev.N` preview; switched off, previews are never offered and no downgrade is forced. `(auto: PrereleaseChannelTests, ReleaseChannelPolicyTests, PrereleaseChannelSettingsScreenshotTests; manual: install a preview MSI over the stable one, then the next stable over it — one entry in Apps & features)`
- [ ] Settings window opens from toolbar and shows all settings pages. `(manual)`
- [ ] Settings → Chip Size: legacy single-chip designs can still apply root dimensions; designs with explicit dies disable the root editor and Apply, directing users to System die properties. Entering a group on a die keeps Apply disabled; returning to a legacy design restores it. Loading saved root dimensions never resizes explicit dies. `(auto: ChipSizeScopeTests; manual: disabled controls and localized explanation)`
- [ ] All main-toolbar buttons have the same height (Import / Export / Tools / AI / Settings match New / Open / Save). `(auto: ToolbarButtonHeightTests)`

## 2. Localization & accessibility

- [ ] Switch UI language in Settings → all menus, tooltips, and status text update without restart. `(auto: LocalizeExtensionLiveSwitchTests)`
- [ ] Status-bar messages re-translate after a live language switch. `(auto: MainViewModelLocalizationTests)`
- [ ] Discarded shell ViewModels and their canvases remain collectible despite process-wide localization subscriptions; live instances still update when the language changes. `(auto: LocalizationViewModelLifetimeTests, MainViewModelLocalizationTests)`
- [ ] Export outputs (scripts, GDS params) use invariant culture for numeric formatting. `(auto: NazcaExportCultureInvarianceTests)`

## 3. Design canvas

- [ ] Pan and zoom the canvas with mouse wheel / trackpad. `(auto: ZoomToFitTests)`
- [ ] Zoom to fit shows the whole design centered in the viewport. `(auto: ZoomToFitTests)`
- [ ] Select, drag, rotate, and delete selected components. `(auto: RotateComponentCommandTests, DeleteComponentCommandTests)`
- [ ] Box-select multiple components and move them as a group. `(auto: BoxSelectionSyncTests)`
- [ ] Undo/redo covers placement, move, rotate, delete, and route edits. `(auto: UndoRedoIntegrationTests)`
- [ ] Canvas context menu offers Edit, Copy, Paste, Group, Make gate…, Ungroup, Rename, Save as Prefab, Delete; "Make gate…" on loose parts groups them first, then opens the Make-gate steps. `(auto: CanvasContextMenuComponentSettingsTests; manual for Make gate…)`
- [ ] Grid snap settings (from Settings) affect placement and movement. `(auto: GridSnapSettingsTests)`
- [ ] Alignment guides appear when dragging a component near another. `(auto: AlignmentGuideViewModelTests)`
- [ ] Probe mode opens the mode-probe flyout at the clicked location. `(manual)`
- [ ] Cut mode / scissors tool splits a waveguide. `(manual)`
- [ ] Transient mode hides the CW power-flow overlay and shows laser on/off controls. `(auto: DesignCanvasSimulationModeActiveTests)`

## 4. Component library & PDK management

- [ ] Component library loads bundled components grouped by category. `(auto: ComponentLibraryViewModelTests)`
- [ ] Search text filters the component library. `(auto: ComponentLibraryViewModelTests)`
- [ ] PDK enable/disable toggles filter the visible components. `(auto: PdkManagerViewModelTests)`
- [ ] Drag a component from the library and drop it onto the canvas → instance is placed. `(manual)`
- [ ] Load a custom PDK JSON from the Tools flyout → new components appear in the library. `(auto: PdkLoaderTests)`
- [ ] Tools flyout: "Compute Modes for Waveguide…" and "Check PDKs against Python…" show a tooltip saying what they do and for whom (all five languages). `(manual)`
- [ ] Create a custom PDK via the left-panel `+` button → PDK file is written and selectable. `(auto: CreateCustomPdkFlowTests)`
- [ ] Delete a custom PDK and restore it from the trash panel. `(auto: PdkTrashViewModelTests)`
- [ ] Edit a PDK's process / layers / materials (forks bundled PDKs as custom). `(manual)`
- [ ] Process window (Library → PDKs → pencil on a PDK row): the wafer is drawn cut open from the PDK's own data, sizes the PDK does not give are hatched, and the legend says "not to scale". Hovering a part shows a plain-language card and lights the same row in "What the chip is made of"; clicking in the drawing or the list selects it in both and fills the inspector. Check CornerStone SiN, SiEPIC EBeam and the demo PDK (no optical waveguide type: banner, schematic core, no width handle) in English and German, and at the minimum size 900×600. `(auto: ProcessCutAwayScreenshotTests, ProcessCutAwayViewModelTests, ProcessStackSceneBuilderTests, CutAwayLayoutTests)`
- [ ] Process window editing: drag the core thickness and width handles (one 10 nm / 0.05 µm step per pixel, Shift for 1 nm / 0.01 µm, Esc cancels), drag the minimum and recommended bend radius in the bend top view and the minimum gap in the gap top view, or type exact values (comma accepted; out-of-range input is refused with the limit). Ctrl+Z / Ctrl+Y undo and redo each drag as one step. A thickness change beyond 5 nm or another core/cladding material shows the "different process" warning after release. Saving a bundled PDK writes a custom copy with exactly these values; the bundled file is unchanged. `(auto: ProcessCutAwayJourneyTests, ProcessValueEditorTests, ProcessIdentityCheckTests; manual: native drag feel on macOS/Linux/Windows)`
- [ ] Process lock prevents mixing incompatible PDKs on the same design. `(auto: PdkManagerProcessLockTests)`
- [ ] Active process label in the status bar reflects the current design process. `(auto: MainViewModelProcessTests)`

## 5. Groups, hierarchy & reusable blocks

- [ ] Create a group from selected components with `Ctrl + G`. `(auto: GroupingWorkflowTests)`
- [ ] A new group's external pins read by direction — IN1, IN2… (west, top to bottom), OUT1… (east), N…/S… (north/south), E… (electrical) — while saved files keep their pin names. `(auto: GroupPinNamerTests)`
- [ ] The right panel's gate section (truth table) appears only while exactly one group is selected; nothing renders otherwise. `(auto: TruthTablePanelRenderTests)`
- [ ] Saving a gate definition updates the Logic canvas automatically: the NAND symbol and current name appear without toggling views; Undo removes the definition, Redo restores it, and renaming updates the displayed name. `(auto: GateDefinitionGraphRefreshTests)`
- [ ] "Make gate…" in the gate section: role chips (in/out/bias/–) with suggested roles and short names, Simulate shows power bars, picking NAND/AND/OR/NOR/XOR/NOT moves the threshold midway between the levels with the margin in dB (overlap warning for a wrong function, manual override + "Use suggested"), Save as gate renames the pins (undoable); Save → Undo → Save still builds a valid gate and Save to library persists the current editor choices after undo; Save to library adds it under Saved Groups, then "Open in Logic ›" opens the Logic tab; (?) help animates roles and threshold. `(auto: MakeGateViewModelTests, GatePinRoleSuggesterTests, GateThresholdAdvisorTests, MakeGateScreenshotTests)`
- [ ] Plain truth-table extraction shows the automatic threshold suggestion (largest power step, margin in dB) with "Use" and an "Open in Logic ›" link. `(auto: GateLinkingTests)`
- [ ] Ungroup a group with `Ctrl + Shift + G`. `(auto: GroupingWorkflowTests)`
- [ ] Rename a group via context menu and see the change in the Hierarchy panel. `(auto: HierarchyRenameTests)`
- [ ] Save a group as a prefab → it appears in the Saved Groups list. `(auto: SaveGroupAsPrefabCommandTests)`
- [ ] Enter group edit mode, edit internals, and exit without losing connections. `(auto: GroupEditModeTests, GroupEditModeIntegrationTests)`
- [ ] Nested groups render and simulate correctly. `(auto: ComponentGroupSMatrixBuilderTests)`
- [ ] Hierarchy panel shows the design tree and selection syncs with the canvas. `(auto: HierarchyPanelViewModelTests)`

### Dies (multi-die assemblies)

- [ ] In Layout, click an empty area of each of two dies with different processes: the library follows that die without selecting or moving its frame. Hover does not switch it. Arming and repeatedly placing a component retains that die's library. `(auto: DieLibraryContextTests)`
- [ ] Arm a Layout-only component, then switch to System: Select mode is active and dies can be moved. A permitted edge coupler stays armed and placeable. `(auto: WorkspaceLibraryPlacementTests)`

- [ ] A single-chip design (every older file) shows its chip as "Die 1": a die frame with its size and the design process. In System a click on the chip selects Die 1 (die properties), double-click and F frame it; the first edit makes it a real die (one Ctrl+Z restores the single chip). The model, file and exports stay single-die until then. `(auto: ChipDieTests, DieCommandTests, DiePersistenceTests, UiFlowDieWorkspaceRulesTests)`
- [ ] System workspace → Chiplets → "New die": pick a process + size preset; the chip becomes "Die 1" and the new die appears to the right with its own process-coloured frame, name, size label and edge zone; one Ctrl+Z restores the single chip. `(auto: DieCommandTests, DieViewModelTests, ChipletAssemblyScreenshotTests)`
- [ ] Selecting a die (Chiplets row or its frame) shows its properties on the right — name, size presets per process + custom, process, PDK checkboxes, edge zone, Zoom to die/Delete — every edit undoable; the library and PDK list only offer what the die's process and PDKs allow. `(auto: DieViewModelTests)`
- [ ] A die is a work surface: in Layout, parts (and saved groups) dropped on a die join it without opening anything; they are selected, moved (they stay on their die), rotated, grouped, deleted and wired right there; dropping between dies places nothing and says why; no red preview over a free spot on a die. In System, double-click on a die (or "Zoom to die") frames it, never enters it. `(auto: DieSurfaceTests, DieSurfaceCommandTests, DieCommandTests, UiFlowDieWorkSurfaceTests)`
- [ ] Outside System (Layout/Optics/Logic) a die is background: a press on its empty area draws a marquee, it is never dragged, deleted or edited there, double-click on it does nothing special, its properties show read-only only when the die itself is selected (a selected part keeps the panel). F frames the content of the current die (selection, cursor, last worked); in System F frames all dies. `(auto: InertDieTests, DieZoomToFitTests, UiFlowDieWorkspaceRulesTests)`
- [ ] Dies are never grouped (Create group disabled with the reason); a die's context menu offers no Edit component, Ungroup, Rename group or Make gate; the hierarchy lists dies with the chip icon, "Die · process" and the process colour dot. `(auto: DieGroupAndMenuRulesTests, HierarchyDieNodeTests)`
- [ ] Changing a populated die process previews incompatible component names and affected connection endpoints. Cancel changes nothing; confirm preserves compatible/unknown-source parts and nested groups, removes incompatible parts and incident live/frozen wires, and one Undo restores all (including legacy chip promotion). Check English/German confirmation buttons. `(auto: DieProcessChangeTests, DieProcessConfirmationTests)`
- [ ] Copy/paste of a die lands it in a free spot next to the others with its parts and wires (one undo step); a die stuck in an overlap can always be moved out. Releasing a moved die is instant (the carrier routing grid rebuilds in the background). Right-click opens the canvas menu on the first click, also with a pixel of jitter or after a middle-button pan. `(auto: DieCopyPasteTests, DieDropResponsivenessTests, UiFlowCanvasContextMenuTests)`
- [ ] Moving a die moves everything on it rigidly: the routes on it are identical afterwards (nothing re-routes); only die-to-die links re-evaluate. Routes stay inside their die. `(auto: DieSurfaceTests, DieWiringPolicyTests, UiFlowDieWorkSurfaceTests)`
- [ ] Wiring across dies: two facing edge couplers become a die-to-die link (the far die aligns, one undo step); any other wire from one die to another is refused with the hint "Chips connect only through edge couplers"; Design Checks flag a legacy cross-die waveguide. `(auto: CrossDieWiringTests, DieWiringPolicyTests, UiFlowDieWorkSurfaceTests)`
- [ ] System workspace: die content is dimmed and locked (clicks select the die; parts, pins and wires cannot be picked); dies are moved, linked and aligned, Run system shows the links with loss. Back in Layout the parts are editable again. `(auto: SystemWorkspaceDieLockTests, UiFlowDieWorkSurfaceTests)`
- [ ] Wire ownership: a wire between K1 and K2 inside group M — drawn outside M — is stored in M (visible when M is entered, moves with M); undo/redo is one step; older files with misplaced wires are re-homed on load. `(auto: WireHomingCommandTests, GroupWireHomingTests, UiFlowDieWorkSurfaceTests)`
- [ ] An edge coupler dropped near a die edge snaps onto it, facet facing out (Alt-drag places freely); one whose facet is not on the edge is a Design Check finding. `(auto: DieEdgeSnapperTests, DieAssemblyCheckerTests)`
- [ ] Dragging a die toward another snaps facing couplers together at 2 µm with a dashed guide and live loss label; on release the link is created (undoable). Selecting the link edits gap (moves the die) and gap medium index. `(auto: DieLinkSnapperTests, DieViewModelTests, UiFlowChipletAssemblyTests)`
- [ ] Old multi-chiplet files open as dies sized to their content; the shipped chiplet examples and "Two Dies - SOI and SiN Edge-Coupler Link" run in System with the link loss shown. `(auto: DiePersistenceTests, TwoDieExampleTests)`

## 6. Routing & connections

- [ ] Unchanged automatic routes tolerate neighbouring padding only inside their own pin corridors, avoiding redundant searches; component bodies and frozen group paths still force rerouting. `(auto: PinCorridorOwnershipTests)`
- [ ] Enabling adaptive crossings in Settings starts one routing pass on the open design without another edit; restoring the preference, opening Settings, or enabling it on an empty canvas does not start a pass. `(auto: AdaptiveCrossingToggleTests)`
- [ ] While a complex route is computing, the status keeps the connection count and advances elapsed seconds; cancellation and completion stop periodic updates and ignore late phase callbacks. `(auto: RoutingOrchestratorProgressTests)`

- [ ] Connect mode draws a waveguide between two pins. `(auto: ViewModels/Canvas/ConnectModeAutoSwitchTests)`
- [ ] A* routing finds a path around obstacles and respects grid ownership. `(manual)`
- [ ] Manual bend handles adjust waveguide shape. `(auto: SegmentShiftCommandTests, BendRadiusCommandTests)`
- [ ] Bend radius cannot be reduced below the active process minimum. `(auto: BendRadiusCommandTests)`
- [ ] Crossing-insertion routes around existing components automatically. `(auto: CrossingInsertionCanvasBinderTests, InsertManualCrossingCommandTests)`
- [ ] Router-placed crossings are temporary: moving a wire end takes its chain out even with adaptive insertion off; user-placed crossings stay. `(auto: TemporaryCrossingTests, AdaptiveCrossingRerouteTests)`
- [ ] Move a gate in the clean 2-bit Counter, then Undo: original crossings, connection order and route geometry return without another search. Joint drags restore their pre-drag wires; Redo still routes the moved layout. Undo during routing drains the cancelled worker before restoring, and late crossing callbacks cannot overwrite it. Empty Undo preserves legitimate pending canvas updates. `(auto: MoveRouteRestorationTests, RoutingOrchestratorProgressTests)`
- [ ] Tools → Clean Up Crossings removes every router-placed crossing, re-routes the wires and is undoable. `(auto: CleanUpCrossingsCommandTests)`
- [ ] Cut mode also cuts a wire coming out of a crossing (router- or user-placed): the halves keep their geometry and the neighbouring router chain stays; undoable. Segment handles work on such pieces too. `(auto: CrossingPieceEditingTests, CutToolCandidateComputerTests)`
- [ ] Dragging a crossing in Select mode slides it along one of its two wires (dominant drag direction, dashed guide + ghost); that wire's pieces only stretch/shrink, the other wire re-routes; a moved router crossing becomes user-owned; one undo step. `(auto: UiFlowCrossingAxisDragTests, MoveCrossingAlongAxisCommandTests, CrossingAxisMovePlannerTests)`
- [ ] Crossing axis drag snaps along the free axis: a port lands exactly on a facing pin's X (horizontal drag) / Y (vertical drag) within 5 µm and the dashed pin guide shows; otherwise the centre follows grid snap (G). `(auto: CrossingAxisSnapperTests, UiFlowCrossingFreeDragTests)`
- [ ] Shift frees a crossing drag — held at the press or pressed mid-drag: the crossing moves diagonally like any component (full pin/grid snapping), all four wires re-route on release; one undo step. While dragging a crossing the status bar shows "Shift: move freely"; the (?) shortcut flyout lists it. `(auto: UiFlowCrossingFreeDragTests)`
- [ ] Deleting a crossing (router- or user-placed) keeps the wires through it, merged; undo restores the crossing and its pieces. `(auto: ChainCrossingMaintenanceTests, DeleteCrossingKeepsWiresTests)`
- [ ] A wire that cannot be routed with its pins stays red and is not retried on every recalculation. `(auto: UnroutableWireTests)`
- [ ] Connection style panel changes curve type, width, radius, and freeze state. `(auto: ConnectionRoutingViewModelShapeTests, ConnectionRoutingStyleEffectTests)`
- [ ] Length matching: Apply a target on a route squeezed between neighbours — the meander folds to the free side (or into the existing detour) and never crosses or crowds another route or component; with no room the panel says so instead of overlapping. The meander bend-radius field (prefilled with at least the process minimum) and the bend handles of a matched route regenerate the meander at the same length. Apply/Clear undo and redo exactly; after moving an end component the next routing pass stretches the route back to its target, or Design Checks lists "Length target not met". `(auto: MeanderCollisionAvoidanceTests, ConnectionLengthMatcherCollisionTests, LengthMatchingUndoAndRadiusTests)`
- [ ] Equalize lengths: open the example "Length Matching - Fiber Array Fan-In", box-select all 16 connections, press **Equalize lengths** in the properties panel — within a few seconds every route has the longest one's length, with large-radius loops only where there is room and no overlaps; one Ctrl+Z restores all routes. A route next to a neighbour that already carries a meander can still be stretched a little (the fold nests inside the neighbour's loop). `(auto: LengthEqualizerTests, LengthEqualizationViewModelTests, FiberArrayExampleTests, MeanderNestingTests)`
- [ ] Equalize lengths, bundle re-lay: in a design where a column of couplers faces a column of chip inputs and some of the routes in between are tangled or needlessly long, box-select the bundle and press **Equalize lengths** with "Re-lay facing pins as a fresh bundle" ticked — every wire gets a fresh route of nested arches at one common length that is shorter than the longest old route, without crossings; connections that loop back to their own column are reported and left alone; mixed waveguide widths become one width; one Ctrl+Z restores routes and widths. `(auto: BundleEqualizationTests, BundleDetectorTests, BundleJogTests, LengthEqualizationViewModelTests)`
- [ ] Length locks: after equalizing, every matched route shows a padlock; clicking one makes all routes locked to the same length glow. With several selected, **Release length lock** drops the lock and keeps the routes (one Ctrl+Z brings it back). Switch the selection to Bend and back to Auto: the bundle is laid out again within a second, without crossings, still at its common length. `(auto: BundleAutoRestyleTests, LengthLockOverlayTests)`
- [ ] Length-lock menu: click a route's padlock — a menu opens at the pointer with the locked length and group size, **Re-equalize group**, **Release lock of this route** and **Release lock of the whole group**. Move an end component of an equalized route far away: the route follows the pins and its padlock turns orange ("Length lock not met"); **Re-equalize group** brings every route of the group back to one length. `(auto: LengthLockActionsTests, LengthEqualizationScreenshotTests)`
- [ ] Equalize lengths, smallest radius: the section has a **Smallest radius** field (default 25 µm, or the process minimum when larger). No new loop or arch is tighter; a route that would need tighter loops is reported instead of coiled up. Zoomed out over a chip full of meanders, panning stays smooth. `(auto: LengthEqualizerTests.Solve_NeverLoopsTighterThanTheRequestedMinimum, RouteGeometryCacheTests)`
- [ ] Undo of connection edits: change a connection's routing style (Auto/Bend/SBend/Cobra) or delete it, then press Ctrl+Z while focus is still in the properties panel (style dropdown or a number field) — the edit is undone and the dropdown shows the restored style. `(auto: UiFlowConnectionUndoFocusTests, LengthMatchedConnectionUndoTests)`
- [ ] Selecting a waveguide shows its insertion-loss breakdown (propagation, bends with radii, junctions, total) in the Properties panel; a tight bend shows more bend loss than a gentle one; the (?) shows light leaking out of a tight bend. `(auto: ConnectionLossViewModelTests, BendLossBreakdownScreenshotTests)`
- [ ] Frozen routes persist through save/load. `(auto: Serialization/LockStatePersistenceTests)`
- [ ] Metal routing (electrical traces) exports with process-defined layers and widths. `(auto: MetalRouting/ElectricalConnectionExportTests)`
- [ ] Design Checks see inside groups at any depth: open "Logic Gate RAM 2x4", run checks → blocked paths inside cells are listed as "Blocked path in group 'CELLx'…" and Next zooms onto them; the groups holding them show a red dashed outline with a "!" badge and the blocked path draws red without entering the group. `(auto: Analysis/Hierarchy/*, ExampleNestedDesignCheckTests, GroupBrokenPathMarkerTests)`
- [ ] Unconnected pins are hints, not issues: hidden by default, the "Show unconnected pins" toggle in the Checks tab shows them (count in brackets) after the real problems. `(auto: DesignChecksPanelNestedTests, DesignValidationMenuCommandTests)`

## 7. Simulation & S-matrix

- [ ] **auto** Logic waveforms identify the hovered signal by highlighting its row, label and trace; clicking a trace selects the nearest existing replay event and pauses playback, while repeated clicks retain the cursor. Empty/narrow plots and label/header clicks do not seek (`LogicWaveformInteractionTests`, `LogicWaveformStripRenderTests`).
- [ ] **auto** Optical level warnings retain their amber title and exact report count in a compact card. Details start collapsed; opening them shows every unchanged warning, level calculation and receiving-pin verdict; closing restores the compact view (`LogicWarningSummaryTests`).

- [ ] Run CW simulation → optical power reaches the expected output ports. `(auto: SimulationModeTests, LightCalculation/TransitiveSMatrixCalculatorTests)`
- [ ] Absolute power: a 1 mW laser through a 3 dB path reports 0.501 mW / −3.00 dBm; sources at different mW scale their outputs by their own power and same-wavelength coherent sources add field amplitudes (√P), distinct ideal wavelengths add absolute powers for both equal and unequal laser powers, while the normalized results stay unchanged. MCP `simulate` reports `powerMw` / `powerDbm` per output. `(auto: AbsolutePowerSimulationTests, AgentAbsolutePowerToolsTests)`
- [ ] Run Transient simulation → time-domain output appears in the analysis dock. `(auto: TimeDomainSimulation/TimeDomainSimulatorTests)`
- [ ] Toggle simulation mode (CW / Transient) from the toolbar combo box. `(auto: SimulationModeTests)`
- [ ] Simulation converges for looped circuits or emits a readable non-convergence message. `(auto: NonConvergentCircuitMessageFormatterTests)`
- [ ] Passivity warnings surface when components produce unphysical gain. `(auto: LightCalculation/SingleHopPassivityCheckerTests)`
- [ ] Run is the simulation on/off toggle in Optics (CW) and System: first press (or L / P) simulates and shows the overlay, Run then looks pressed with "Simulation on" + stop icon and tooltip "Turn simulation off (L, P)"; the next press turns it off. No separate eye button. Optics in Transient starts a transient run on every press; Layout (Run checks) and Logic (Build logic / Logic step) never toggle. `(auto: MainViewModelWorkspaceTests, WorkspaceViewModelTests)`
- [ ] Live simulation: with the simulation on, every design change (connect in Connect mode, delete, move, rotate, parameter edit, group/ungroup, undo/redo, crossing edits) re-runs it once routing has finished — a new wire lights up instead of "no signal", the simulation stays on, the canvas stays responsive (debounced, off the UI thread, a stale run is cancelled). Removing the last light source turns it off with "No light sources found". Opening another design / example / recent project keeps it on and re-simulates the new design; File → New turns it off. `(auto: MainViewModelLiveSimulationTests, LiveSimulationSchedulerTests, UiFlowLiveSimulationConnectTests)`
- [ ] Workspace switch (Layout / Optics / Logic / System) next to Run: one click or Ctrl+1–4 switches; Run's label names the action ("Run checks" / "Simulate" / "Build logic", then "Logic step" once a network with registers is built / "Run system"); the first three presses of L per action show a short "L — <action>" hint under Run that hides itself; the CW/Transient choice appears only in Optics. `(auto: WorkspaceViewModelTests, UiFlowWorkspaceSwitchTests)`
- [ ] Run per workspace: Layout opens Design Checks with results; Optics simulates (CW overlay or Transient tab); Logic builds the network, then each Run steps the clock; System runs the chiplet checks + whole-system CW and shows the chiplet/link strip (process per chiplet, link loss in dB). `(auto: MainViewModelWorkspaceTests)`
- [ ] Dock tabs follow the workspace; "⋯ → Show all tabs" in the dock header brings every tab back; a tab opened by a tour/menu is shown even outside its workspace. `(auto: WorkspaceViewModelTests)`
- [ ] Workspace is saved in the .lun and restored on open; files without one open by content: chiplet links → System, gate groups → Logic, light source → Optics, otherwise Layout (check the Two Chiplets, Logic Gate and MZI examples). `(auto: WorkspaceDefaultsTests, MainViewModelWorkspaceTests)`
- [ ] (?) beside the workspace switch explains the four workspaces in a few sentences each, plus which tools move with the workspace. `(manual)`
- [ ] The active workspace is unmistakable but calm: its hue (Layout steel, Optics cyan, Logic violet, System copper) marks the switch segment, a 2 px line under the toolbar, a faint canvas tint + edge, the status-bar chip and Run; waveguides and power-flow labels stay readable; switching cross-fades (instant with `LUNIMA_REDUCE_MOTION=1`). `(auto: WorkspaceAccentTokenTests, WorkspaceShellRenderTests)`
- [ ] Left rail follows the workspace tool set: Layout shows every section and the full library; Optics lists **instruments only** (couplers / sources, detectors, ONA analyzer) under "Instruments" with a "Place circuit parts in Layout ›" link; Logic shows Gates + Hierarchy only (saved gates, starter gate examples, "Make gate from selection", same link); System shows Chiplets, Hierarchy and PDKs (link at the bottom). The link (and any "show all components" button) switches to Layout with the library open; each workspace remembers the last picked section. `(auto: WorkspaceLeftRailTests, WorkspaceContextTests, GatesPanelViewModelTests, UiFlowWorkspaceToolSetsTests)`
- [ ] No placement backdoor: in Optics an MMI / saved group cannot be armed or dropped, in Logic only gates place, in System nothing — each refusal says "… is placed in Layout … (Ctrl+1)" in the status bar; a template armed in Layout is disarmed on switching. "Place a light source" from Logic/System switches to Optics first. `(auto: WorkspaceLibraryPlacementTests, WorkspaceToolSetTests)`
- [ ] Canvas context menu per workspace: "Edit Component…" only on a real component in Layout and Optics (never on groups / gates); Logic offers "Show in Layout" and "Edit gate…" on an existing gate ("Make gate…" otherwise). `(auto: CanvasContextMenuViewModelTests)`
- [ ] Truth Table / Make gate shows in the properties panel only in Logic and System (exactly one group selected); "Make gate…" from Layout/Optics switches to Logic. Select / Connect / Delete are in the toolbar everywhere; Probe is in the toolbar in Layout and Optics, Cut in Layout / Logic / System — elsewhere each sits under "More tools" (⋯), and X keeps reaching Cut in every workspace. `(auto: WorkspaceContextTests, WorkspacePresentationTests, UiFlowWorkspaceLayoutOpticsTests)`
- [ ] Layout vs Optics on the Mach-Zehnder example: Optics (Run on) shows the light, recedes component bodies (sources/detectors keep full strength and teal names) and opens the dock on Transient; switching to Layout turns the light off, draws bodies at full strength, marks the design-check findings after Run (L) (warning diamonds, info rings on open pins) and opens Design Checks; back in Optics the light returns. The layers icon (Overlays) toggles light / check markers, and each workspace remembers the choice. `(auto: WorkspacePresentationTests, WorkspaceOverlayMemoryTests, UiFlowWorkspaceLayoutOpticsTests)`
- [ ] Logic opens on the gate view: gate symbols (NAND/AND/OR/XOR/NOT, flip-flops for registers, triangles for copies, boxes for anything else) at their physical gate positions, nets as clean wires labelled with signal names, input/output flags, legend top-left. After Run (L) the nets colour by live level (green 1, grey 0, dashed = no level yet) and follow input toggles. Check Half Adder, Counter 2-bit and ALU + RAM + ACC (overview stays calm; zoom in for symbols and labels). `(auto: GateViewGraphExtractorTests, GateViewLayoutTests, GateViewScreenshotTests)`
- [ ] Gates | Physical switch next to Run (and V) flips gate view ↔ physical MMIs/waveguides; picking Cut / Probe in the gate view switches to Physical. Clicking a gate selects its group (Properties follow, Layout shows the same selection); dragging moves the whole gate; double-click jumps to Layout centred on it. Entering Logic on the CPU example stays responsive. `(auto: GateViewViewModelTests, UiFlowGateViewTests, KeyboardHandlerTests)`
- [ ] `auto` **Logic gate connections:** C keeps gate symbols visible; dragging displayed output/input terminals in either direction connects their physical ports. Same-direction, mixed-domain and polarization-mismatched joins leave wires/undo unchanged; cancelled drags preserve wires, and gate movement/undo still work (`GateSymbolConnectionTests`).
- [ ] `auto` **Read-only property precision:** formatted position labels do not round the selected component's coordinates; dragging a selected gate then Undo restores exact model and view-model positions (`SelectedPositionReadoutTests`).
- [ ] Truth Table / Make gate shows in the properties panel only in Logic and System (exactly one group selected); "Make gate…" from Layout/Optics switches to Logic. Probe shows only in Layout and Optics; Select / Connect / Delete / Cut stay everywhere. `(auto: WorkspaceContextTests)`

## 8. Parameter sweep

- [ ] Select a component with a slider, set start/end/steps, and run a parameter sweep. `(auto: ParameterSweeperTests)`
- [ ] Sweep results update and can be exported to CSV. `(auto: SweepCsvExporterTests)`
- [ ] Sweep respects slider min/max bounds from the selected template. `(auto: ParameterSweeperTests)`

## 9. Analysis panels

- [ ] Transient trace visibility toggles preserve chart zoom and existing sample buffers. Tracking long transient or spectrum traces remains responsive; exact samples, interpolated values, duplicate coordinates, and unsorted data retain their tracker behavior. `(auto: TimeTraceVisibilityTests, XTrackingLineSeriesTests; manual: large transient result)`

- [ ] ONA wavelength sweep panel measures transmission across a wavelength range. `(auto: OnaAnalysis/OnaAnalyzerSimulationTests)`
- [ ] Wavelength spectrum panel plots transmission curves. `(auto: WavelengthSpectrum/WavelengthSpectrumViewModelTests)`
- [ ] Spectrum tab "Coherent interference" toggle: EBeam MZI sweep shows fringes (FSR = λ²/(n_g·ΔL)) when on, none when off; the flag round-trips through .lun save/load; (?) help shows the ΔL→fringes animation. `(auto: Integration/EBeamMziSpectrumToggleTests, Persistence/CoherentPropagationPhasePersistenceTests)`
- [ ] Time-domain / transient analysis panel plots signals over time. `(auto: TimeDomainSimulation/TimeDomainSimulatorTests)`
- [ ] Transient initialization shares one peak scan per trace between legend and table, preserving signal filtering, stable peak ordering, and first-peak time; plot buffers are allocated to their final sample count. `(auto: TimeTracePeakTests, TimeTracePlotBuilderTests; manual: large transient result)`
- [ ] Eye diagram panel opens and renders eye metrics / BER. `(auto: EyeDiagram/EyeDiagramBuilderTests, BerEstimatorTests)`
- [ ] Monte Carlo panel runs fabrication-variance sweeps. `(auto: MonteCarloAnalysis/MonteCarloRunnerTests)`
- [ ] Circuit optimization panel suggests and applies component variants. `(auto: CircuitOptimization/CircuitOptimizerTests)`
- [ ] Design validation panel lists and navigates to rule violations. `(auto: DesignValidatorTests, DesignValidationIntegrationTests)`
- [ ] Component dimension diagnostics detect out-of-bounds geometry. `(auto: ComponentDimensionValidatorTests)`
- [ ] Layout compression panel shrinks the design within constraints. `(auto: LayoutCompressorTests)`
- [ ] Analysis output panel shows designated outputs and persists them. `(auto: AnalysisOutput/AnalysisOutputPanelViewModelTests)`
- [ ] Empty optical tabs explain themselves: with no light source, Spectrum / Monte Carlo / Transient / Eye show one sentence + "Place a light source" (arms placement of a grating/edge coupler); with a source but no picked output, Transient / Eye offer "Pick on canvas". `(auto: AnalysisReadinessViewModelTests, MainViewModelWorkspaceTests)`
- [ ] Logic panel lives in the analysis dock's Logic tab: builds the logic network of the loaded design, toggles inputs, steps/runs the clock, and shows timeline + waveform lanes. `(auto: WatchComputeTourViewModelTests, WatchTourCounterExampleTests)`
- [ ] Logic tab empty state lists the groups that are not gates yet, each with "Make gate…" that selects the group and opens the Make-gate steps. `(auto: GateLinkingTests)`
- [ ] Logic tab is laid out for the wide dock: one toolbar row (Build · Step clock / Run / cadence / Reset · Play / Prev / Next / Back to live · status · critical path (?)) above side-by-side columns (inputs | outputs + registers | timeline | waveforms | fan-out warnings), each column scrolling on its own; at a 900 px dock the toolbar wraps and the columns still fit, narrower docks scroll the columns sideways instead of clipping. `(auto: LogicTabHorizontalLayoutScreenshotTests)`

## 10. Component-specific tools & properties

- [ ] Selected-component properties panel shows name, position, size, and type-specific editors. `(auto: Properties/SelectionPropertiesPanelIntegrationTests)`
- [ ] Light-source editor toggles input power and wavelength. `(manual)`
- [ ] Light-source editor shows the laser output power in mW (default 1 mW) under the relative input power, with the emitted power in mW and dBm; the value survives save/reopen and files from older versions open with 1 mW. `(auto: LaserOutputPowerConfigTests, AgentAbsolutePowerToolsTests, LaserOutputPowerScreenshotTests; manual: EN/DE units and contextual illustrated mW/dBm help remain readable, and a disabled source shows 0 mW)`
- [ ] ONA analyzer editor configures sweep range. `(auto: Properties/OnaAnalyzerEditor)`
- [ ] Slider editor appears for components with tuning parameters. `(auto: Properties/SliderEditor)`
- [ ] Parametric formula editors accept and evaluate user equations. `(auto: Properties/ParametricParametersEditorTests)`
- [ ] Component settings dialog opens, shows S-matrix / display / import / FDTD tabs, and saves changes. `(auto: ComponentSettingsDialogViewModelTests)`
- [ ] Port mapping dialog remaps imported S-parameter ports to internal pins. `(auto: PortMappingDialogIntegrationTests)`
- [ ] S-matrix override applies to all instances or a single instance. `(auto: SMatrixOverrideApplicatorTests)`
- [ ] Unlock all elements from the Tools flyout re-enables editing on locked items. `(manual)`

## 11. Mode solver & FDTD

- [ ] Mode solver dialog opens from Tools and runs against the configured Python environment. `(auto: Solvers/ModeSolver/ModeSolverViewModelTests)`
- [ ] Mode-probe flyout shows effective index and mode profile for a clicked waveguide; the header (?) help explains n_eff, n_g, MFD and fiber coupling with the guided-crest animation. `(auto: UI/Issue1486ModeProbeHelpFlyoutScreenshotTests)`
- [ ] Tidy3D static field: credit confirmation includes the first-port core-plane monitor; select two wavelengths, inspect normalized |E|², µm coordinates/source and mode-power consistency. Missing/malformed fields retain S-parameters and clear old field evidence; no time animation is offered. `(auto: Tidy3dFieldPipelineTests, Issue1756Tidy3dFieldScreenshotTests, scripts/tests/test_tidy3d_field_capture.py; manual: independent customer retry when automation resumes; fixtures do not validate live solver physics)`
- [ ] FDTD backend selection dialog lists available environments and toggles Tidy3D settings. `(manual)`
- [ ] After a Meep recalculation in the component settings dialog, "Light field (FDTD)" shows the |E|² heat map on the outline, the wavelength picker swaps it, Play animates the field, the physics-check line agrees with |S21|², and reopening the dialog shows the stored field again (the design file does not grow). `(auto: Solvers/Fdtd/FieldView/FdtdFieldViewModelTests, UI/Issue1682FieldViewScreenshotTests; manual: real Docker run)`
- [ ] The component FDTD dialog offers "Simulation: 2D (fast, approximate) / 3D (accurate)", shows the run-time and memory estimate before the start, refuses a run that cannot fit in memory, shows progress with a working "Cancel run", and tags every stored S-matrix "2D" or "3D" (also after reloading the design). `(auto: ComponentSettings/ComponentSettingsDialogFdtdModeTests, Solvers/Fdtd/RunPlanning/*, UI/Issue1719FdtdModeScreenshotTests; manual: real 3D Docker run of a 90° bend)`
- [ ] After a 3D Meep run, the light field section shows "3D field": the z slice opens inside the core, the slider scrolls through x/y/z with a fixed colour scale, dB and component switch the slice, the 3D view rotates (drag), pans (right-drag), zooms (wheel) and switches to iso-surface, and "Export slice (PNG)" / "Export field data (.npz)" write files that open in an image viewer / `numpy.load`. A 2D run shows no 3D section. `(auto: Solvers/Fdtd/FieldView/Volume/*, UI/Issue1719FieldVolumeScreenshotTests; manual: real 3D Docker run)`
- [ ] **auto** The shared FDTD panel in component settings and the definition editor shows a fixed localized 3D line with accuracy/FlexCredits tooltip for Tidy3D; Meep retains the 2D/3D selector. Switching backends updates both, and cloud results retain their 3D tag (`ComponentSettingsDialogCloudFlowTests`, `Issue1742FdtdModeScreenshotTests`).
- [ ] Docker setup dialog detects or installs a Python/Nazca environment. `(manual)`
- [ ] Python environment manager installs/updates interpreters and the Nazca package. `(auto: PythonEnvironmentManager/PythonEnvironmentManagerViewModelTests)`

## 12. Import

- [ ] Import a GDS layout via the library panel `GDS` button → pins appear on the imported cell. `(auto: Services/GdsImport/GdsImportServiceTests)`
- [ ] GDS import dialog previews the cell hierarchy and lets the user pick placement. `(auto: Services/GdsImport/GdsImportDialogViewModelTests)`
- [ ] Importing a finished layout with the dialog defaults keeps every route frozen and exactly as drawn (core + cladding polygons, mirrored cells mirrored), flat on the canvas; save/reopen keeps it frozen. `(auto: Integration/GdsLosslessFrozenImportTests)`
- [ ] Selecting one imported waveguide → "Re-route selected" re-routes only that waveguide; Ctrl+Z brings the drawn route back. `(auto: Integration/GdsLosslessFrozenImportTests)`
- [ ] Re-routing imported groups drains the previous routing worker before switching canvas scope. Hand-edited routes stay intact; removing a target or replacing a document cannot restore stale objects. Changing edit scope during routing preserves Undo for completed work, including nested groups. `(auto: RerouteImportedRoutesViewModelTests)`
- [ ] Exporting an untouched import writes the drawn polygons verbatim and mirrored cells with `flip=True`. `(auto: Integration/GdsLosslessFrozenImportTests)`
- [ ] Imported components are linked to the design scope (saved in `.lun`). `(auto: Services/GdsImport/DesignScopedGdsComponentServiceTests)`
- [ ] Import a PDK JSON and register its components. `(auto: ViewModels/PdkImport/PdkImportWizardViewModelTests)`
- [ ] Round-trip: export a layout, import it back, and compare geometry. `(auto: Services/GdsImport/GdsRoundTripImportTests)`
- [ ] GDS review, Models stage: a 2-optical-pin cell without a mapped model shows the assumed lossless pass-through hint; pressing "Shape only · no simulation" removes the hint, the Summary lists the cell as shape-only, the import marks it geometry-only (simulation refuses it), and the decision survives save/load. `(auto: Services/GdsImport/GdsShapeOnlyOptOutImportTests, Services/GdsImport/GdsReviewShapeOnlyDecisionTests, Persistence/GdsImportDesignRoundTripTests)`

## 13. Export

- [ ] Nazca Python export produces a runnable script with correct coordinates. `(auto: CodeExporter/SimpleNazcaExporterTests)`
- [ ] A die assembly exports one cell per die (die-local coordinates, outline on layer 999) under an assembly top cell; Export → "Nazca → one file per die" writes one script/GDS per die; single-chip exports are unchanged. `(auto: DieAssemblyExportTests)`
- [ ] GDS export writes a valid GDS file with layers, pins, and cells. `(auto: Export/GdsExportIntegrationTests)`
- [ ] SAX export produces a SAX-compatible Python netlist/script. `(auto: Export/SaxScriptExecutionTests)`
- [ ] gdsfactory export generates a YAML netlist and Python module. `(auto: Export/GdsFactoryExport/GdsFactoryExporterTests, Export/Netlist/GdsFactoryYamlNetlistWriterTests)`
- [ ] PhotonTorch export dialog configures and writes an export script. `(auto: Export/PhotonTorchExporterTests)`
- [ ] Verilog-A export produces a SPICE-compatible model. `(auto: Export/VerilogAExporterTests, Export/VerilogASimulationTests)`
- [ ] Export menu → "Netlist (YAML)" saves the gdsfactory YAML netlist to a .yml file; the status bar confirms. There is no Netlist tab in the analysis dock any more (the Export menu is the single entry point). `(auto: Export/ExportMenuViewModelTests, Export/Netlist/NetlistViewModelTests)`
- [ ] Export menu → "Netlist (YAML) → Clipboard" copies the netlist without a file dialog; the menu stays open while copying, closes only after success, and the status bar confirms. Clipboard failures keep the menu open and show an error. `(auto: Export/ExportMenuViewModelTests, NetlistClipboardMenuTests)`
- [ ] Export guards warn when the design contains broken routes or missing PDKs. `(auto: Export/GdsExportGuardTests, Export/NazcaExportSkipsBrokenConnectionsTests)`
- [ ] Foundry environment selection resolves a working Python/Nazca interpreter. `(auto: Export/GdsExportEnvironmentSelectionTests, Export/ProcessLaunchFactoryTests)`
- [ ] PDK resolution check validates all Nazca functions resolve for export. `(auto: Export/PdkResolution/PdkFunctionResolutionServiceTests)`
- [ ] Export → "Check for openEBL…" exports the design to GDS and reports pass/fail per check (submission + verification) with typed errors; a missing Python toolchain shows the pip hint with a copy button. `(auto: Export/OpenEbl/OpenEblCheckViewModelTests, Export/OpenEbl/OpenEblSubmissionCheckerTests)`
- [ ] openEBL check against a real toolchain passes on a valid EBeam design and fails on an oversized die. `(manual)`

## 14. Layers & geometry

- [ ] Layer list is shown and configurable per PDK process. `(manual)`
- [ ] GDS layer mapping in exported files matches the active process. `(auto: Export/SimpleNazcaExporterConnectionSourceLayerTests)`
- [ ] PDK offset editor calibrates component pin offsets against a reference GDS. `(auto: PdkOffsetEditorViewModelTests)`
- [ ] Component outline polygons render and export correctly. `(auto: Controls/Canvas/ComponentPreview/GdsPolygonRendererTests)`
- [ ] Waveguide companion layers: a demo-PDK design shows a translucent 8 µm trench band (2/0) around every routed waveguide, the band layer can be hidden in the Imported Layers panel, the exported GDS carries the band polygons along straights and arcs, and the Process Management window lists/edits the bands. `(auto: SimpleNazcaExporterCompanionLayerTests, CompanionLayerGdsExportTests, WaveguideCompanionBandScreenshotTests, ProcessManagementCompanionLayerTests; manual: canvas look)`
- [ ] A process `KeepOut` band makes Design Checks flag two wires whose keep-out bands overlap (not at their crossing); shipped examples gain no findings. `(auto: WaveguideSpacingKeepOutTests, ExampleCompanionKeepOutDrcTests)`
- [ ] GDS coordinate comparison tool reports differences between two exports. `(manual)`

## 15. AI design assistant

- [ ] AI assistant panel accepts natural-language requests. `(manual)`
- [ ] AI tools registry exposes fit-to-view and other canvas operations. `(auto: AI/FitToViewToolTests, AI/AiToolRegistryTests)`
- [ ] AI grid service applies tool results to the design model. `(auto: AI/AiGridServiceTests)`
- [ ] AI settings page configures the API key / endpoint. `(manual)`
- [ ] Agent bridge (MCP): off by default; Settings → Agent bridge (MCP) → **Connect Claude Code → Connect** turns it on ("Listening on http://127.0.0.1:39271/mcp") and registers `lunima` in Claude Code (`claude mcp get lunima`); without the CLI the page says so and shows the command. No token by default; with "Require access token" on, requests without it get 401 and the command carries the header. `list_connections` lists the blocked routes, an agent `move_component` is reverted by Ctrl+Z. `(auto: AgentBridge/*Tests; manual: real Claude Code connect on Windows, Linux, macOS)`
- [ ] Claude Code at install/first start: Windows MSI Custom Setup shows "Connect Claude Code" (checked) and after install `claude mcp get lunima` succeeds (when Claude Code is installed); uninstall removes it. macOS .dmg / Linux portable: first start with the CLI installed shows the "Connect Claude Code to Lunima?" bar; "Not now" hides it until the next version. `(manual)`
- [ ] Agent repair tools on *Logic Gate Counter 2-bit*: `list_cut_candidates`, `insert_crossing` (+ undo), `move_crossing_along_axis`, `shift_segment`, `suggest_fixes` → `apply_suggestion`, `save_design` round trip. `(auto: AgentBridgeRepairExampleTests, Category=Slow)`

## 16. Component registry (online)

- [ ] Open Component Registry browser from toolbar or library header. `(manual)`
- [ ] Registry browser fetches the public index and displays components. `(auto: ComponentRegistry/RegistryBrowser/RegistryActiveProcessWiringTests)`
- [ ] Download and register a registry component into the local library. `(manual)`

## 17. Error console, diagnostics & help

- [ ] Error console opens with `F12`, lists errors/warnings, and copies to clipboard. `(auto: ErrorConsoleViewModelTests)`
- [ ] Error badge counts update after validation runs. `(manual)`
- [ ] Routing diagnostics panel highlights blocked paths and detours. `(manual)`
- [ ] GDS coordinate comparison view loads two coordinate JSON exports side by side. `(manual)`
- [ ] Help flyouts for transient and eye workflows appear on first use. `(manual)`
- [ ] Monte Carlo tab (?) help explains fabrication variance and yield; the scatter/histogram animation loops. `(manual)`
- [ ] PDK JSON help page opens from the Tools flyout. `(manual)`
- [ ] ISA playground opens from the Tools flyout; Assemble + Step runs count-to-5 to ACC = 5; Reset restores PC = 0. `(manual)`
- [ ] ISA playground hint offers Open suitable example, preserves unsaved-design Save/Discard/Cancel, then offers Build logic network as an explicit next step. Missing examples report a readable message; English/German buttons fit the default window. `(auto: IsaExampleActionTests, IsaPlaygroundExampleActionTests, LocalizationCompletenessTests)`
- [ ] ISA playground editor shows line numbers and highlights the current step in place (green bar follows Step); no second program listing beside the machine state. `(auto: IsaProgramEditorTests)`
- [ ] ISA playground Run auto-steps count-to-5 to "halted after N steps" with ACC = 5; Stop mid-run freezes PC and re-enables Step. `(manual)`
- [ ] ISA playground "Compute ADD on the photonic chip" toggle: disabled with a hint before a build; after building the 4-bit adder example in the Logic tab it runs count-to-5 to ACC = 5 and the status names the photonic adder. `(manual)`
- [ ] ISA playground photonic ADD: each ADD step shows operands and result in binary with the light-travel time in ps (e.g. `0001 + 0001 = 0010`); the header names the photonic adder while the toggle is on, the golden model otherwise. `(manual)`

## 18. Cross-platform sanity

- [ ] All export scripts run on the named interpreter across Windows, Linux, and macOS. `(auto: Export/PythonConfigurationIntegrationTests)`
- [ ] No direct `ProcessStartInfo` / `Process.Start` calls outside sanctioned launchers. `(auto: Architecture/CrossPlatformProcessLaunchTests)`
- [ ] File paths use `Path.Combine` and OS-appropriate separators. `(manual / code review)`

## 18a. Web app (browser)

- [ ] The web app publishes and boots in headless Chrome without page errors, unhandled exceptions or error-console errors, with the bundled PDKs installed. `(auto: Web app workflow — scripts/web/run_web.py --smoke)`
- [ ] Startup on the browser host skips the Python search, managed-Python setup, update check, Claude Code prompt and Python component previews; the library shows schematic previews without a Python hint. `(auto: ShellActivationTests.BrowserHost_SkipsPythonSearchAndUpdateCheck, GdsPreviewRenderServiceTests.TryGetPreview_RendererUnavailable_NeverRendersOrReportsFailure)`
- [ ] `python3 scripts/web/run_web.py` opens Lunima in Chrome, Firefox and Safari: the Home card appears, a placed component can be selected and moved, two pins connect in Connect mode, and Optik → Simulation lights the route. Keyboard shortcuts (Ctrl+Z/Y, Delete, Ctrl+1…4) and panel splitters work. `(manual)`
- [ ] In the web app, dialogs open as in-page frames: the save prompt, renaming a group template, the process picker and the settings (grid, routing, chip size, interconnects, language — no Python, update or AI pages). Enter confirms, Escape cancels, typing reaches the text boxes and editor shortcuts do not fire behind a frame. `(auto: InPageDialogPresenterTests, WindowlessShellWiringTests; manual: one pass in Chrome and Firefox)`
- [ ] In the web app, "Save" asks for a file name and downloads the `.lun`; "Open" uploads a `.lun` and loads it; saving again downloads the new version. `(manual)`
- [ ] In the web app, every desktop-only feature (AI assistant, GDS import, PDK editor, component editor, openEBL check, export options, ONA window) shows the "Only in the desktop app" prompt; "Download Lunima" opens the releases page and "Download design (.lun)" saves the design. `(auto: WindowlessShellWiringTests, DesktopOnlyFeatureViewModelTests; manual: click through once)`
- [ ] In the web app, the Home card lists the examples a moment after start; opening one (Mach-Zehnder, a logic gate) works and the learning path chapters find their example designs. `(auto: Web app workflow — the smoke waits for "Examples ready"; manual: open two examples)`
- [ ] In the web app, switching the language to 日本語 or 简体中文 shows real glyphs (no boxes), and the language and other settings survive a page reload. `(auto: CjkWebFontCoverageTests; manual: switch, reload)`
- [ ] The toolbar's link button ("Copy share link") copies a link; opening it in a fresh browser profile shows the same design as an unsaved copy, without the Home card. A cut-off link reports a damaged link and leaves the app usable; the 4-bit adder is refused with a hint to send the `.lun`. On the desktop the link points at `https://lunima.org/app/`. `(auto: DesignShareLinkTests, ShareLinkViewModelTests, ShareLinkRoundTripTests, ShareLinkResponsivenessTests; manual: share the Mach-Zehnder example from desktop and web, open it in another browser)`
- [ ] On a phone or tablet: a tap selects, a one-finger drag moves a component or pans empty canvas, two fingers pan and pinch-zoom around their centre, a long press opens the context menu; the page itself never zooms, scrolls or pull-to-refreshes. On a phone in landscape the side panes collapse and the toolbar's Library / Properties toggles bring one back, toolbar buttons are fingertip-sized and the toolbar scrolls with a swipe. Mouse and trackpad behave as before. `(auto: TouchGestureControllerTests, PinchZoomMathTests, CompactLayoutViewModelTests, UiFlowTouchGestureTests, WebMobileLayoutScreenshotTests; manual: iOS Safari and Android Chrome in landscape, shared Mach-Zehnder link)`
- [ ] The desktop editor is unchanged by the shared shell: windows, dialogs, shortcuts (also with focus inside a docked panel) and splitter widths behave as before. `(auto: ShellControlAnchorContractTests, UiFlowPanelSplitterTests, MainShellView screenshot tests; manual: one pass per OS)`

## 18b. Links and files open in the desktop app

See `docs/DESKTOP-HANDOFF.md`.

- [ ] `lunima://` links, start arguments and clipboard handoffs: small designs ride in the link, large ones go through the clipboard (hash checked), `.lun` paths and `file://` URIs open as before. `(auto: DesktopLaunchLinkTests, LaunchRequestParserTests, LaunchRequestOpenerTests)`
- [ ] A second start with a link or file hands it to the running window and exits; a plain start still opens a new window; the waiting instance takes over when the first one exits. `(auto: SingleInstanceChannelTests, DesktopLaunchHostTests)`
- [ ] Windows MSI: after installing, `start lunima://open` in a terminal starts Lunima, and double-clicking a `.lun` in Explorer opens it with the Lunima icon. Uninstalling removes both. `(manual)`
- [ ] Windows portable zip on a machine without the MSI: the first start registers the copy for the current user (Settings → Links and files shows "This copy"); with the MSI installed, the portable copy leaves the MSI registration alone and offers "Use this copy". `(manual)`
- [ ] macOS: after copying Lunima.app to Applications and starting it once, `open lunima://open` and double-clicking a `.lun` in Finder open it — also while Lunima is already running (the design arrives in the open window). `(auto: Packaged app smoke checks Info.plist; manual)`
- [ ] Linux tarball: the first start writes `~/.local/share/applications/lunima.desktop`; `xdg-open lunima://open` and double-clicking a `.lun` in the file manager open Lunima; a second copy shows "Another Lunima" in Settings → Links and files. `(auto: LinuxShellRegistrationTests; manual: one desktop, GNOME or KDE)`
- [ ] Web app: "Open in app" (toolbar, right) and the shared-design banner hand the design over; with Lunima Desktop installed the browser asks "Open Lunima?", the card says "Continue in Lunima Desktop" and the design opens there as an unsaved copy — also a large example (4-Bit Adder, clipboard handoff). Without it, the card offers the installer for this OS after about 2.5 s; "Try again" and "Download design" work. Phones show neither entry point. `(auto: OpenInDesktopViewModelTests, DesktopDownloadsTests, WebToDesktopHandoffTests, OpenInDesktopScreenshotTests; manual: Chrome or Edge, Firefox and Safari on one OS each)`
- [ ] Web app, "only in the desktop app" prompt (e.g. PDK import): "Open in Lunima Desktop" is the primary action and shows the handoff states in place. `(manual)`

## 19. Performance & stability

- [ ] Import a hierarchical GDS without expanding its cells. Place and route through empty space inside an outlined cell; actual polygon bodies and their clearance remain blocked, including after rotation/mirroring. Check single/multiple drag and library placement previews.
- [ ] Select an imported cell and use the visible canvas action to split into source components. Own-cell geometry, layers, ports and collision occupancy survive; Undo/Redo and save/reload preserve the result. Unsupported/connected cells explain the refusal without changing the design.
- [ ] Select a preserved imported route: the conversion action is visible over the canvas without opening a context menu. Conversion remains explicit; Undo restores original source polygons.

- [ ] No `[RelayCommand]` on `MainViewModel` blocks the UI thread longer than 100 ms against the shipped 4-bit-adder example. `(auto: ResponsivenessBudgetTests)`
- [ ] Large design (> 500 components) opens without UI hangs. `(manual)`
- [ ] Memory usage remains stable after repeated open/save cycles. `(manual)`
- [ ] Crash during simulation shows a readable error in the console rather than a hard exit. `(manual)`

---

## Sign-off

- **Tester:** ___________________
- **Build / version:** ___________________
- **Date:** ___________________
- **Blockers:** ___________________
- **Approved for release:** ☐ Yes  ☐ No

- [ ] Connect two chiplets guidance: Skip/completion releases the receiver position subscription; restarting records a fresh baseline without duplicate handlers.

- [ ] System chiplet guide: real simulation, receiver move, checks, alignment and New die actions drive progress; Next cannot bypass them. Verify receiver drag demonstration, System/Chiplets/New die targets, EN/DE concise cues, undo recovery, and canceled unsaved-work prompt.
- [ ] Store a number guidance points at the actual D0, LOAD and A checkboxes; a fresh clock write (including the same word), LOAD off and address away/back are required. Missing controls offer explicit recovery; Skip and input Reset release observers. Verify English/German real-click flow and unsaved-example cancellation. Store/Watch/ISA example starts fit once after the analysis dock opens; cancelled or superseded starts preserve the current viewport.

### Watch it compute: real control actions

- [ ] Start Watch it compute in English and German. The compact cue and animated pointer identify Build logic network, Step clock, Run and Stop; no Next button can skip these actions.
- [ ] Follow the real Counter buttons without changing input toggles. Clock events and register values change, Run starts, Stop preserves the committed state, and Done closes the summary.
- [ ] Hide the analysis dock or leave Logic during the guide. Show Logic controls restores the workspace/tab without rebuilding or modifying the circuit; hiding a running dock must not count as pressing Stop.
- [ ] Invalidate the built logic network during the guide. Guidance returns to Build instead of pointing at disabled clock controls.
- [ ] Home visibly offers the first optical circuit with a Place → Connect → Light sequence in all five languages. The real entry starts guidance without replacing existing work; New/Open remain available and the complete German/Spanish cue fits at 1000 px. The complete Home card also fits a 760 px laptop window. `(auto: HomeOpticalEntryTests, HomeCompactLayoutScreenshotTests, HomeLearnTourListTests, FirstUseGuidanceTests)`
