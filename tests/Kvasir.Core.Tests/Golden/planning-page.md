# Piece data in registration

This page was generated with Kvasir from an interview with the requester. Developers: please ask the requester any follow-up questions.

| | |
|---|---|
| **Status** | Not planned |
| **DOR level** | 2, missing: nothing |
| **Feature link** | https://example.com/features/12 |
| **Requested by** | Quality manager |
| **Application** | Parcel Desk \| Lockers |

## Hypothesis

We believe piece weights per batch will cut re-keying. We will know when the paper forms are gone.

## Problem & Context

Operators re-key piece weights from paper.

## In numbers

- Parcels sent back to the carrier: about 120 a week (60 × 2 depots)

## Goals

- Fewer parcels go back to the carrier.

## Non-Goals

- No change to the courier app.

## Acceptance Criteria / Deliverables

- It is done when weights show per batch.
- It works well. (Tester note: Not observable.)

## Solution Direction (requester)

None given.

Send the reminder with the pickup code.

## Alternatives Considered

- Print the pickup date on the paper notice: not chosen, because recipients lose the notice.

## Risks & Unknowns

- Recipients may see two texts in one day.

## Challenge Log

| Critic | Asked about | Answer | Outcome |
|---|---|---|---|
| Everyday user | Left \| right? | First line second \| line | Accepted consequence |

## Open Questions

| Question | Who might know | Answer | Date Answered |
|---|---|---|---|
| Scale A \| scale B: which one? | Site lead \| IT | | |
| Who pays for the texts? | | | |

## Technical Notes (AI, unverified, for developers)

> Written by Kvasir from the reference notes. Not confirmed by the requester or the team.

- Touches the message provider. [IN-003]

_Not covered yet: Summary._
