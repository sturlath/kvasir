# Recipients rate their delivery

- **Author:** Dana, head of customer service

_Written by Kvasir from a brief the requester confirmed line by line. The requester did not design the solution; ask them about anything unclear._

## Overview

Recipients rate their doorstep delivery with one tap in the delivery text message, so depot managers see which routes and drivers have problems and can fix them before people call. Today recipients report problems such as a parcel left in the rain only when they call customer service to complain, about 300 calls a week. The aim is to bring those calls under 150 a week within three months.

We believe that letting recipients rate their doorstep delivery with one tap in the delivery text message, for depot managers, will let them see which routes and drivers have problems and fix them before people call. We will know it worked when complaint calls about delivery problems fall from about 300 to under 150 a week within three months, and every depot manager looks at the ratings once a week.

## Analysis

### Problem and context

Recipients tell customer service about delivery problems, such as a parcel left in the rain or at the wrong door, only when they call to complain.

A recent case: last Tuesday a recipient called because her parcel with a birthday cake had been left on the step in the rain for four hours. Customer service refunded it, and nobody told the depot.

Today the delivery app already sends the recipient a text message with a photo of the door the moment the driver marks the parcel as left.

Today a complaint stops with customer service: they write a free-text note in their own system, with no route or driver attached, and the depot never sees it.

Most unhappy recipients never call, so complaint calls show only part of the delivery problems.

### In numbers

- Customer service calls about delivery problems: about 300 (a week)
- Time per complaint call about a delivery problem: about 6 minutes (per call)
- Customer service time on these calls: about 1,800 minutes, or 30 hours, a week (300 × 6 minutes)
- Refund in the recent birthday cake case: about €40 (one parcel)
- Deliveries: about 40,000 (a week, against about 300 complaint calls)

### Acceptance criteria (from the requester)

- It is done when the depot manager sees ratings per route and per driver for the last week. (Tester note: It doesn't say what "sees ratings" means (an average, a count, each rating, the comments), so a tester can't tell whether a given screen passes.)
- It is done when a rating of 1 or 2 shows up for the depot on the same day it is given.
- It is done when the text message the delivery app already sends, at the moment the driver marks the parcel as left, has a one-tap rating from 1 to 5 and an optional comment.

### Risks and unknowns

- Drivers may feel watched.
- Few recipients may rate their delivery at all, especially at first: a downside the requester accepts.

### Open questions

- Which team or supplier sends the delivery text message today, and have they agreed to add the rating to it?
- Is this feature meant for the parcel locker platform, or for another system that handles doorstep deliveries?
- Does the depot manager work for the carrier or for the customer whose lockers these are?

### Challenge log

- Skeptical developer asked about: Why not send customer service's notes to the depot instead of adding a rating to the delivery text Answer: Those notes only cover people who call, about 300 a week out of 40,000 deliveries. Most unhappy recipients never call. And the notes are free text, with no route or driver attached, so a depot manager couldn't act on them. We accept that the rating may get few answers at first. Outcome: Accepted consequence.

### Technical Notes (AI, unverified, for developers)

> Written by Kvasir from the reference notes. Not confirmed by the requester or the team.

- Each customer's data sits in its own database. Ratings per driver would cut across customers if one carrier's courier serves several customers' sites, so the feature would need to say where those numbers are brought together. [OV-003, GL-007, GL-008]
- The message provider reports only handover, not reading or interaction. A one-tap rating would need its own way back into the platform, such as a link to a page. [IN-003]
- The operations dashboard shows one customer's sites only and has no notion of routes or drivers. [OV-010]
- Driver and route data could only be read from carrier systems. Any feedback to a carrier about a driver would go through that carrier's own process. [IN-001]

## Goals vs. Non-Goals

### In-Scope Goals

- Complaint calls about delivery problems fall from about 300 to under 150 a week within three months.
- Every depot manager looks at the delivery ratings once a week.

### Out-of-Scope Non-Goals

- Not covering parcels delivered to lockers: a locker has no driver at the door.
- Not using the ratings to pay drivers less: it would turn a tool for fixing problems into a punishment, and the drivers' union would block it.
- Not ranking drivers publicly: it would shame drivers for things that aren't their fault, such as a broken porch light. The ratings are for depot managers to fix routes and help drivers.

## Alternatives Weighed

- Sending customer service's notes on complaint calls to the depot: not chosen, because the notes cover only recipients who call, and they are free text with no route or driver attached, so a depot manager couldn't act on them.

## Key Decisions & Staging for Next Steps

### The requester's picture of the solution

Recipients rate the delivery with one tap in the delivery text message, and the depot manager sees which routes and drivers have problems and can fix them before people call.

### Readiness and timing

- **DOR level:** 1, missing: the Tester to read 1 acceptance criterion; your decision on 1 acceptance criterion the Tester questioned (change it or keep it)
- **Open questions:** 3
- **Expected delivery:** By end of March 2027, before the spring
