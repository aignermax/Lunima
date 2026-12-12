# Strategic hypotheses

Competing directions for Lunima. None of them is assumed to be right. Each is rated only by
evidence (`evidence/`); the strategist may add hypotheses and change statuses but never
deletes one — it sets `status: dropped` with a reason.

Status: `open | testing | supported | weakened | dropped | superseded`

## Review: 2026-w50 (2026-12-07)

Recommendation: build nothing new this week. None of the indexed evidence reaches E2/E3.
An open hypothesis is an unanswered question, not an open opportunity or permission to build.
H2 is weakened specifically on trustworthy engineering output; this is not a failed Lunima trial.
H0 remains open: choosing restraint does not validate the current roadmap or retention.

Scope: this review uses only the supplied file snapshot and teammate notes. AGENTS.md
instructions and the supplied CLAUDE.md apply. docs/PERSONAS.md, docs/ROADMAP.md,
docs/AGENT_BRIDGE.md, the architecture assessment, earlier evidence files and original
experiment registrations were not supplied and were not read. Persona labels below are
provisional descriptions from CLAUDE.md, not a reconstruction of its referenced persona document.
README.md describes capabilities and aspirations, not independently verified functionality or demand.

Evidence discipline:
- E-2026-w50-01, -02 and -03 are E1, as classified by the scout. Their source contents
  are supplied; no independent source audit or technical reproduction was performed here.
- The 2026-11-23 conversation relay is an indirect, recalled single account, with affiliation
  and consent unresolved. It has no indexed evidence ID and is not promoted to E2 or a
  completed interview. No participant-level detail is reproduced here. Treat it as a lead
  for existing approved inquiry only; do not infer a confirmed rejection cause or simulation speed.
- Issue summaries are provenance leads. Workshop-derived requests in #816–#819 may lead
  to direct evidence, but the original transcript and indexing are absent. They do not prove
  independent adoption. Internal release checks, agent findings and SDD work are E0 context.
- Metrics are unavailable. No retention, conversion, time-saving or market-size estimate is justified.

## Comparison and cheapest discriminating tests

These are conditional test designs, not new experiment registrations or execution requests.
Use existing protocols where available; do not retrofit their success/failure thresholds.

| Direction | Available evidence by level | What must be true | Cheapest test and meaningful negative outcome |
|---|---|---|---|
| H0: status quo / restraint | E0 product context; no indexed retention evidence | Existing workflows merit their support cost without expansion | Existing #1609/#1620 records: distinguish retained productive output, incumbent use, no eligible task and unknown response. An eligible task consistently done elsewhere weakens retention, while silence does not establish rejection. |
| H1: visual PIC design | E0 README and persona descriptions; no indexed comparative preference | Inspectability offsets GUI learning and stack-switching costs | Within existing approved inquiry, reconstruct the last design task and what interface actually won. An adequate scripting workflow with no visual bottleneck weakens the proposition. |
| H2: agent-driven engineering | E1 E-2026-w50-02 limits structural validity; E0 bridge capability claims | Verified output saves total effort including setup, checking and repair | First identify a real task from existing records. Only then compare agent-assisted work with the user's incumbent, including ordinary automation; count human checking and assistance. Equal/worse effort or correctness failure is negative. No benchmark is commissioned now. |
| H3: semantic GDS reconstruction | No indexed demand evidence; E0 import issue leads | Full recovered semantics are necessary, not just geometry or labelled pins | Recover #1595's scope before using it. A past task solved by black-box reuse or pin connection is negative for full reconstruction, even if it supports limited import. Keep #1598 closed. |
| H4: circuit/system simulation | E0 README; unindexed workshop and recalled-conversation leads | A recurring circuit-level decision is poorly served by existing tools | Within approved inquiry, identify the last simulation decision, solver/model, setup time, run time and verification. Device-field visualization is not evidence for circuit S-matrix demand; an adequate incumbent weakens differentiation. |
| H5: multi-chiplet design | E0 README and internal task proposals only | Enough reachable designers have recurrent inter-die validation work | Look for a concrete past multi-die task in existing records before creating a benchmark. Single-die work or no consequential inter-die problem is negative for that case. |
| H6: cross-tool interoperability | E1 E-2026-w50-03 demonstrates an incumbent verification bridge | A specific unserved handoff costs more than adding and maintaining Lunima | Compare the last failed handoff with its actual workaround. Existing scripts or version management that solve it cheaply weaken the hub thesis. Supporting an existing stack with an inspectable check is only an agent-generated variant to test, not a new validated direction. |
| H7: education | E0 roadmap proposition; no indexed teaching adoption | Educators have an actual exercise that Lunima improves at affordable support cost | Use existing #1597/#1619 scope and an actual taught exercise. Adjacent quantum education or demo enthusiasm does not validate digital photonic computing coursework. Keep #1611 closed. |
| H8: design-to-fab | E1 E-2026-w50-01 supports an automation problem; E1 -03 shows incumbent coverage | A specific submission bottleneck is unmet and exported output passes an independent check | Existing #1645 organiser-owned acceptance record, if supplied. Local pre-flight or generated geometry alone cannot pass this external-validation question; unavailable records mean unknown, not acceptance. |

## Work classes and attention limits

1. Small safe improvements: this evidence/status correction and accurate limitation wording.
   Existing release defects remain with their current owners; no duplicate implementation
   tickets, UI changes or discovery-driven bugfix work is requested.
2. Prototype/benchmark experiments: MZI simulation via MCP, routing repair and chiplet
   validation are technical candidates only. Their full internal assessment is unavailable.
   Register none this week. A future benchmark needs a selected task, incumbent baseline,
   fixed inputs, total human effort, failure criteria and a bounded cost before execution.
3. Strategic changes: agent-first positioning, a new interoperability hub, semantic
   reconstruction, expanded simulation, education and fab promises need direct user
   evidence before prioritization. Reuse existing inquiry; do not create a recruitment funnel.
4. Architectural approval: engine/IR rewrites, routing policy changes, dependency/API
   breaks and new simulation models require a concrete reviewed proposal and maintainer
   architectural approval. Performance claims require measured baselines; simulation changes
   require independent numerical references, task-specific tolerances and correctness tests.
   No such change or approval request is prepared this week. #1650 remains blocked; the
   separate SDD pilot is not discovery evidence or authorization to release its draft.

The supplied previous-week file says no previous run, while the supplied actions and critic
refer to older findings and DR-0001 whose underlying files are absent. Those references are
not treated as effective decisions or current evidence. Apply the critic's substantive constraints:
no expanded foreign-layout interview, no pilot preparation, no prototype and no recurring
record-chasing. Do not restart the earlier shared 30-minute recovery allowance. If original
protocols, approval state and eligible task records are not already available, park execution
until the maintainer supplies them. A review of these documents is not that earlier pass's result.

No new DR is due: no new commitment, budget or architectural decision is recommended.
Revisit when a consented direct task account, existing experiment result or independent
workflow-validation record arrives. A later test must compare at least two actual candidate
workflows for the Q1 outcome, without counting capability demos as external validation.

## H0: Status quo — keep the current direction, build nothing new
- status: open
- statement: The current roadmap (education ladder, visual editor, circuit simulation) is good enough; new strategic initiatives would not pay for their maintenance.
- riskiest assumption: current users stay and grow without new workflows.
- evidence for:
- evidence against:

Review: No indexed evidence validates retention or roadmap sufficiency. E1 E-2026-w50-02
and -03 favor caution about expansion only; they do not prove H0. Keep open.

## H1: Visual PIC design
- status: open
- statement: Engineers and students want a visual, inspectable PIC editor more than another code-first library.
- riskiest assumption: experts accept a GUI next to KLayout / gdsfactory instead of scripting.
- evidence for:
- evidence against:

Review: No indexed E1–E3 evidence compares visual design with code-first alternatives.
README capability descriptions are E0 context. Keep open; no new GUI prioritization.

## H2: Agent-driven PIC engineering
- status: weakened
- statement: An agent that builds, repairs and simulates circuits in a visible, undoable environment saves designers real time.
- riskiest assumption: agent output is trustworthy enough; GDSFactory+ (gfp-mcp) and Flexcompute already occupy agent workflows.
- evidence for:
- evidence against:
  - E-2026-w50-02 (E1): a separate agent-layout study targets structural validity, not
    performance-qualified output. This weakens extrapolation from generation to trusted
    engineering/time savings; it is not evidence that Lunima itself failed.

Review: E-2026-w50-01 (E1) motivates automation generally, not an agent advantage.
README MCP demonstrations and internal task proposals remain E0 feasibility context.

## H3: Semantic GDS reconstruction
- status: open
- statement: Turning foreign, flat GDS layouts back into editable components, pins and routes solves a frequent, painful problem.
- riskiest assumption: reconstruction quality on real foreign layouts is good enough to be useful.
- evidence for:
- evidence against:

Review: No indexed evidence establishes frequent need for full semantic reconstruction.
#808's unindexed request to load GDS and connect pins is narrower; #813–#815 and #1650
are issue-context leads, not verified independent demand. Keep hypothesis open and opportunity closed.

## H4: Circuit and system simulation
- status: open
- statement: Circuit-level (S-matrix, transient) simulation in the same tool as layout is a reason to choose Lunima.
- riskiest assumption: gdsfactory + SAX and commercial tools don't already cover the need.
- evidence for:
- evidence against:

Review: No indexed E1–E3 entry this week addresses circuit-simulation differentiation.
The supplied workshop issue summaries merit provenance recovery if records arrive, not
an evidence upgrade now. Do not equate field propagation visualization with S-matrix analysis.

## H5: Multi-chiplet design
- status: open
- statement: Designers need to model several dies connected by edge couplers in one environment, and open tools lack it.
- riskiest assumption: enough designers work on multi-chiplet photonic systems today.
- evidence for:
- evidence against:

Review: README features and the internal CPU/chiplet proposal are E0 only. No indexed
external need or commitment; no new benchmark before a consequential real task is identified.

## H6: Cross-tool interoperability
- status: open
- statement: Moving designs between Nazca, gdsfactory, KLayout, SAX and simulators is painful; a reliable bridge is valuable.
- riskiest assumption: users would adopt a new tool as the hub instead of scripts.
- evidence for:
- evidence against:
  - E-2026-w50-03 (E1): Luceda documents an IPKISS-to-DRC/KLayout workflow, weakening
    the assumption that integrated verification requires a new hub. This does not resolve
    arbitrary Nazca/gdsfactory handoffs or establish customer satisfaction.

Review: Keep open with weaker generic differentiation. A narrow, inspectable check alongside
an incumbent is an agent hypothesis only; no indexed direct demand supports it yet.

## H7: Educational photonics software
- status: open
- statement: Universities and learners need a NAND2TETRIS-style path into photonic computing; this is Lunima's most distinctive asset.
- riskiest assumption: educators adopt it in courses; learners are a sustainable user base.
- evidence for:
- evidence against:

Review: No indexed course-adoption evidence. Existing #1597/#1619 remain the place for
answers; keep the hypothesis open and #1611 closed. Do not infer demand from curriculum ambition.

## H8: Design-to-fabrication workflow
- status: open
- statement: Getting a design from idea to a foundry-ready GDS (PDK, DRC, export) is the bottleneck worth solving.
- riskiest assumption: Lunima can be trusted near tape-out without foundry sign-off tooling.
- evidence for:
  - E-2026-w50-01 (E1): PoLaRIS authors describe manual PIC-design limitations; supports
    investigating automation bottlenecks, not Lunima adoption or fabrication acceptance.
- evidence against:
  - E-2026-w50-03 (E1): existing integrated verification raises the differentiation burden;
    offered functionality is not universal PDK coverage or foundry sign-off.

Review: Keep open. #1645 is unresolved in the supplied snapshot. Internal pre-flight,
independent physical validation and organiser acceptance are distinct outcomes.
