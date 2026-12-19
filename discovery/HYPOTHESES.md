# Strategic hypotheses

Competing directions for Lunima. None of them is assumed to be right. Each is rated only by
evidence (`evidence/`); the strategist may add hypotheses and change statuses but never
deletes one — it sets `status: dropped` with a reason.

Status: `open | testing | supported | weakened | dropped | superseded`

## Review: 2026-w51 (2026-12-14)

Only E-2026-w51-01 through E-2026-w51-03 are supplied as evidence entries; all are E1. No E2/E3 or analytics is available. README.md describes capabilities, not independent demand (E0 for discovery purposes). Issue excerpts do not establish external authorship and are not promoted to E2. No hypothesis is supported or actively testing on the supplied record.

Scope: reviewed the supplied snapshot and CLAUDE.md. docs/ROADMAP.md, docs/PERSONAS.md, docs/AGENT_BRIDGE.md, the architecture review/internal assessments, earlier evidence files and original experiment registrations are not supplied. No persona priority, architecture finding, completed benchmark or historical approval is inferred. The five technical candidates mentioned in the task remain candidates, not demand evidence.

Context reconciliation: previous-week.md says no previous run, but supplied actions.json and critic.json contain earlier recommendations. Preserve the critic's conservative scope constraints without treating its historical source summaries as indexed evidence or proof that a recovery pass happened. The current evidence index contains three entries despite the scout introduction calling it empty. Use the actual entries; do not carry forward missing w50 citations.

Recommendation: build nothing new this week. H0 is a reversible attention-allocation choice, not validated retention. Existing returning-tester inquiry #1610 stays parked: no new filing, recruitment, support, contact request or renewed record-recovery allowance. No new DR is due because this preserves the existing recommendation without selecting a new strategic investment. The cheapest tests below are conditional comparisons, not newly registered experiments or authorized work.

## H0: Status quo — keep the current direction, build nothing new
- status: open
- statement: The current roadmap (education ladder, visual editor, circuit simulation) is good enough; new strategic initiatives would not pay for their maintenance.
- riskiest assumption: current users stay and grow without new workflows.
- evidence for:
- evidence against:

- assessment: no indexed evidence for retention or for the maintenance cost of alternatives; E1 competitor coverage alone does not establish that the current roadmap is good enough.
- would have to be true: independent users obtain useful outputs repeatedly without additional workflows or disproportionate support.
- cheapest test: assess already supplied, consented task accounts under #1609/#1620's original criteria once their protocols and approvals are available; an eligible task repeatedly served by another tool weakens H0 for that case. No new search or interviews now.

## H1: Visual PIC design
- status: open
- statement: Engineers and students want a visual, inspectable PIC editor more than another code-first library.
- riskiest assumption: experts accept a GUI next to KLayout / gdsfactory instead of scripting.
- evidence for:
- evidence against:

- assessment: no direct preference or adoption evidence. README.md's visual editor is internal capability context only; E-2026-w51-02 (E1) describes a competing GUI alongside agent workflows and does not resolve GUI versus scripting preference.
- would have to be true: inspection and editing benefits outweigh setup and handoff costs for real engineering tasks.
- cheapest test: in an existing approved task account, compare the actual visual and scripted steps, output retained and checking effort; an adequate incumbent with no unmet visual need weakens the case. No new persona prioritization without docs/PERSONAS.md.

## H2: Agent-driven PIC engineering
- status: weakened
- statement: An agent that builds, repairs and simulates circuits in a visible, undoable environment saves designers real time.
- riskiest assumption: agent output is trustworthy enough; GDSFactory+ (gfp-mcp) and Flexcompute already occupy agent workflows.
- evidence for:
- evidence against: E-2026-w51-02 (E1): PhotonForge's vendor announcement offers MCP/Python agents plus a local GUI, weakening generic differentiation; it does not demonstrate equivalent reliability or disprove Lunima time savings.
- would have to be true: a specific task saves total designer time after setup, checking, correction and assistance, with trustworthy results and recoverable edits.
- cheapest test: first use a consented existing task account to identify an unmet repair or simulation task. Only then consider a bounded agent-versus-current-workflow benchmark with identical inputs, correctness gates and total human-time baseline; failure includes no net time saving. MCP MZI simulation and routing repair are technical candidates only, not selected work.

## H3: Semantic GDS reconstruction
- status: weakened
- statement: Turning foreign, flat GDS layouts back into editable components, pins and routes solves a frequent, painful problem.
- riskiest assumption: reconstruction quality on real foreign layouts is good enough to be useful.
- evidence for:
- evidence against: E-2026-w51-03 (E1): Nazca documents importing a known GDS building block and adding pins manually. This weakens the claim that reuse requires full reconstruction; it does not solve unknown flat-chip reconstruction.
- would have to be true: recurring consequential tasks require recovered components and routes, and black-box import plus pins is inadequate.
- cheapest test: if #1595's original protocol and approval become available, classify already consented cases as no recent task, adequate black-box reuse, or necessary semantic reconstruction within its frozen scope. Keep #1598 closed and do not expand #1596. A reconstruction benchmark is premature without a real unmet task and permitted fixtures.

## H4: Circuit and system simulation
- status: open
- statement: Circuit-level (S-matrix, transient) simulation in the same tool as layout is a reason to choose Lunima.
- riskiest assumption: gdsfactory + SAX and commercial tools don't already cover the need.
- evidence for:
- evidence against:

- assessment: E-2026-w51-01 (E1) records a corrected competitor delay-buffer/order-dependence bug. It supports a correctness-test concern, neither Lunima demand nor a current competitor deficiency. README.md simulation features remain E0 capability context.
- would have to be true: integrated simulation answers a real task better than the user's current workflow, and numerical results remain trustworthy.
- cheapest test: assess an existing consented account of a simulation decision and its actual alternative before a prototype. Any later numerical benchmark must pre-register analytic or independent reference results, tolerances, ordering/delay cases and failure conditions; speed comparisons require the same accuracy gate and a measured baseline. No simulation change is proposed.

## H5: Multi-chiplet design
- status: open
- statement: Designers need to model several dies connected by edge couplers in one environment, and open tools lack it.
- riskiest assumption: enough designers work on multi-chiplet photonic systems today.
- evidence for:
- evidence against:

- assessment: no indexed external demand or evidence of an open-tool gap; README.md's chiplet demo is E0 capability context.
- would have to be true: designers have recurring multi-die coupling/validation tasks that existing tools or scripts fail to serve adequately.
- cheapest test: a consented existing task account identifying actual dies, coupling checks and workaround consequences. No such account means unknown, not rejection. Chiplet validation could later be a technical experiment but cannot establish task frequency or adoption.

## H6: Cross-tool interoperability
- status: open
- statement: Moving designs between Nazca, gdsfactory, KLayout, SAX and simulators is painful; a reliable bridge is valuable.
- riskiest assumption: users would adopt a new tool as the hub instead of scripts.
- evidence for:
- evidence against:

- assessment: no indexed user report of handoff pain. E-2026-w51-03 (E1) is a narrow alternative for known-cell reuse, not evidence that a new general tool hub is needed. README.md's exports show intended capability, not fidelity or demand validation.
- would have to be true: a particular recurring handoff loses important semantics and a Lunima bridge reduces total repair and checking effort.
- cheapest test: identify one source-to-destination handoff and retained output in an existing consented task account; if the existing script is adequate, park the hub proposal. Only an unmet handoff would justify a fixture benchmark measuring geometry, ports, connectivity and model preservation against the current path.

## H7: Educational photonics software
- status: open
- statement: Universities and learners need a NAND2TETRIS-style path into photonic computing; this is Lunima's most distinctive asset.
- riskiest assumption: educators adopt it in courses; learners are a sustainable user base.
- evidence for:
- evidence against:

- assessment: no indexed course adoption, educator problem statement or learner outcome. The internal education proposition is E0; adjacent photonics or quantum teaching would not validate a digital photonic-computing ladder.
- would have to be true: educators use this specific ladder in an actual exercise and its learning benefit exceeds setup/support cost while preserving physical correctness.
- cheapest test: evaluate an actual taught exercise only under supplied #1597/#1619 protocols and applicable permission; distinguish plans from observed classroom use. Keep #1611 closed/parked; no new course experiment or record search.

## H8: Design-to-fabrication workflow
- status: open
- statement: Getting a design from idea to a foundry-ready GDS (PDK, DRC, export) is the bottleneck worth solving.
- riskiest assumption: Lunima can be trusted near tape-out without foundry sign-off tooling.
- evidence for:
- evidence against:

- assessment: no indexed external fabrication acceptance or user submission-pain evidence. Internal pre-flight and export checks are E0, not foundry sign-off. The existence of #1645 does not establish an outcome.
- would have to be true: a supported-process design passes an organiser's own checks and addresses a consequential bottleneck in a real submission.
- cheapest test: assess an organiser-owned acceptance record if supplied with #1645's frozen protocol; missing records remain unknown. Separate successful export, internal pre-flight, organiser acceptance and measured fabricated behaviour. No new submission, pilot or tape-out claim.

## Work classes and gates

| Class | Candidate scope | This week's disposition / gate |
|---|---|---|
| 1. Small safe improvements | Existing bounded release/process-launch defects such as #1653/#1654; evidence/provenance cleanup | Clean up these discovery records only. Leave existing bugs with their owners; no duplicate delivery task or assumption that their current state was verified. |
| 2. Prototype or benchmark experiments | MCP MZI simulation, routing repair, chiplet validation, selected handoff fidelity | None registered. Select one only after an unmet real task is established; measure baseline, correctness, total effort and realistic failure. Internal success remains E0. |
| 3. Strategic changes needing real users | Agent-first positioning, semantic reconstruction, a tool hub, course adoption, simulation-led or fab-led positioning | Park expansion until consented direct task evidence distinguishes at least two actual workflows. E1 competitor descriptions cannot select a winner. |
| 4. High-impact architectural changes | PIR/model or API redesign, routing/simulation engine replacement, new dependencies or remote compute architecture | No rewrite, approval request or implementation proposed. Require measured need, bounded alternatives, numerical tests where relevant and the maintainer's explicit architectural approval before implementation. |

## Attention and evidence discipline

Zero new opportunities opened, experiments, spikes, pages, campaigns, outreach drafts or approval requests. Spend authorization remains 0 USD; the notional 25 USD is not spending permission. The Q1 targets remain unmet on this snapshot, not failed. Retain the existing parked returning-tester guide only; missing registrations prevent any retrospective experiment pass/fail.

When already approved evidence eventually arrives, distinguish independent and workplace-associated use, assisted demos, reported reuse and corroborated retained outputs. Include non-returners, actual incumbent choice and checking/support effort. Silence is unknown; no eligible task is not rejection. A convenience sample cannot estimate retention. A successful subtask cannot jointly validate H0/H2/H4/H6. Preserve original criteria and concrete recall/time/stopping limits; missing criteria must not be invented retrospectively.
