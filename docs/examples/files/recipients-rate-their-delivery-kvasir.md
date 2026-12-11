# Recipients rate their delivery

> A feature brief exported from Kvasir. To carry on from it, open this file in Kvasir: on the Features page, choose "or open a brief someone shared", then "As a file".

## What it is about

Recipients rate their doorstep delivery with one tap in the delivery text message, so depot managers see which routes and drivers have problems and can fix them before people call. Today recipients report problems such as a parcel left in the rain only when they call customer service to complain, about 300 calls a week. The aim is to bring those calls under 150 a week within three months.

- **Sent by:** Dana Requester
- **Exported:** 2026-12-10
- **Readiness:** DOR 1. Still missing: the Tester to read 1 acceptance criterion; your decision on 1 acceptance criterion the Tester questioned (change it or keep it)
- **Confirmed lines:** 27 in 11 of 11 sections
- **Open questions:** 3
- **Critic questions in the Challenge Log:** 1
- **Technical notes:** 4, written by Kvasir from the sender's reference notes and not confirmed by anyone

## The brief

| | |
|---|---|
| **Product Manager** | Lee Park |
| **Requested by** | Dana, head of customer service |
| **Expected delivery** | By end of March 2027, before the spring |

### Hypothesis

- We believe that letting recipients rate their doorstep delivery with one tap in the delivery text message, for depot managers, will let them see which routes and drivers have problems and fix them before people call. We will know it worked when complaint calls about delivery problems fall from about 300 to under 150 a week within three months, and every depot manager looks at the ratings once a week.

### Problem & Context

- Recipients tell customer service about delivery problems, such as a parcel left in the rain or at the wrong door, only when they call to complain.
- A recent case: last Tuesday a recipient called because her parcel with a birthday cake had been left on the step in the rain for four hours. Customer service refunded it, and nobody told the depot.
- Today the delivery app already sends the recipient a text message with a photo of the door the moment the driver marks the parcel as left.
- Today a complaint stops with customer service: they write a free-text note in their own system, with no route or driver attached, and the depot never sees it.
- Most unhappy recipients never call, so complaint calls show only part of the delivery problems.

### In numbers

- Customer service calls about delivery problems: about 300 (a week)
- Time per complaint call about a delivery problem: about 6 minutes (per call)
- Customer service time on these calls: about 1,800 minutes, or 30 hours, a week (300 × 6 minutes)
- Refund in the recent birthday cake case: about €40 (one parcel)
- Deliveries: about 40,000 (a week, against about 300 complaint calls)

### Scope: Goals

- Complaint calls about delivery problems fall from about 300 to under 150 a week within three months.
- Every depot manager looks at the delivery ratings once a week.

### Scope: Non-Goals

- Not covering parcels delivered to lockers: a locker has no driver at the door.
- Not using the ratings to pay drivers less: it would turn a tool for fixing problems into a punishment, and the drivers' union would block it.
- Not ranking drivers publicly: it would shame drivers for things that aren't their fault, such as a broken porch light. The ratings are for depot managers to fix routes and help drivers.

### Acceptance Criteria / Deliverables

- It is done when the depot manager sees ratings per route and per driver for the last week. (Tester note: It doesn't say what "sees ratings" means (an average, a count, each rating, the comments), so a tester can't tell whether a given screen passes.)
- It is done when a rating of 1 or 2 shows up for the depot on the same day it is given.
- It is done when the text message the delivery app already sends, at the moment the driver marks the parcel as left, has a one-tap rating from 1 to 5 and an optional comment.

### Solution Direction (requester)

- Recipients rate the delivery with one tap in the delivery text message, and the depot manager sees which routes and drivers have problems and can fix them before people call.

### Alternatives Considered

- Sending customer service's notes on complaint calls to the depot: not chosen, because the notes cover only recipients who call, and they are free text with no route or driver attached, so a depot manager couldn't act on them.

### Risks & Unknowns

- Drivers may feel watched.
- Few recipients may rate their delivery at all, especially at first: a downside the requester accepts.

### Open Questions

| Question | Who might know |
|---|---|
| Which team or supplier sends the delivery text message today, and have they agreed to add the rating to it? | |
| Is this feature meant for the parcel locker platform, or for another system that handles doorstep deliveries? | |
| Does the depot manager work for the carrier or for the customer whose lockers these are? | |

### Challenge Log

| Critic | Asked about | Answer | Outcome |
|---|---|---|---|
| Skeptical developer | Why not send customer service's notes to the depot instead of adding a rating to the delivery text | Those notes only cover people who call, about 300 a week out of 40,000 deliveries. Most unhappy recipients never call. And the notes are free text, with no route or driver attached, so a depot manager couldn't act on them. We accept that the rating may get few answers at first. | Accepted consequence |

### Technical Notes (AI, unverified, for developers)

> Written by the sender's Kvasir from the sender's reference notes. Not confirmed by the requester or the team.

- Each customer's data sits in its own database. Ratings per driver would cut across customers if one carrier's courier serves several customers' sites, so the feature would need to say where those numbers are brought together. [OV-003, GL-007, GL-008]
- The message provider reports only handover, not reading or interaction. A one-tap rating would need its own way back into the platform, such as a link to a page. [IN-003]
- The operations dashboard shows one customer's sites only and has no notion of routes or drivers. [OV-010]
- Driver and route data could only be read from carrier systems. Any feedback to a carrier about a driver would go through that carrier's own process. [IN-001]

---

The block below is for Kvasir. It holds the same brief as the text above. Leave it as it is: Kvasir checks it when someone opens this file.

```text
KVASIR-BRIEF-BEGIN v4
nUgoAh6ToD7sV+k99wObGhdeAtANqRKr6MJDFHKcmNh7ImZvcm1hdCI6NCwic2VuZGVyIjoiRGFu
YSBSZXF1ZXN0ZXIiLCJzZW50QXQiOiIyMDI2LTEyLTEwVDIyOjIwOjQ0LjExNTc3MjUrMDA6MDAi
LCJmZWF0dXJlSWQiOiJiZGQyNGU3YjkwMDk0NzZmOWM3NDljYTNmNjY0YTFiYSIsInJldmlzaW9u
Ijo2OCwidGl0bGUiOiJSZWNpcGllbnRzIHJhdGUgdGhlaXIgZGVsaXZlcnkiLCJkZXRhaWxzIjpb
eyJmaWVsZCI6InByb2R1Y3QtbWFuYWdlciIsInZhbHVlIjoiTGVlIFBhcmsifSx7ImZpZWxkIjoi
cmVxdWVzdGVkLWJ5IiwidmFsdWUiOiJEYW5hLCBoZWFkIG9mIGN1c3RvbWVyIHNlcnZpY2UifSx7
ImZpZWxkIjoiZXhwZWN0ZWQtZGVsaXZlcnkiLCJ2YWx1ZSI6IkJ5IGVuZCBvZiBNYXJjaCAyMDI3
LCBiZWZvcmUgdGhlIHNwcmluZyJ9XSwic2VjdGlvbnMiOlt7InNlY3Rpb24iOiJzdW1tYXJ5Iiwi
bGluZXMiOlt7ImtleSI6IkIxMiIsInRleHQiOiJSZWNpcGllbnRzIHJhdGUgdGhlaXIgZG9vcnN0
ZXAgZGVsaXZlcnkgd2l0aCBvbmUgdGFwIGluIHRoZSBkZWxpdmVyeSB0ZXh0IG1lc3NhZ2UsIHNv
IGRlcG90IG1hbmFnZXJzIHNlZSB3aGljaCByb3V0ZXMgYW5kIGRyaXZlcnMgaGF2ZSBwcm9ibGVt
cyBhbmQgY2FuIGZpeCB0aGVtIGJlZm9yZSBwZW9wbGUgY2FsbC4gVG9kYXkgcmVjaXBpZW50cyBy
ZXBvcnQgcHJvYmxlbXMgc3VjaCBhcyBhIHBhcmNlbCBsZWZ0IGluIHRoZSByYWluIG9ubHkgd2hl
biB0aGV5IGNhbGwgY3VzdG9tZXIgc2VydmljZSB0byBjb21wbGFpbiwgYWJvdXQgMzAwIGNhbGxz
IGEgd2Vlay4gVGhlIGFpbSBpcyB0byBicmluZyB0aG9zZSBjYWxscyB1bmRlciAxNTAgYSB3ZWVr
IHdpdGhpbiB0aHJlZSBtb250aHMuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24i
OiJoeXBvdGhlc2lzIiwibGluZXMiOlt7ImtleSI6IkI0IiwidGV4dCI6IldlIGJlbGlldmUgdGhh
dCBsZXR0aW5nIHJlY2lwaWVudHMgcmF0ZSB0aGVpciBkb29yc3RlcCBkZWxpdmVyeSB3aXRoIG9u
ZSB0YXAgaW4gdGhlIGRlbGl2ZXJ5IHRleHQgbWVzc2FnZSwgZm9yIGRlcG90IG1hbmFnZXJzLCB3
aWxsIGxldCB0aGVtIHNlZSB3aGljaCByb3V0ZXMgYW5kIGRyaXZlcnMgaGF2ZSBwcm9ibGVtcyBh
bmQgZml4IHRoZW0gYmVmb3JlIHBlb3BsZSBjYWxsLiBXZSB3aWxsIGtub3cgaXQgd29ya2VkIHdo
ZW4gY29tcGxhaW50IGNhbGxzIGFib3V0IGRlbGl2ZXJ5IHByb2JsZW1zIGZhbGwgZnJvbSBhYm91
dCAzMDAgdG8gdW5kZXIgMTUwIGEgd2VlayB3aXRoaW4gdGhyZWUgbW9udGhzLCBhbmQgZXZlcnkg
ZGVwb3QgbWFuYWdlciBsb29rcyBhdCB0aGUgcmF0aW5ncyBvbmNlIGEgd2Vlay4iLCJ0ZXN0ZXJQ
YXNzZWQiOmZhbHNlfV19LHsic2VjdGlvbiI6InByb2JsZW0iLCJsaW5lcyI6W3sia2V5IjoiQjEi
LCJ0ZXh0IjoiUmVjaXBpZW50cyB0ZWxsIGN1c3RvbWVyIHNlcnZpY2UgYWJvdXQgZGVsaXZlcnkg
cHJvYmxlbXMsIHN1Y2ggYXMgYSBwYXJjZWwgbGVmdCBpbiB0aGUgcmFpbiBvciBhdCB0aGUgd3Jv
bmcgZG9vciwgb25seSB3aGVuIHRoZXkgY2FsbCB0byBjb21wbGFpbi4iLCJ0ZXN0ZXJQYXNzZWQi
OmZhbHNlfSx7ImtleSI6IkI4IiwidGV4dCI6IkEgcmVjZW50IGNhc2U6IGxhc3QgVHVlc2RheSBh
IHJlY2lwaWVudCBjYWxsZWQgYmVjYXVzZSBoZXIgcGFyY2VsIHdpdGggYSBiaXJ0aGRheSBjYWtl
IGhhZCBiZWVuIGxlZnQgb24gdGhlIHN0ZXAgaW4gdGhlIHJhaW4gZm9yIGZvdXIgaG91cnMuIEN1
c3RvbWVyIHNlcnZpY2UgcmVmdW5kZWQgaXQsIGFuZCBub2JvZHkgdG9sZCB0aGUgZGVwb3QuIiwi
dGVzdGVyUGFzc2VkIjpmYWxzZX0seyJrZXkiOiJCMjgiLCJ0ZXh0IjoiVG9kYXkgdGhlIGRlbGl2
ZXJ5IGFwcCBhbHJlYWR5IHNlbmRzIHRoZSByZWNpcGllbnQgYSB0ZXh0IG1lc3NhZ2Ugd2l0aCBh
IHBob3RvIG9mIHRoZSBkb29yIHRoZSBtb21lbnQgdGhlIGRyaXZlciBtYXJrcyB0aGUgcGFyY2Vs
IGFzIGxlZnQuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX0seyJrZXkiOiJCMzQiLCJ0ZXh0IjoiVG9k
YXkgYSBjb21wbGFpbnQgc3RvcHMgd2l0aCBjdXN0b21lciBzZXJ2aWNlOiB0aGV5IHdyaXRlIGEg
ZnJlZS10ZXh0IG5vdGUgaW4gdGhlaXIgb3duIHN5c3RlbSwgd2l0aCBubyByb3V0ZSBvciBkcml2
ZXIgYXR0YWNoZWQsIGFuZCB0aGUgZGVwb3QgbmV2ZXIgc2VlcyBpdC4iLCJ0ZXN0ZXJQYXNzZWQi
OmZhbHNlfSx7ImtleSI6IkIzNSIsInRleHQiOiJNb3N0IHVuaGFwcHkgcmVjaXBpZW50cyBuZXZl
ciBjYWxsLCBzbyBjb21wbGFpbnQgY2FsbHMgc2hvdyBvbmx5IHBhcnQgb2YgdGhlIGRlbGl2ZXJ5
IHByb2JsZW1zLiIsInRlc3RlclBhc3NlZCI6ZmFsc2V9XX0seyJzZWN0aW9uIjoiZmlndXJlcyIs
ImxpbmVzIjpbeyJrZXkiOiJCMiIsInRleHQiOiJDdXN0b21lciBzZXJ2aWNlIGNhbGxzIGFib3V0
IGRlbGl2ZXJ5IHByb2JsZW1zOiBhYm91dCAzMDAgKGEgd2VlaykiLCJ0ZXN0ZXJQYXNzZWQiOmZh
bHNlfSx7ImtleSI6IkI5IiwidGV4dCI6IlRpbWUgcGVyIGNvbXBsYWludCBjYWxsIGFib3V0IGEg
ZGVsaXZlcnkgcHJvYmxlbTogYWJvdXQgNiBtaW51dGVzIChwZXIgY2FsbCkiLCJ0ZXN0ZXJQYXNz
ZWQiOmZhbHNlfSx7ImtleSI6IkIxMCIsInRleHQiOiJDdXN0b21lciBzZXJ2aWNlIHRpbWUgb24g
dGhlc2UgY2FsbHM6IGFib3V0IDEsODAwIG1pbnV0ZXMsIG9yIDMwIGhvdXJzLCBhIHdlZWsgKDMw
MCBcdTAwRDcgNiBtaW51dGVzKSIsInRlc3RlclBhc3NlZCI6ZmFsc2V9LHsia2V5IjoiQjExIiwi
dGV4dCI6IlJlZnVuZCBpbiB0aGUgcmVjZW50IGJpcnRoZGF5IGNha2UgY2FzZTogYWJvdXQgXHUy
MEFDNDAgKG9uZSBwYXJjZWwpIiwidGVzdGVyUGFzc2VkIjpmYWxzZX0seyJrZXkiOiJCMzYiLCJ0
ZXh0IjoiRGVsaXZlcmllczogYWJvdXQgNDAsMDAwIChhIHdlZWssIGFnYWluc3QgYWJvdXQgMzAw
IGNvbXBsYWludCBjYWxscykiLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfV19LHsic2VjdGlvbiI6Imdv
YWxzIiwibGluZXMiOlt7ImtleSI6IkI1IiwidGV4dCI6IkNvbXBsYWludCBjYWxscyBhYm91dCBk
ZWxpdmVyeSBwcm9ibGVtcyBmYWxsIGZyb20gYWJvdXQgMzAwIHRvIHVuZGVyIDE1MCBhIHdlZWsg
d2l0aGluIHRocmVlIG1vbnRocy4iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfSx7ImtleSI6IkI2Iiwi
dGV4dCI6IkV2ZXJ5IGRlcG90IG1hbmFnZXIgbG9va3MgYXQgdGhlIGRlbGl2ZXJ5IHJhdGluZ3Mg
b25jZSBhIHdlZWsuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24iOiJub24tZ29h
bHMiLCJsaW5lcyI6W3sia2V5IjoiQjciLCJ0ZXh0IjoiTm90IGNvdmVyaW5nIHBhcmNlbHMgZGVs
aXZlcmVkIHRvIGxvY2tlcnM6IGEgbG9ja2VyIGhhcyBubyBkcml2ZXIgYXQgdGhlIGRvb3IuIiwi
dGVzdGVyUGFzc2VkIjpmYWxzZX0seyJrZXkiOiJCMjIiLCJ0ZXh0IjoiTm90IHVzaW5nIHRoZSBy
YXRpbmdzIHRvIHBheSBkcml2ZXJzIGxlc3M6IGl0IHdvdWxkIHR1cm4gYSB0b29sIGZvciBmaXhp
bmcgcHJvYmxlbXMgaW50byBhIHB1bmlzaG1lbnQsIGFuZCB0aGUgZHJpdmVyc1x1MDAyNyB1bmlv
biB3b3VsZCBibG9jayBpdC4iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfSx7ImtleSI6IkIyMyIsInRl
eHQiOiJOb3QgcmFua2luZyBkcml2ZXJzIHB1YmxpY2x5OiBpdCB3b3VsZCBzaGFtZSBkcml2ZXJz
IGZvciB0aGluZ3MgdGhhdCBhcmVuXHUwMDI3dCB0aGVpciBmYXVsdCwgc3VjaCBhcyBhIGJyb2tl
biBwb3JjaCBsaWdodC4gVGhlIHJhdGluZ3MgYXJlIGZvciBkZXBvdCBtYW5hZ2VycyB0byBmaXgg
cm91dGVzIGFuZCBoZWxwIGRyaXZlcnMuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rp
b24iOiJhY2NlcHRhbmNlIiwibGluZXMiOlt7ImtleSI6IkIxOCIsInRleHQiOiJJdCBpcyBkb25l
IHdoZW4gdGhlIGRlcG90IG1hbmFnZXIgc2VlcyByYXRpbmdzIHBlciByb3V0ZSBhbmQgcGVyIGRy
aXZlciBmb3IgdGhlIGxhc3Qgd2Vlay4iLCJ0ZXN0ZXJOb3RlIjoiSXQgZG9lc25cdTAwMjd0IHNh
eSB3aGF0IFx1MDAyMnNlZXMgcmF0aW5nc1x1MDAyMiBtZWFucyAoYW4gYXZlcmFnZSwgYSBjb3Vu
dCwgZWFjaCByYXRpbmcsIHRoZSBjb21tZW50cyksIHNvIGEgdGVzdGVyIGNhblx1MDAyN3QgdGVs
bCB3aGV0aGVyIGEgZ2l2ZW4gc2NyZWVuIHBhc3Nlcy4iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfSx7
ImtleSI6IkIxOSIsInRleHQiOiJJdCBpcyBkb25lIHdoZW4gYSByYXRpbmcgb2YgMSBvciAyIHNo
b3dzIHVwIGZvciB0aGUgZGVwb3Qgb24gdGhlIHNhbWUgZGF5IGl0IGlzIGdpdmVuLiIsInRlc3Rl
clBhc3NlZCI6ZmFsc2V9LHsia2V5IjoiQjI5IiwidGV4dCI6Ikl0IGlzIGRvbmUgd2hlbiB0aGUg
dGV4dCBtZXNzYWdlIHRoZSBkZWxpdmVyeSBhcHAgYWxyZWFkeSBzZW5kcywgYXQgdGhlIG1vbWVu
dCB0aGUgZHJpdmVyIG1hcmtzIHRoZSBwYXJjZWwgYXMgbGVmdCwgaGFzIGEgb25lLXRhcCByYXRp
bmcgZnJvbSAxIHRvIDUgYW5kIGFuIG9wdGlvbmFsIGNvbW1lbnQuIiwidGVzdGVyUGFzc2VkIjpm
YWxzZX1dfSx7InNlY3Rpb24iOiJzb2x1dGlvbiIsImxpbmVzIjpbeyJrZXkiOiJCMyIsInRleHQi
OiJSZWNpcGllbnRzIHJhdGUgdGhlIGRlbGl2ZXJ5IHdpdGggb25lIHRhcCBpbiB0aGUgZGVsaXZl
cnkgdGV4dCBtZXNzYWdlLCBhbmQgdGhlIGRlcG90IG1hbmFnZXIgc2VlcyB3aGljaCByb3V0ZXMg
YW5kIGRyaXZlcnMgaGF2ZSBwcm9ibGVtcyBhbmQgY2FuIGZpeCB0aGVtIGJlZm9yZSBwZW9wbGUg
Y2FsbC4iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfV19LHsic2VjdGlvbiI6ImFsdGVybmF0aXZlcyIs
ImxpbmVzIjpbeyJrZXkiOiJCMzMiLCJ0ZXh0IjoiU2VuZGluZyBjdXN0b21lciBzZXJ2aWNlXHUw
MDI3cyBub3RlcyBvbiBjb21wbGFpbnQgY2FsbHMgdG8gdGhlIGRlcG90OiBub3QgY2hvc2VuLCBi
ZWNhdXNlIHRoZSBub3RlcyBjb3ZlciBvbmx5IHJlY2lwaWVudHMgd2hvIGNhbGwsIGFuZCB0aGV5
IGFyZSBmcmVlIHRleHQgd2l0aCBubyByb3V0ZSBvciBkcml2ZXIgYXR0YWNoZWQsIHNvIGEgZGVw
b3QgbWFuYWdlciBjb3VsZG5cdTAwMjd0IGFjdCBvbiB0aGVtLiIsInRlc3RlclBhc3NlZCI6ZmFs
c2V9XX0seyJzZWN0aW9uIjoicmlza3MiLCJsaW5lcyI6W3sia2V5IjoiQjIwIiwidGV4dCI6IkRy
aXZlcnMgbWF5IGZlZWwgd2F0Y2hlZC4iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfSx7ImtleSI6IkIz
NyIsInRleHQiOiJGZXcgcmVjaXBpZW50cyBtYXkgcmF0ZSB0aGVpciBkZWxpdmVyeSBhdCBhbGws
IGVzcGVjaWFsbHkgYXQgZmlyc3Q6IGEgZG93bnNpZGUgdGhlIHJlcXVlc3RlciBhY2NlcHRzLiIs
InRlc3RlclBhc3NlZCI6ZmFsc2V9XX0seyJzZWN0aW9uIjoib3Blbi1xdWVzdGlvbnMiLCJsaW5l
cyI6W3sia2V5IjoiQjMwIiwidGV4dCI6IldoaWNoIHRlYW0gb3Igc3VwcGxpZXIgc2VuZHMgdGhl
IGRlbGl2ZXJ5IHRleHQgbWVzc2FnZSB0b2RheSwgYW5kIGhhdmUgdGhleSBhZ3JlZWQgdG8gYWRk
IHRoZSByYXRpbmcgdG8gaXQ/IiwidGVzdGVyUGFzc2VkIjpmYWxzZX0seyJrZXkiOiJCMzEiLCJ0
ZXh0IjoiSXMgdGhpcyBmZWF0dXJlIG1lYW50IGZvciB0aGUgcGFyY2VsIGxvY2tlciBwbGF0Zm9y
bSwgb3IgZm9yIGFub3RoZXIgc3lzdGVtIHRoYXQgaGFuZGxlcyBkb29yc3RlcCBkZWxpdmVyaWVz
PyIsInRlc3RlclBhc3NlZCI6ZmFsc2V9LHsia2V5IjoiQjMyIiwidGV4dCI6IkRvZXMgdGhlIGRl
cG90IG1hbmFnZXIgd29yayBmb3IgdGhlIGNhcnJpZXIgb3IgZm9yIHRoZSBjdXN0b21lciB3aG9z
ZSBsb2NrZXJzIHRoZXNlIGFyZT8iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfV19XSwiY2hhbGxlbmdl
TG9nIjpbeyJjcml0aWMiOiJTa2VwdGljYWwgZGV2ZWxvcGVyIiwicXVlc3Rpb24iOiJXaHkgbm90
IHNlbmQgY3VzdG9tZXIgc2VydmljZVx1MDAyN3Mgbm90ZXMgdG8gdGhlIGRlcG90IGluc3RlYWQg
b2YgYWRkaW5nIGEgcmF0aW5nIHRvIHRoZSBkZWxpdmVyeSB0ZXh0IiwiYW5zd2VyIjoiVGhvc2Ug
bm90ZXMgb25seSBjb3ZlciBwZW9wbGUgd2hvIGNhbGwsIGFib3V0IDMwMCBhIHdlZWsgb3V0IG9m
IDQwLDAwMCBkZWxpdmVyaWVzLiBNb3N0IHVuaGFwcHkgcmVjaXBpZW50cyBuZXZlciBjYWxsLiBB
bmQgdGhlIG5vdGVzIGFyZSBmcmVlIHRleHQsIHdpdGggbm8gcm91dGUgb3IgZHJpdmVyIGF0dGFj
aGVkLCBzbyBhIGRlcG90IG1hbmFnZXIgY291bGRuXHUwMDI3dCBhY3Qgb24gdGhlbS4gV2UgYWNj
ZXB0IHRoYXQgdGhlIHJhdGluZyBtYXkgZ2V0IGZldyBhbnN3ZXJzIGF0IGZpcnN0LiIsIm91dGNv
bWUiOiJhY2NlcHRlZC1jb25zZXF1ZW5jZSJ9XSwidGVjaG5pY2FsTm90ZXMiOlt7InRleHQiOiJF
YWNoIGN1c3RvbWVyXHUwMDI3cyBkYXRhIHNpdHMgaW4gaXRzIG93biBkYXRhYmFzZS4gUmF0aW5n
cyBwZXIgZHJpdmVyIHdvdWxkIGN1dCBhY3Jvc3MgY3VzdG9tZXJzIGlmIG9uZSBjYXJyaWVyXHUw
MDI3cyBjb3VyaWVyIHNlcnZlcyBzZXZlcmFsIGN1c3RvbWVyc1x1MDAyNyBzaXRlcywgc28gdGhl
IGZlYXR1cmUgd291bGQgbmVlZCB0byBzYXkgd2hlcmUgdGhvc2UgbnVtYmVycyBhcmUgYnJvdWdo
dCB0b2dldGhlci4iLCJub3RlSWRzIjpbIk9WLTAwMyIsIkdMLTAwNyIsIkdMLTAwOCJdfSx7InRl
eHQiOiJUaGUgbWVzc2FnZSBwcm92aWRlciByZXBvcnRzIG9ubHkgaGFuZG92ZXIsIG5vdCByZWFk
aW5nIG9yIGludGVyYWN0aW9uLiBBIG9uZS10YXAgcmF0aW5nIHdvdWxkIG5lZWQgaXRzIG93biB3
YXkgYmFjayBpbnRvIHRoZSBwbGF0Zm9ybSwgc3VjaCBhcyBhIGxpbmsgdG8gYSBwYWdlLiIsIm5v
dGVJZHMiOlsiSU4tMDAzIl19LHsidGV4dCI6IlRoZSBvcGVyYXRpb25zIGRhc2hib2FyZCBzaG93
cyBvbmUgY3VzdG9tZXJcdTAwMjdzIHNpdGVzIG9ubHkgYW5kIGhhcyBubyBub3Rpb24gb2Ygcm91
dGVzIG9yIGRyaXZlcnMuIiwibm90ZUlkcyI6WyJPVi0wMTAiXX0seyJ0ZXh0IjoiRHJpdmVyIGFu
ZCByb3V0ZSBkYXRhIGNvdWxkIG9ubHkgYmUgcmVhZCBmcm9tIGNhcnJpZXIgc3lzdGVtcy4gQW55
IGZlZWRiYWNrIHRvIGEgY2FycmllciBhYm91dCBhIGRyaXZlciB3b3VsZCBnbyB0aHJvdWdoIHRo
YXQgY2Fycmllclx1MDAyN3Mgb3duIHByb2Nlc3MuIiwibm90ZUlkcyI6WyJJTi0wMDEiXX1dLCJk
b3JMZXZlbCI6MSwibWlzc2luZyI6WyJ0aGUgVGVzdGVyIHRvIHJlYWQgMSBhY2NlcHRhbmNlIGNy
aXRlcmlvbiIsInlvdXIgZGVjaXNpb24gb24gMSBhY2NlcHRhbmNlIGNyaXRlcmlvbiB0aGUgVGVz
dGVyIHF1ZXN0aW9uZWQgKGNoYW5nZSBpdCBvciBrZWVwIGl0KSJdLCJub3Rlc0RhdGUiOiIyMDI2
LTEyLTEwIiwiY2hlY2tlZEJ5UmV2aWV3ZXIiOmZhbHNlLCJob3BzIjpbXX0=
KVASIR-BRIEF-END
```
