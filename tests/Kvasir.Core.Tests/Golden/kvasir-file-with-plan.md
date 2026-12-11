# Piece data in registration

> A feature brief exported from Kvasir. To carry on from it, open this file in Kvasir: on the Features page, choose "or open a brief someone shared", then "As a file".

## What it is about

_The brief has no summary line._

- **Sent by:** Robin Developer
- **Exported:** 2026-11-07
- **Readiness:** DOR 2
- **Confirmed lines:** 13 in 10 of 11 sections
- **Open questions:** 2
- **Critic questions in the Challenge Log:** 1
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

### In numbers

- Parcels sent back to the carrier: about 120 a week (60 × 2 depots)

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

| Critic | Asked about | Answer | Outcome |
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
KVASIR-BRIEF-BEGIN v4
1KtjmO+pc2som7fMAkNN0uzciRCGvbBAe4TyitpGB1l7ImZvcm1hdCI6NCwic2VuZGVyIjoiUm9i
aW4gRGV2ZWxvcGVyIiwic2VudEF0IjoiMjAyNi0xMS0wN1QxNDozMDowMCswMDowMCIsImZlYXR1
cmVJZCI6ImYyIiwicmV2aXNpb24iOjAsInRpdGxlIjoiUGllY2UgZGF0YSBpbiByZWdpc3RyYXRp
b24iLCJkZXRhaWxzIjpbeyJmaWVsZCI6InJlcXVlc3RlZC1ieSIsInZhbHVlIjoiUXVhbGl0eSBt
YW5hZ2VyIn0seyJmaWVsZCI6ImFwcGxpY2F0aW9uIiwidmFsdWUiOiJQYXJjZWwgRGVzayB8IExv
Y2tlcnMifSx7ImZpZWxkIjoiZmVhdHVyZS1saW5rIiwidmFsdWUiOiJodHRwczovL2V4YW1wbGUu
Y29tL2ZlYXR1cmVzLzEyIn1dLCJzZWN0aW9ucyI6W3sic2VjdGlvbiI6InN1bW1hcnkiLCJsaW5l
cyI6W119LHsic2VjdGlvbiI6Imh5cG90aGVzaXMiLCJsaW5lcyI6W3sia2V5IjoiQjEiLCJ0ZXh0
IjoiV2UgYmVsaWV2ZSBwaWVjZSB3ZWlnaHRzIHBlciBiYXRjaCB3aWxsIGN1dCByZS1rZXlpbmcu
IFdlIHdpbGwga25vdyB3aGVuIHRoZSBwYXBlciBmb3JtcyBhcmUgZ29uZS4iLCJ0ZXN0ZXJQYXNz
ZWQiOmZhbHNlfV19LHsic2VjdGlvbiI6InByb2JsZW0iLCJsaW5lcyI6W3sia2V5IjoiQjIiLCJ0
ZXh0IjoiT3BlcmF0b3JzIHJlLWtleSBwaWVjZSB3ZWlnaHRzIGZyb20gcGFwZXIuIiwidGVzdGVy
UGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24iOiJmaWd1cmVzIiwibGluZXMiOlt7ImtleSI6IkIx
NiIsInRleHQiOiJQYXJjZWxzIHNlbnQgYmFjayB0byB0aGUgY2FycmllcjogYWJvdXQgMTIwIGEg
d2VlayAoNjAgXHUwMEQ3IDIgZGVwb3RzKSIsInRlc3RlclBhc3NlZCI6ZmFsc2V9XX0seyJzZWN0
aW9uIjoiZ29hbHMiLCJsaW5lcyI6W3sia2V5IjoiQjgiLCJ0ZXh0IjoiRmV3ZXIgcGFyY2VscyBn
byBiYWNrIHRvIHRoZSBjYXJyaWVyLiIsInRlc3RlclBhc3NlZCI6ZmFsc2V9XX0seyJzZWN0aW9u
Ijoibm9uLWdvYWxzIiwibGluZXMiOlt7ImtleSI6IkI5IiwidGV4dCI6Ik5vIGNoYW5nZSB0byB0
aGUgY291cmllciBhcHAuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24iOiJhY2Nl
cHRhbmNlIiwibGluZXMiOlt7ImtleSI6IkI1IiwidGV4dCI6Ikl0IGlzIGRvbmUgd2hlbiB3ZWln
aHRzIHNob3cgcGVyIGJhdGNoLiIsInRlc3RlclBhc3NlZCI6dHJ1ZX0seyJrZXkiOiJCMTIiLCJ0
ZXh0IjoiSXQgd29ya3Mgd2VsbC4iLCJ0ZXN0ZXJOb3RlIjoiTm90IG9ic2VydmFibGUuIiwidGVz
dGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24iOiJzb2x1dGlvbiIsImxpbmVzIjpbeyJrZXki
OiJCNCIsInRleHQiOiJOb25lIGdpdmVuLiIsInRlc3RlclBhc3NlZCI6ZmFsc2V9LHsia2V5Ijoi
QjExIiwidGV4dCI6IlNlbmQgdGhlIHJlbWluZGVyIHdpdGggdGhlIHBpY2t1cCBjb2RlLiIsInRl
c3RlclBhc3NlZCI6ZmFsc2V9XX0seyJzZWN0aW9uIjoiYWx0ZXJuYXRpdmVzIiwibGluZXMiOlt7
ImtleSI6IkIxNSIsInRleHQiOiJQcmludCB0aGUgcGlja3VwIGRhdGUgb24gdGhlIHBhcGVyIG5v
dGljZTogbm90IGNob3NlbiwgYmVjYXVzZSByZWNpcGllbnRzIGxvc2UgdGhlIG5vdGljZS4iLCJ0
ZXN0ZXJQYXNzZWQiOmZhbHNlfV19LHsic2VjdGlvbiI6InJpc2tzIiwibGluZXMiOlt7ImtleSI6
IkIxMCIsInRleHQiOiJSZWNpcGllbnRzIG1heSBzZWUgdHdvIHRleHRzIGluIG9uZSBkYXkuIiwi
dGVzdGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24iOiJvcGVuLXF1ZXN0aW9ucyIsImxpbmVz
IjpbeyJrZXkiOiJCMTMiLCJ0ZXh0IjoiU2NhbGUgQSB8IHNjYWxlIEI6IHdoaWNoIG9uZT8iLCJ3
aG9NaWdodEtub3ciOiJTaXRlIGxlYWQgfCBJVCIsInRlc3RlclBhc3NlZCI6ZmFsc2V9LHsia2V5
IjoiQjE0IiwidGV4dCI6IldobyBwYXlzIGZvciB0aGUgdGV4dHM/IiwidGVzdGVyUGFzc2VkIjpm
YWxzZX1dfV0sInBsYW4iOlt7InNlY3Rpb24iOiJwbGFuLWFwcHJvYWNoIiwibGluZXMiOlt7Imtl
eSI6IkIyMCIsInRleHQiOiJSZWFkIGxhdGUgcGFyY2VscyBmcm9tIHRoZSB0cmFja2luZyBmZWVk
IG9uY2UgYSBtaW51dGUuIiwidGVzdGVyUGFzc2VkIjpmYWxzZX1dfSx7InNlY3Rpb24iOiJwbGFu
LXNsaWNlcyIsImxpbmVzIjpbeyJrZXkiOiJCMjEiLCJ0ZXh0IjoiRmlyc3Qgc2xpY2U6IHRoZSBk
ZXBvdCBsaXN0IHNob3dzIGxhdGUgcGFyY2Vscywgd2l0aG91dCBzb3J0aW5nLiIsInRlc3RlclBh
c3NlZCI6ZmFsc2V9XX0seyJzZWN0aW9uIjoicGxhbi1yaXNrcyIsImxpbmVzIjpbXX0seyJzZWN0
aW9uIjoicGxhbi1lc3RpbWF0ZSIsImxpbmVzIjpbXX0seyJzZWN0aW9uIjoicGxhbi1xdWVzdGlv
bnMiLCJsaW5lcyI6W3sia2V5IjoiQjIyIiwidGV4dCI6IkRvZXMgYSBwYXJjZWwgdGhhdCBjaGFu
Z2VzIHZhbnMga2VlcCBpdHMgcGxhbm5lZCB0aW1lPyIsIndob01pZ2h0S25vdyI6IlRoZSByZXF1
ZXN0ZXIiLCJ0ZXN0ZXJQYXNzZWQiOmZhbHNlfV19XSwiY2hhbGxlbmdlTG9nIjpbeyJjcml0aWMi
OiJFdmVyeWRheSB1c2VyIiwicXVlc3Rpb24iOiJMZWZ0IHwgcmlnaHQ/IiwiYW5zd2VyIjoiRmly
c3QgbGluZVxuc2Vjb25kIHwgbGluZSIsIm91dGNvbWUiOiJhY2NlcHRlZC1jb25zZXF1ZW5jZSJ9
XSwidGVjaG5pY2FsTm90ZXMiOlt7InRleHQiOiJUb3VjaGVzIHRoZSBtZXNzYWdlIHByb3ZpZGVy
LiIsIm5vdGVJZHMiOlsiSU4tMDAzIl19XSwiZG9yTGV2ZWwiOjIsIm1pc3NpbmciOltdLCJub3Rl
c0RhdGUiOiIyMDI2LTExLTA3IiwiY2hlY2tlZEJ5UmV2aWV3ZXIiOmZhbHNlLCJob3BzIjpbeyJm
cm9tIjoiRGFuYSBTZW5kZXIiLCJzZW50QXQiOiIyMDI2LTExLTA3VDE0OjMwOjAwKzAwOjAwIiwi
YWNjZXB0ZWQiOnRydWUsImF0IjoiMjAyNi0xMS0wOFQwOTowMDowMCswMDowMCJ9XX0=
KVASIR-BRIEF-END
```
