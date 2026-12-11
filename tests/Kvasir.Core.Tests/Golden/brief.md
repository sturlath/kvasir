# Piece data in registration

| | |
|---|---|
| **Status** | Not planned |
| **Readiness (DOR)** | 2 |
| **Feature link** | https://example.com/features/12 |
| **Requested by** | Quality manager |
| **Application** | Parcel Desk \| Lockers |
| **Reference notes version** | 2026-11-07 |

## Summary

_Not yet discussed._

## Hypothesis

- We believe piece weights per batch will cut re-keying. We will know when the paper forms are gone.

## Problem & Context

- Operators re-key piece weights from paper.

## In numbers

- Parcels sent back to the carrier: about 120 a week (60 × 2 depots)

## Scope: Goals

- Fewer parcels go back to the carrier.

## Scope: Non-Goals

- No change to the courier app.

## Acceptance Criteria / Deliverables

- It is done when weights show per batch.
- It works well. (Tester note: Not observable.)

## Solution Direction (requester)

- None given.
- Send the reminder with the pickup code.

## Alternatives Considered

- Print the pickup date on the paper notice: not chosen, because recipients lose the notice.

## Risks & Unknowns

- Recipients may see two texts in one day.

## Open Questions

| Question | Who might know | Answer | Date answered |
|---|---|---|---|
| Scale A \| scale B: which one? | Site lead \| IT | | |
| Who pays for the texts? |  | | |

## Challenge Log

| Critic | Asked about | Answer | Outcome |
|---|---|---|---|
| Everyday user | Left \| right? | First line second \| line | Accepted consequence |

## Technical Notes (AI, unverified, for developers)

> Written by Kvasir from the reference notes, not confirmed by the requester or the team.
> The developers check these before relying on them.

- Touches the message provider. [IN-003]
