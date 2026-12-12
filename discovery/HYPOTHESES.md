# Strategic hypotheses

Competing directions for Lunima. None is assumed to be right. Hypotheses are never deleted.
Status: `open | testing | supported | weakened | dropped | superseded`.

## Assessment — 2026-w49

The supplied evidence ledger contains three E1 entries and no indexed E2/E3 entries.
E1 documents an external problem or alternative; it does not validate demand for Lunima.
README.md describes capabilities, not observed adoption or numerical correctness.
No analytics are available. Missing public traces mean unknown use, not non-use.

Source limits: docs/ROADMAP.md, docs/PERSONAS.md, docs/AGENT_BRIDGE.md, the internal
architecture assessment, earlier evidence files and original experiment registrations
were not supplied. Persona labels below are provisional descriptions from CLAUDE.md,
not a claim to have read docs/PERSONAS.md. The previous-week context says no previous
run; the separately supplied critic.json is treated as review feedback. Its references
to w48 and a prior DR cannot substitute for missing source records.

The 2026-11-23 teammate relay is an informal recollection, not an interview transcript
or indexed E2 entry. It suggests incumbent Nazca use, switching friction and limited
interest in Lunima. Relationship and consent remain unresolved; no private participant
details are reproduced here. Stability as the reason for rejection, fine simulation
controls as a demand, and seconds-level simulation performance are unverified.
Issue summaries about workshops are leads to original records, not new indexed E2/E3.
Installed-release findings and the SDD pilot are internal QA, not demand evidence.

## H0: Status quo — keep the current direction, build nothing new
- status: open
- statement: The current roadmap (education ladder, visual editor, circuit simulation) is good enough; new strategic initiatives would not pay for their maintenance.
- riskiest assumption: current users stay and grow without new workflows.
- evidence for: None establishing retention. E-2026-w49-03 (E1) raises the differentiation burden for new generic simulation work, but does not validate the roadmap.
- evidence against: None directly establishing abandonment; unavailable metrics cannot do so.
- what must be true: Existing workflows produce retained, useful engineering output at sustainable support cost.
- cheapest test: Recover #1609/#1620 protocols and existing usage records under #1610. Separate no opportunity, unknown use, explicit non-use and corroborated reuse.
- disposition: Build nothing new this week as a reversible resource decision, not a finding that the current strategy works.

## H1: Visual PIC design
- status: open
- statement: Engineers and students want a visual, inspectable PIC editor more than another code-first library.
- riskiest assumption: experts accept a GUI next to KLayout / gdsfactory instead of scripting.
- evidence for: No indexed demand evidence this week.
- evidence against: No indexed direct comparison. The informal relay raises a switching-cost concern but cannot establish a general preference.
- what must be true: Inspection or editing improves a real task enough to cover setup and checking effort.
- cheapest test: In recovered, approved usage work, identify whether a retained result required the visual workflow and what the designer used instead.
- disposition: No GUI prioritization without the missing persona document and task evidence.

## H2: Agent-driven PIC engineering
- status: open
- statement: An agent that builds, repairs and simulates circuits in a visible, undoable environment saves designers real time.
- riskiest assumption: agent output is trustworthy enough; existing automation can already satisfy the task.
- evidence for: README.md describes MCP and headless capabilities (internal capability context, E0 for demand); no indexed E2/E3.
- evidence against: No indexed agent-versus-baseline result. The informal relay's lack of current AI use weakens an assumption of immediate readiness, not technical feasibility.
- what must be true: Useful independently checked output costs less total human effort, or achieves better task-specific quality at matched effort, than the designer's normal workflow.
- cheapest test: First recover a real task and its existing baseline; do not build a showcase. A later paired workflow comparison must retain normal scripts, automation and assistants in the baseline.
- disposition: AI superiority remains untested. Changing toolchain and agent together measures total workflow utility, not an isolated agent effect.

## H3: Semantic GDS reconstruction
- status: open
- statement: Turning foreign, flat GDS layouts back into editable components, pins and routes solves a frequent, painful problem.
- riskiest assumption: reconstruction quality on real foreign layouts is good enough to be useful.
- evidence for: No indexed evidence for recurring full semantic reconstruction. E-2026-w49-01 concerns export fidelity, not recovery of semantics.
- evidence against: No indexed disproof. Import-request issue summaries do not distinguish black-box reuse from recovery of routes and models.
- what must be true: Frequent consequential tasks require more than geometry and known ports, and recovered semantics reduce total checking work.
- cheapest test: Recover #1595's frozen scope and original import-request provenance. Only within approved scope, distinguish no recent foreign-layout task, adequate black-box reuse and genuine reconstruction need.
- disposition: Keep gds-foreign-layout-import closed; do not broaden #1596 into general pilot recruitment.

## H4: Circuit and system simulation
- status: weakened
- statement: Circuit-level (S-matrix, transient) simulation in the same tool as layout is a reason to choose Lunima.
- riskiest assumption: existing tools do not already cover the need.
- evidence for: No indexed Lunima adoption evidence. Workshop summaries are leads requiring source recovery.
- evidence against: E-2026-w49-03 (E1) documents incumbent component and circuit time stepping, weakening a generic capability-gap argument.
- what must be true: A particular integrated workflow yields useful, correct results with less overall effort than the existing stack.
- cheapest test: Recover a dated task and actual alternative from existing usage records before commissioning a benchmark.
- disposition: Weakening applies to generic differentiation, not proof of equivalence. Field propagation in the informal relay is not interchangeable with circuit S-matrix simulation; do not promise a solver replacement.

## H5: Multi-chiplet design
- status: open
- statement: Designers need to model several dies connected by edge couplers in one environment, and open tools lack it.
- riskiest assumption: enough designers work on multi-chiplet photonic systems today.
- evidence for: README.md describes chiplet capabilities (internal context, E0 for demand).
- evidence against: No indexed demand or incumbent-gap evidence; internal virtual-tape-out proposals do not establish either.
- what must be true: Real multi-die tasks recur and present unresolved interface-validation costs.
- cheapest test: Look for a dated multi-die task in already-known usage records; absent one, defer a technical chiplet demonstration.
- disposition: Unprioritized; no chiplet spike or architecture expansion.

## H6: Cross-tool interoperability
- status: open
- statement: Moving designs between Nazca, gdsfactory, KLayout, SAX and simulators is painful; a reliable bridge is valuable.
- riskiest assumption: users would adopt a new tool as the hub instead of scripts.
- evidence for: E-2026-w49-01 (E1), historical geometry-fidelity report; E-2026-w49-02 (E1), documented model schema incompatibility.
- evidence against: Neither entry measures current frequency, human cost or willingness to adopt Lunima. No direct contradiction was indexed.
- what must be true: A recurring transfer or verification failure is costly, inadequately handled today, and fixable without excessive model/PDK maintenance.
- cheapest test: Recover one already-recorded task, its actual tool versions, workaround, retained output and checking effort before specifying an adapter.
- disposition: Most concrete new problem leads, but still not supported demand. Supporting an existing Nazca workflow through inspectable checks is an agent hypothesis within H6, not a new validated direction or feature order.

## H7: Educational photonics software
- status: open
- statement: Universities and learners need a NAND2TETRIS-style path into photonic computing; this is Lunima's most distinctive asset.
- riskiest assumption: educators adopt it in courses; learners are a sustainable user base.
- evidence for: No indexed educator or learner demand evidence.
- evidence against: None directly. Demonstrations and internal course concepts do not establish teaching adoption or physical-model adequacy.
- what must be true: An actual course needs this digital-photonic exercise and can use its models and installation within teaching constraints.
- cheapest test: Recover existing #1597/#1619 material before any new inquiry; ask about an actual taught exercise only after applicable approval.
- disposition: Keep photonic-computing-course-ladder closed/parked; do not infer adoption from adjacent quantum education.

## H8: Design-to-fabrication workflow
- status: open
- statement: Getting a design from idea to a foundry-ready GDS (PDK, DRC, export) is the bottleneck worth solving.
- riskiest assumption: Lunima can be trusted near tape-out without foundry sign-off tooling.
- evidence for: E-2026-w49-01 (E1) documents a historical export-fidelity problem, not accepted fabrication output.
- evidence against: No indexed external acceptance or demand. Installed-release issue summaries reveal internal reliability concerns, not market validation.
- what must be true: Repeated submission rework is preventable and an independently checked export improves a real designer's workflow.
- cheapest test: Recover #1645's registration and any organiser-owned acceptance record; distinguish internal pre-flight, independent numerical checks and foundry acceptance.
- disposition: Keep first-foundry-submission parked. No fabrication-readiness claim from internal DRC or repeated verification scripts.

## Work classes and gates

| Class | Work eligible for consideration | Gate / this week's disposition |
|---|---|---|
| 1. Small safe improvements | Correct discovery claims, consolidate existing requests, recover registrations and provenance | Documentation only this week. Existing release defects remain in their current delivery queue; do not duplicate issues or imply they are fixed. #1650 remains blocked. |
| 2. Prototype or benchmark | One task-specific fidelity check or paired workflow trial; internal MZI/MCP, routing and chiplet candidates are technical tests only | No new spike. First identify a real task and bound setup, checking, compute and support. Record versions, hardware and baseline; simulation changes require independent numerical references and pre-set tolerances. |
| 3. Strategic change | AI-first positioning, interoperability hub, education focus or design-to-fab focus | Require direct target-user evidence and subsequent productive-use validation. None is justified by these three E1 entries. |
| 4. High-impact architecture | PIR/model schema changes, solver replacement, routing rewrite, API/dependency changes | Measurable baseline and correctness case first, then explicit maintainer architectural approval. No such change requested this week. |

Priority is productive use first, better designs second. A narrow useful subtask can
satisfy the first objective; a full goals-to-export demonstration is not required.
Revisit after recovering existing records or receiving consented direct evidence.
