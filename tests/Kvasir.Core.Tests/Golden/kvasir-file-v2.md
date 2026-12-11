# Piece data in registration

> A feature brief exported from Kvasir. To carry on from it, open this file in Kvasir: on the Features page, choose "or open a file someone sent".

## What it is about

_The brief has no summary line._

- **Sent by:** Robin Developer
- **Exported:** 2026-11-07
- **Readiness:** DOR 2
- **Confirmed lines:** 12 in 9 of 10 sections
- **Open questions:** 2
- **Critic questions answered:** 1
- **Technical notes:** 1, written by Kvasir from the sender's reference notes and not confirmed by anyone
- **Developer's plan:** 3 lines in 3 of 5 parts, 1 of them questions for the requester. Written by a developer, not confirmed by the requester
- **Before that:** Robin Developer received it from Dana Sender (exported 2026-11-07) and accepted it as received on 2026-11-08

## The brief

| | |
|---|---|
| **Requested by** | Quality manager |
| **Application** | Parcel Desk \| Lockers |
| **Feature link** | https://example.com/features/12 |

### Hypothesis

- We believe piece weights per batch will cut re-keying. We will know when the paper forms are gone.

### Problem & Context

- Operators re-key piece weights from paper.

### Scope: Goals

- Fewer parcels go back to the carrier.

### Scope: Non-Goals

- No change to the courier app.

### Acceptance Criteria / Deliverables

- It is done when weights show per batch.
- It works well. (Tester note: Not observable.)

### Solution Direction (requester)

- None given.
- Send the reminder with the pickup code.

### Alternatives Considered

- Print the pickup date on the paper notice: not chosen, because recipients lose the notice.

### Risks & Unknowns

- Recipients may see two texts in one day.

### Open Questions

| Question | Who might know |
|---|---|
| Scale A \| scale B: which one? | Site lead \| IT |
| Who pays for the texts? | |

### Challenge Log

| Critic | Question | Answer | Outcome |
|---|---|---|---|
| Everyday user | Left \| right? | First line second \| line | Accepted consequence |

### Technical Notes (AI, unverified, for developers)

> Written by the sender's Kvasir from the sender's reference notes. Not confirmed by the requester or the team.

- Touches the message provider. [IN-003]

## Developer's plan

> Written in Kvasir by a developer who planned from this brief. The requester has not confirmed it.

### How we would build it

- Read late parcels from the tracking feed once a minute.

### Slices

- First slice: the depot list shows late parcels, without sorting.

### Technical risks

_Nothing yet._

### Rough estimate

_Nothing yet._

### Questions for the requester

- Does a parcel that changes vans keep its planned time?

---

The block below is for Kvasir. It holds the same brief as the text above. Leave it as it is: Kvasir checks it when someone opens this file.

```text
KVASIR-BRIEF-BEGIN v2
uCxwGjL32wJpf27lqlnApQRdvDzBomGxQ5u5Qcce7gd7ImZvcm1hdCI6Miwic2VuZGVyIjoiUm9i
aW4gRGV2ZWxvcGVyIiwic2VudEF0IjoiMjAyNi0xMS0wN1QxNDozMDowMCswMDowMCIsImZlYXR1
cmVJZCI6ImYyIiwicmV2aXNpb24iOjAsInRpdGxlIjoiUGllY2UgZGF0YSBpbiByZWdpc3RyYXRp
b24iLCJkZXRhaWxzIjpbeyJmaWVsZCI6InJlcXVlc3RlZC1ieSIsInZhbHVlIjoiUXVhbGl0eSBt
YW5hZ2VyIn0seyJmaWVsZCI6ImFwcGxpY2F0aW9uIiwidmFsdWUiOiJQYXJjZWwgRGVzayB8IExv
Y2tlcnMifSx7ImZpZWxkIjoiZmVhdHVyZS1saW5rIiwidmFsdWUiOiJodHRwczovL2V4YW1wbGUu
Y29tL2ZlYXR1cmVzLzEyIn1dLCJzZWN0aW9ucyI6W3sic2VjdGlvbiI6InN1bW1hcnkiLCJsaW5l
cyI6W119LHsic2VjdGlvbiI6Imh5cG90aGVzaXMiLCJsaW5lcyI6W3sidGV4dCI6IldlIGJlbGll
dmUgcGllY2Ugd2VpZ2h0cyBwZXIgYmF0Y2ggd2lsbCBjdXQgcmUta2V5aW5nLiBXZSB3aWxsIGtu
b3cgd2hlbiB0aGUgcGFwZXIgZm9ybXMgYXJlIGdvbmUuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX1d
fSx7InNlY3Rpb24iOiJwcm9ibGVtIiwibGluZXMiOlt7InRleHQiOiJPcGVyYXRvcnMgcmUta2V5
IHBpZWNlIHdlaWdodHMgZnJvbSBwYXBlci4iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfV19LHsic2Vj
dGlvbiI6ImdvYWxzIiwibGluZXMiOlt7InRleHQiOiJGZXdlciBwYXJjZWxzIGdvIGJhY2sgdG8g
dGhlIGNhcnJpZXIuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24iOiJub24tZ29h
bHMiLCJsaW5lcyI6W3sidGV4dCI6Ik5vIGNoYW5nZSB0byB0aGUgY291cmllciBhcHAuIiwidGVz
dGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24iOiJhY2NlcHRhbmNlIiwibGluZXMiOlt7InRl
eHQiOiJJdCBpcyBkb25lIHdoZW4gd2VpZ2h0cyBzaG93IHBlciBiYXRjaC4iLCJ0ZXN0ZXJQYXNz
ZWQiOnRydWV9LHsidGV4dCI6Ikl0IHdvcmtzIHdlbGwuIiwidGVzdGVyTm90ZSI6Ik5vdCBvYnNl
cnZhYmxlLiIsInRlc3RlclBhc3NlZCI6ZmFsc2V9XX0seyJzZWN0aW9uIjoic29sdXRpb24iLCJs
aW5lcyI6W3sidGV4dCI6Ik5vbmUgZ2l2ZW4uIiwidGVzdGVyUGFzc2VkIjpmYWxzZX0seyJ0ZXh0
IjoiU2VuZCB0aGUgcmVtaW5kZXIgd2l0aCB0aGUgcGlja3VwIGNvZGUuIiwidGVzdGVyUGFzc2Vk
IjpmYWxzZX1dfSx7InNlY3Rpb24iOiJhbHRlcm5hdGl2ZXMiLCJsaW5lcyI6W3sidGV4dCI6IlBy
aW50IHRoZSBwaWNrdXAgZGF0ZSBvbiB0aGUgcGFwZXIgbm90aWNlOiBub3QgY2hvc2VuLCBiZWNh
dXNlIHJlY2lwaWVudHMgbG9zZSB0aGUgbm90aWNlLiIsInRlc3RlclBhc3NlZCI6ZmFsc2V9XX0s
eyJzZWN0aW9uIjoicmlza3MiLCJsaW5lcyI6W3sidGV4dCI6IlJlY2lwaWVudHMgbWF5IHNlZSB0
d28gdGV4dHMgaW4gb25lIGRheS4iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfV19LHsic2VjdGlvbiI6
Im9wZW4tcXVlc3Rpb25zIiwibGluZXMiOlt7InRleHQiOiJTY2FsZSBBIHwgc2NhbGUgQjogd2hp
Y2ggb25lPyIsIndob01pZ2h0S25vdyI6IlNpdGUgbGVhZCB8IElUIiwidGVzdGVyUGFzc2VkIjpm
YWxzZX0seyJ0ZXh0IjoiV2hvIHBheXMgZm9yIHRoZSB0ZXh0cz8iLCJ0ZXN0ZXJQYXNzZWQiOmZh
bHNlfV19XSwicGxhbiI6W3sic2VjdGlvbiI6InBsYW4tYXBwcm9hY2giLCJsaW5lcyI6W3sidGV4
dCI6IlJlYWQgbGF0ZSBwYXJjZWxzIGZyb20gdGhlIHRyYWNraW5nIGZlZWQgb25jZSBhIG1pbnV0
ZS4iLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfV19LHsic2VjdGlvbiI6InBsYW4tc2xpY2VzIiwibGlu
ZXMiOlt7InRleHQiOiJGaXJzdCBzbGljZTogdGhlIGRlcG90IGxpc3Qgc2hvd3MgbGF0ZSBwYXJj
ZWxzLCB3aXRob3V0IHNvcnRpbmcuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24i
OiJwbGFuLXJpc2tzIiwibGluZXMiOltdfSx7InNlY3Rpb24iOiJwbGFuLWVzdGltYXRlIiwibGlu
ZXMiOltdfSx7InNlY3Rpb24iOiJwbGFuLXF1ZXN0aW9ucyIsImxpbmVzIjpbeyJ0ZXh0IjoiRG9l
cyBhIHBhcmNlbCB0aGF0IGNoYW5nZXMgdmFucyBrZWVwIGl0cyBwbGFubmVkIHRpbWU/Iiwid2hv
TWlnaHRLbm93IjoiVGhlIHJlcXVlc3RlciIsInRlc3RlclBhc3NlZCI6ZmFsc2V9XX1dLCJjaGFs
bGVuZ2VMb2ciOlt7ImNyaXRpYyI6IkV2ZXJ5ZGF5IHVzZXIiLCJxdWVzdGlvbiI6IkxlZnQgfCBy
aWdodD8iLCJhbnN3ZXIiOiJGaXJzdCBsaW5lXG5zZWNvbmQgfCBsaW5lIiwib3V0Y29tZSI6ImFj
Y2VwdGVkLWNvbnNlcXVlbmNlIn1dLCJ0ZWNobmljYWxOb3RlcyI6W3sidGV4dCI6IlRvdWNoZXMg
dGhlIG1lc3NhZ2UgcHJvdmlkZXIuIiwibm90ZUlkcyI6WyJJTi0wMDMiXX1dLCJkb3JMZXZlbCI6
MiwibWlzc2luZyI6W10sIm5vdGVzRGF0ZSI6IjIwMjYtMTEtMDciLCJjaGVja2VkQnlSZXZpZXdl
ciI6ZmFsc2UsImhvcHMiOlt7ImZyb20iOiJEYW5hIFNlbmRlciIsInNlbnRBdCI6IjIwMjYtMTEt
MDdUMTQ6MzA6MDArMDA6MDAiLCJhY2NlcHRlZCI6dHJ1ZSwiYXQiOiIyMDI2LTExLTA4VDA5OjAw
OjAwKzAwOjAwIn1dfQ==
KVASIR-BRIEF-END
```
