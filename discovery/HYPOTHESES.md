# Strategic hypotheses

Competing directions for Lunima. None of them is assumed to be right. Each is rated only by
evidence (`evidence/`); the strategist may add hypotheses and change statuses but never
deletes one — it sets `status: dropped` with a reason.

Status: `open | testing | supported | weakened | dropped | superseded`

## Review basis — 2026-w53

Read from the supplied snapshots, beginning with CLAUDE.md and its AGENTS.md reference. Only E-2026-w53-01 through E-2026-w53-04 are available as complete evidence entries; all are E1. No E2/E3, analytics, original experiment registrations or results are supplied. README describes capabilities, not independent adoption. Issue excerpts without verified reporter provenance are not E2.

The requested docs/ROADMAP.md, docs/PERSONAS.md, docs/AGENT_BRIDGE.md and architecture review/internal assessments are absent from the snapshots. Persona references below use AGENTS.md's summaries only; no priority order is inferred. No other local files were read. Older output artifacts reference unavailable w51/w52 evidence; those IDs are not carried forward as verified evidence. The current evidence index lists four entries despite the scout introduction calling it empty. previous-week.md reports no run, but the supplied critic.json rejects resurfacing a parked interview as an action; that process caution is applied without treating its older source audit as a w53 audit.

Weekly disposition: build nothing new. No new experiment, spike, opportunity opening or Decision Record is warranted. This conserves attention while existing inquiries await their execution prerequisites; it does not validate H0. Missing direct evidence does not prohibit exploratory interviews. Here the reasons to avoid another registration are overlapping open inquiries, unavailable frozen protocols and no demonstrated approval. Do not chase records, recruit, provide pilot support or repeat approval requests this week.

## H0: Status quo — keep the current direction, build nothing new
- status: open
- statement: The current roadmap (education ladder, visual editor, circuit simulation) is good enough; new strategic initiatives would not pay for their maintenance.
- riskiest assumption: current users stay and grow without new workflows.
- evidence for: none directly. E-2026-w53-03 and E-2026-w53-04 increase the burden of showing differentiated value for expansion, not proof that the status quo works.
- evidence against: none directly; absent analytics cannot establish retention or growth.
- would have to be true: existing linear-photonics workflows produce useful repeat use at sustainable maintenance cost.
- cheapest discriminating test: assess consented eligible-task reuse or non-reuse already supplied under an existing approved inquiry; no new interview or record search this week. Incumbent choice on suitable tasks would weaken H0; no suitable task or no response remains unknown.

## H1: Visual PIC design
- status: open
- statement: Engineers and students want a visual, inspectable PIC editor more than another code-first library.
- riskiest assumption: experts accept a GUI next to KLayout / gdsfactory instead of scripting.
- evidence for: no external preference evidence supplied. README's visual workflows are internal capability descriptions (E0 for demand).
- evidence against: E-2026-w53-03 (E1) documents competing visual placement, wiring and undo. This weakens differentiation, not the proposition that some engineers prefer a GUI.
- would have to be true: Peter gains enough precision and inspection value to offset setup and transfer effort relative to his actual tools.
- cheapest discriminating test: in a future bounded approved inquiry, examine the last layout edit and its actual tool choice before proposing any prototype; adequate incumbent performance weakens switching value.

## H2: Agent-driven PIC engineering
- status: open
- statement: An agent that builds, repairs and simulates circuits in a visible, undoable environment saves designers real time.
- riskiest assumption: agent output is trustworthy enough; GDSFactory+ (gfp-mcp) and Flexcompute already occupy agent workflows.
- evidence for: README's MCP repair demo is internal capability evidence, not independent time savings or demand (E0).
- evidence against: no current indexed external entry tests agent adoption. Internal bridge/undo issue excerpts indicate validation risks but have no established external-user provenance.
- would have to be true: a visible, undoable agent workflow saves total task effort including setup, checking, correction and assistance.
- cheapest discriminating test: first identify an eligible real repair task through an existing approved inquiry; only then compare the same task against its incumbent with a frozen correctness rubric and elapsed-effort baseline. No benchmark registered this week.

## H3: Semantic GDS reconstruction
- status: open
- statement: Turning foreign, flat GDS layouts back into editable components, pins and routes solves a frequent, painful problem.
- riskiest assumption: reconstruction quality on real foreign layouts is good enough to be useful.
- evidence for: E-2026-w53-02 (E1) is adjacent evidence of imported hierarchical-layout reuse; it does not establish a need for flat-layout semantic reconstruction.
- evidence against: no direct refutation. The hierarchical example cannot support the stronger flat-GDS claim; simpler pin annotation/reuse may suffice (agent hypothesis).
- would have to be true: recurring tasks lose necessary semantics, simpler reuse fails, and reconstruction yields correct editable outputs with affordable verification.
- cheapest discriminating test: if the original #1595 protocol and applicable approval become available, use its existing inquiry to distinguish flat recovery from hierarchical insertion. Keep #1598 closed; do not broaden or restart the inquiry now.

## H4: Circuit and system simulation
- status: weakened
- statement: Circuit-level (S-matrix, transient) simulation in the same tool as layout is a reason to choose Lunima.
- riskiest assumption: gdsfactory + SAX and commercial tools don't already cover the need.
- evidence for: README describes integrated linear S-matrix simulation (internal capability claim, E0 for demand); no independent preference or correctness outcome supplied.
- evidence against: E-2026-w53-04 (E1) documents an open-source PIC simulator with layout-plugin extensibility. It weakens novelty-based differentiation, not demonstrated numerical correctness or satisfaction with Lunima.
- would have to be true: Mirko or Priya has a recurring layout-to-simulation task whose total effort improves over the actual incumbent without sacrificing correctness.
- cheapest discriminating test: examine a recent simulation handoff in an existing approved inquiry; if pain is observed, pre-register one linear-circuit comparison using analytic/reference outputs and numerical tolerances before execution. No solver changes or performance claim justified now.

## H5: Multi-chiplet design
- status: open
- statement: Designers need to model several dies connected by edge couplers in one environment, and open tools lack it.
- riskiest assumption: enough designers work on multi-chiplet photonic systems today.
- evidence for: README's chiplet demo is an internal example (E0 for demand); no current indexed external evidence.
- evidence against: none supplied; absence of evidence is not evidence that designers have no need.
- would have to be true: enough Mirko-like designers repeatedly need multi-die process ownership and coupling-loss checks beyond their current workflow.
- cheapest discriminating test: a future bounded approved past-project inquiry about the last actual multi-die design, frequency and workaround; a candidate chiplet validation task alone tests feasibility, not demand.

## H6: Cross-tool interoperability
- status: open
- statement: Moving designs between Nazca, gdsfactory, KLayout, SAX and simulators is painful; a reliable bridge is valuable.
- riskiest assumption: users would adopt a new tool as the hub instead of scripts.
- evidence for: E-2026-w53-02 (E1) reports adding scripted structures and pins to imported hierarchical GDS. E-2026-w53-01 (E1) supplies adjacent checking/pathfinding context, not demonstrated cross-tool switching pain.
- evidence against: E-2026-w53-04 (E1) describes existing layout-plugin extensibility; E-2026-w53-02 also describes an earlier coordinate question resolved by existing cell_iter options. Neither proves a new hub is needed.
- would have to be true: Priya or Mirko repeatedly loses necessary information at a concrete handoff, and a narrow bridge saves more effort than existing scripts.
- cheapest discriminating test: use a future approved existing inquiry to inspect the last handoff and retained output, including cases already solved by scripts. Distinguish hierarchical reuse from H3; no new hub or adapter is proposed.

## H7: Educational photonics software
- status: open
- statement: Universities and learners need a hands-on path into linear, analog photonic circuits (from one component to a taped-out chip); this is Lunima's most distinctive asset.
- riskiest assumption: educators adopt it in courses; learners are a sustainable user base.
- evidence for: no current indexed external evidence of course adoption. README's examples and browser sharing establish only internal capability claims (E0 for demand).
- evidence against: no evidence against linear-photonics education supplied. The maintainer's explicit closure of #1619 is a scope constraint, not a market result.
- would have to be true: educators adopt linear-photonics exercises in actual courses with manageable support and repeat use.
- cheapest discriminating test: if a bounded education inquiry is later approved, examine the last course's actual software selection and exercises. Keep #1611/#1619 closed; never revive the optical-computing ladder under this hypothesis.

## H8: Design-to-fabrication workflow
- status: weakened
- statement: Getting a design from idea to a foundry-ready GDS (PDK, DRC, export) is the bottleneck worth solving.
- riskiest assumption: Lunima can be trusted near tape-out without foundry sign-off tooling.
- evidence for: E-2026-w53-01 (E1) reports historical interconnect clipping/spacing-check questions; it establishes a particular checking problem, not current submission frequency.
- evidence against: E-2026-w53-03 (E1) documents competing integrated DRC/LVS, weakening differentiation based on integrated checks alone. Internal export issue excerpts are reliability concerns, not verified demand or independent fab rejection.
- would have to be true: designers have recurring submission rework Lunima can reduce, with outputs accepted by the relevant independent process checks.
- cheapest discriminating test: assess an organiser-owned result under #1645's original frozen protocol if both are supplied. Export completion, internal checks, organiser acceptance and measured fabricated behaviour remain separate outcomes. No submission or contact is proposed.

## Work classification and decision gates

| Class | Candidate work, not a delivery commitment | Gate / current disposition |
|---|---|---|
| 1. Small safe improvements | Correct stale evidence references and remove the rejected parked interview from this week's action list. Existing export/undo defects belong to maintenance. | Discovery documents only this week; no duplicate implementation tickets or assumption that physics fixes are small. |
| 2. Prototype or benchmark experiments | One MZI simulation via MCP, routing repair, or chiplet validation could test feasibility. The underlying internal assessment and full five-task list are unavailable. | No spike registered. Choose a real task first; freeze baseline, environment, total effort, correctness, failure conditions and timebox before running. Simulation requires numerical reference tests; speed requires a comparable baseline. |
| 3. Strategic changes needing real users | GUI-first versus agent-first, flat-GDS recovery versus narrow interoperability, integrated simulation, chiplets, education or fabrication positioning. | Existing inquiries can compare at least two actual workflows once bounded and approved; E1 overlap and internal demos justify no pursue decision. Current open-opportunity count in the supplied issue context is zero; open none. |
| 4. High-impact changes needing architecture approval | PIR/schema/API changes, major solver or routing rewrites, new dependencies or a central integration hub. | Require measured workflow evidence and explicit maintainer architectural approval before delivery; no approval request this week because no concrete change is justified. |

H6's narrow hierarchical handoff is the most concrete current problem lead, but is one historical E1 account with an existing partial solution. It does not warrant a new hypothesis or reopening the broader H3 opportunity. Future research should compare it with a participant's actual simulation or verification task rather than presuppose the winning workflow. A suitable incumbent, no recurring pain, or verification costs exceeding savings would weaken adoption; missing responses remain inconclusive.
