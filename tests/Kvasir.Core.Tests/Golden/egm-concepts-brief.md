# Piece data in registration

- **Author:** Quality manager

_Written by Kvasir from a brief the requester confirmed line by line. The requester did not design the solution; ask them about anything unclear._

## Overview

We believe piece weights per batch will cut re-keying. We will know when the paper forms are gone.

## Analysis

### Problem and context

Operators re-key piece weights from paper.

### In numbers

- Parcels sent back to the carrier: about 120 a week (60 × 2 depots)

### Acceptance criteria (from the requester)

- It is done when weights show per batch.
- It works well. (Tester note: Not observable.)

### Risks and unknowns

- Recipients may see two texts in one day.

### Open questions

- Scale A | scale B: which one? (who might know: Site lead | IT)
- Who pays for the texts?

### Challenge log

- Everyday user asked about: Left | right? Answer: First line second | line Outcome: Accepted consequence.

### Technical Notes (AI, unverified, for developers)

> Written by Kvasir from the reference notes. Not confirmed by the requester or the team.

- Touches the message provider. [IN-003]

## Goals vs. Non-Goals

### In-Scope Goals

- Fewer parcels go back to the carrier.

### Out-of-Scope Non-Goals

- No change to the courier app.

## Alternatives Weighed

- Print the pickup date on the paper notice: not chosen, because recipients lose the notice.

## Key Decisions & Staging for Next Steps

### The requester's picture of the solution

None given.

Send the reminder with the pickup code.

### Readiness and timing

- **DOR level:** 2, missing: nothing
- **Open questions:** 2
