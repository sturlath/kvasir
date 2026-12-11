<!--
Kvasir feature brief template.

Rules:
- Only confirmed content goes in. Every content line ends with its source tags:
  [A3] = answer 3 in session.md, [AT1:p2] = attachment 1 page 2, [M2] = imported material 2,
  [OV-012] / [GL-034] = claims from the requester's reference notes. The Kvasir app leaves the
  answer tags out of the brief.md it writes, since its answers are not kept in a file beside it;
  the other tags stay.
- A section nobody has reached keeps "_Not yet discussed._". Never fill it to look finished.
  "In numbers" is the exception: with no figure it is left out.
- A detail nobody gave is left out of the table: no "not given" rows. Status and readiness
  always show.
- The Challenge Log and the technical notes are left out while they are empty.
- "Technical notes" is the only section the AI writes on its own. Each note cites a claim from
  the reference notes, and the requester can delete any note before exporting. A feature
  without reference notes has no technical notes.
- Exports strip the source tags and these comments.
- A row that links to a copy of the brief in another tool is added in the Export step, from what
  the requester enters there. Don't ask for such a link in the interview.
-->

# {Feature name}

| | |
|---|---|
| **Target release** | {the release, sprint or planning period it is meant for} |
| **Status** | Not planned |
| **Readiness (DOR)** | {0, 1 or 2}, missing: {list or "nothing"} |
| **Product Manager** | {name} |
| **Requested by** | {name} |
| **Industry** | {the industry or market it is for} |
| **Application** | {the product, application or integration it belongs to} |
| **Expected delivery** | {date and why that date} |
| **Reference notes version** | {the date the notes were read; leave the row out when the feature uses none} |

## Summary

{Two or three sentences: what, for whom, why now.}

## Hypothesis

We believe that {doing this} for {whom} will {result}.
We will know it worked when {signal we can observe or measure}.

## Problem & Context

{The problem, with one real scenario: who, where, what happened, what it cost.
Today's workaround and why it isn't good enough.}

## In numbers

- {What}: {number and unit} ({period or base}). A worked figure shows its sum:
  "Cost of these calls: about €3,600 a week (900 × €4)". Only numbers the requester gave, or
  arithmetic on them.

## Scope: Goals

- {Goal, written so someone can check it.}

## Scope: Non-Goals

- {What this feature will not do, and why.}

## Acceptance Criteria / Deliverables

- It is done when {observable result}.

## Solution Direction (requester)

{Only what the requester pictures. Otherwise: "None given. The team proposes one at kickoff."}

## Alternatives Considered

- {Another way the requester or others thought of}: not chosen, because {reason}.

## Risks & Unknowns

- {Risk or unknown}: {why it matters}.

## Challenge Log

| Critic | Asked about | Answer | Outcome |
|---|---|---|---|
| | {the topic the requester agreed to, never the critic's own question} | | accepted consequence / open question / idea changed |

## Open Questions

| Question | Who might know | Answer | Date answered |
|---|---|---|---|
| | | | |

## Technical Notes (AI, unverified, for developers)

> Written by Kvasir from the reference notes, not confirmed by the requester or the team.
> The developers check these before relying on them.

- {Observation}. [OV-012]
