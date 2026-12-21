# Strategic hypotheses

Competing directions for Lunima. None of them is assumed to be right. Each is rated only by
evidence (`evidence/`); the strategist may add hypotheses and change statuses but never
deletes one — it sets `status: dropped` with a reason.

Status: `open | testing | supported | weakened | dropped | superseded`

## Review: 2026-w52 (2026-12-21)

Read from supplied snapshots only, starting with CLAUDE.md and its AGENTS.md reference. Current indexed external evidence consists of E-2026-w52-01 through E-2026-w52-03, all E1. No E2/E3 entries or analytics are supplied. README describes capabilities, not independently verified adoption. Issue excerpts without verified reporter provenance are not promoted to user evidence.

The requested docs/ROADMAP.md, docs/PERSONAS.md, docs/AGENT_BRIDGE.md, internal architecture assessment, earlier evidence files and original experiment registrations are absent from the snapshot. No other local files were read. Persona labels below come only from the supplied AGENTS.md; persona priorities cannot be established from the missing document. Linear photonics is the binding scope. The internal assessment's candidate tasks, as described in the brief, would be technical tests only, not demand evidence.

previous-week.md says no previous run, but supplied actions.json and critic.json discuss w51. Treat those as prior output artifacts and retain their burden/scope cautions; their source summaries are not newly indexed evidence. The w52 scout introduction calls the index empty, whereas the supplied index contains three w52 entries. Use those explicit entries, without inferring missing history or experiment results.

No new hypothesis is warranted. No experiment is running on the evidence supplied here; open experiment issues alone do not justify `testing`. No new DR is due: retaining the existing pause makes no new strategic commitment.

## H0: Status quo — keep the current direction, build nothing new
- status: open
- statement: The current roadmap (education ladder, visual editor, circuit simulation) is good enough; new strategic initiatives would not pay for their maintenance.
- riskiest assumption: current users stay and grow without new workflows.
- evidence for: None establishing retention or adequate current value. E-2026-w52-02 and E-2026-w52-03 (E1) support caution about generic differentiation, not H0 itself.
- evidence against: None establishing that a strategic change would improve outcomes. Missing analytics and task accounts leave H0 unvalidated.

## H1: Visual PIC design
- status: open
- statement: Engineers and students want a visual, inspectable PIC editor more than another code-first library.
- riskiest assumption: experts accept a GUI next to KLayout / gdsfactory instead of scripting.
- evidence for: None indexed. README demonstrations are internal capability descriptions (E0), not observed preference.
- evidence against: None directly indexed; no GUI-versus-script task comparison is supplied.

## H2: Agent-driven PIC engineering
- status: open
- statement: An agent that builds, repairs and simulates circuits in a visible, undoable environment saves designers real time.
- riskiest assumption: agent output is trustworthy enough; GDSFactory+ (gfp-mcp) and Flexcompute already occupy agent workflows.
- evidence for: None indexed this week. README bridge demonstrations and agent-filed repair findings are internal feasibility material (E0), not measured designer time savings.
- evidence against: No current indexed entry directly tests agent value. Prior output artifacts describe competitive overlap, but the original w51 entries are unavailable; do not treat them as new evidence or a benchmark.

## H3: Semantic GDS reconstruction
- status: weakened
- statement: Turning foreign, flat GDS layouts back into editable components, pins and routes solves a frequent, painful problem.
- riskiest assumption: reconstruction quality on real foreign layouts is good enough to be useful.
- evidence for: None indexed establishing demand for arbitrary flat-layout semantic recovery.
- evidence against: E-2026-w52-02 and E-2026-w52-03 (E1, same vendor) document competing layout-to-circuit workflows and import-time port/pin hooks. They weaken generic novelty, not the feasibility or unmet need of arbitrary flat-GDS reconstruction; hierarchical examples with explicit setup are not equivalent to that task. Keep opportunity #1598 closed.

## H4: Circuit and system simulation
- status: weakened
- statement: Circuit-level (S-matrix, transient) simulation in the same tool as layout is a reason to choose Lunima.
- riskiest assumption: gdsfactory + SAX and commercial tools don't already cover the need.
- evidence for: None indexed establishing a reason to choose Lunima. README simulation descriptions are internal capability claims (E0).
- evidence against: E-2026-w52-02 (E1) advertises integrated layout-to-circuit simulation elsewhere, weakening differentiation based on integration alone. This is vendor documentation, not independent equivalence, numerical validation or user satisfaction.

## H5: Multi-chiplet design
- status: open
- statement: Designers need to model several dies connected by edge couplers in one environment, and open tools lack it.
- riskiest assumption: enough designers work on multi-chiplet photonic systems today.
- evidence for: None indexed. README chiplet examples are internal capability descriptions (E0).
- evidence against: None indexed; missing demand evidence is uncertainty, not proof of no market.

## H6: Cross-tool interoperability
- status: open
- statement: Moving designs between Nazca, gdsfactory, KLayout, SAX and simulators is painful; a reliable bridge is valuable.
- riskiest assumption: users would adopt a new tool as the hub instead of scripts.
- evidence for: E-2026-w52-01 (E1) reports historical grid/path-length handoff difficulty in a phase-sensitive MZI workflow. It supports the existence of one problem, not its present frequency, optical impact or willingness to adopt a hub.
- evidence against: E-2026-w52-03 (E1) documents an existing import customization hook, weakening the assumption that handoff improvements require a new hub. Keep status open: narrow handoff pain and broad hub adoption are distinct claims.

## H7: Educational photonics software
- status: open
- statement: Universities and learners need a hands-on path into linear, analog photonic circuits (from one component to a taped-out chip); this is Lunima's most distinctive asset.
- riskiest assumption: educators adopt it in courses; learners are a sustainable user base.
- evidence for: None indexed establishing course adoption. README learning examples are internal capability material (E0).
- evidence against: None indexed against linear-photonics education. The closed digital-computing course opportunity #1611 and experiment #1619 are out of scope, not negative evidence about linear education. Keep them closed; do not relabel or revive them.

## H8: Design-to-fabrication workflow
- status: open
- statement: Getting a design from idea to a foundry-ready GDS (PDK, DRC, export) is the bottleneck worth solving.
- riskiest assumption: Lunima can be trusted near tape-out without foundry sign-off tooling.
- evidence for: E-2026-w52-01 (E1) reports historical precision/regridding difficulty relevant to fabrication handoff; it does not establish a Lunima export defect or organiser acceptance.
- evidence against: None directly indexed. No organiser-owned outcome for #1645 is supplied. Export completion, internal checks, organiser acceptance and measured fabricated behaviour remain separate outcomes.

## Competing directions: prerequisites and cheapest discriminating tests

These are conditional test designs, not registrations, new work requests or authorization to contact anyone. None should restart missing-record searches. Existing registrations and permissions take precedence; absent protocols cannot be replaced retrospectively.

| Direction | What would have to be true | Cheapest discriminating test when admissible evidence is supplied |
|---|---|---|
| H0: current direction | Eligible users repeatedly retain useful outputs without costly assistance. | Assess supplied consented past-task accounts under the existing returning-testers protocol; distinguish no eligible task, incumbent use, assisted trials and independent reuse. No retention rate from a convenience sample. |
| H1: visual design | Inspectability or editing reduces total task effort enough to justify switching. | From an existing approved task account, compare actual GUI and script steps including setup and checking; an adequate incumbent weakens the switching case. Peter is a role hypothesis, not a recruited user. |
| H2: agent engineering | Accepted output saves time after verification, repair and assistance are counted. | First identify a supplied real task; only then consider a bounded agent-versus-current-workflow replay with equal correctness checks and recorded failures. An internal MZI or repair demo alone remains E0. |
| H3: semantic reconstruction | A recurring task needs editable semantics that labelled-cell or black-box reuse cannot supply. | Under original #1595 criteria and applicable approval, assess a supplied recent foreign-layout task: no task, adequate simpler reuse, or consequential reconstruction need. Do not expand #1596 or reopen #1598. |
| H4: simulation | Integrated linear simulation improves a real decision beyond the user's existing solver workflow. | Assess an actual supplied layout-to-simulation handoff and retained result before considering a numerical reference benchmark. Correctness is necessary but does not demonstrate adoption. |
| H5: chiplets | Practitioners repeatedly need cross-die alignment/loss checks absent from adequate current workflows. | Assess a supplied recent multi-die task and actual workaround first; without one, park a chiplet benchmark. No digital processor tasks. |
| H6: interoperability | Recent handoffs lose consequential information, and fixing that outweighs hub adoption cost. | Assess one supplied recent handoff, its incumbent script and rework. If justified later, replay one public fixture through the actual incumbent and Lunima; compare units, pins, layers, connectivity and geometry before claiming an advantage. |
| H7: linear education | Instructors adopt and repeat a linear-photonics exercise with manageable teaching effort. | Only within an applicable approved course protocol, assess a supplied past linear exercise and actual tool choice; student enthusiasm alone is insufficient. No revival of #1619. |
| H8: design-to-fab | Existing checks fail to prevent costly submission rework and Lunima improves the accepted outcome. | Assess an organiser-owned acceptance record only if supplied with #1645's original protocol; do not equate internal pre-flight with foundry acceptance. |

## Work classification and attention gate

1. **Small safe improvements:** correct discovery provenance and stale scope references in these authorized files. Existing export/undo/platform issue excerpts may inform normal maintenance, but no new tickets, implementation or demand claims follow from this review.
2. **Experiments needing a prototype or benchmark:** H2 task replay, H3 semantic fidelity, H4 numerical references, H5 chiplet validation and H6 round-trip checks are conditional candidates only. Zero new experiments or spikes this week. Performance comparisons require the incumbent baseline, identical fixtures, versions, environment and total setup/check/repair effort; simulation changes require numerical correctness tests with predeclared tolerances and failure cases.
3. **Strategic changes needing real user evidence:** choosing among GUI, agent, reconstruction, simulation, chiplet, hub, education and fab positioning needs consented task evidence. H6/H8's historical pain is the only positive indexed signal this week; it is too narrow and old to rank a product direction. H3/H4's generic differentiation is weaker. Build nothing new while existing discovery execution remains parked.
4. **High-impact changes needing architectural approval:** PIR/model rewrites, solver changes, new dependencies or breaking bridge APIs require measurable task evidence and a bounded proposal before maintainer approval. No such change or approval request is prepared here.

The cheapest next learning step remains evaluation of already supplied, consented task evidence within existing approved protocols, if it becomes available. Do not recruit, provide installation support, prepare pilots, repeat public-footprint searches or chase missing records. The supplied critic's concerns about friendly respondents, assisted trials, incumbent alternatives and missing stopping rules remain unresolved. No new page, campaign or spend is justified; the notional brief budget is not spending authorization.
