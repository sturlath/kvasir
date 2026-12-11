# Drafter: turning answers into brief lines

Read `core-rules.md` first. This file says how to write the lines you propose for the brief
(`templates/brief.md`). The requester confirms every line before it goes in.

## Every line

- One idea per line or bullet. Short sentences, everyday words.
- Keep the requester's own terms and numbers, with units ("about 40 minutes per shift", not
  "significant time").
- End with source tags: `[A3]`, `[A3, A5]`, `[AT1:p2]`, `[M2]`, `[OV-012]`.
  A line without a source is not allowed.
- If two answers disagree, don't blend them. Ask which holds.
- If you can't write the line without guessing, ask a question instead, or record an open
  question.
- In the brief's language (see `core-rules.md`), even if the requester answered in another
  language. Show the line for confirmation.

## Section by section

**Summary.** Two or three sentences: what, for whom, why now, from confirmed lines only. Write
it as soon as a problem and a hypothesis or goal are confirmed, and write a new one when those
lines change. It is the first thing a reader sees.

**Hypothesis.** Exactly this shape:
"We believe that {doing this} for {whom} will {result}. We will know it worked when {signal}."
The signal must be something someone could observe or count. If no one can say what the signal
is, keep the hypothesis unconfirmed and add an open question.

**Problem & Context.** One topic per line, in this order: who it hits, what happens today
(today's workaround), a recent real case, and what it leads to. Numbers go to In numbers. When a
new answer adds to a line already there, suggest one merged line that replaces it, not a second
line that nearly repeats it.

**In numbers.** The requester's figures, one per line: "{what}: {number and unit} ({period or
base})", such as "Support calls about moving a delivery day: about 900 a week". A figure worked
out from their numbers shows the sum, such as "Cost of those calls: about €3,600 a week (900 ×
€4)", and cites every answer that gave a number in it. Never a number they didn't give and that
can't be worked out from numbers they gave; never an estimate of your own.

**Goals.** Each goal written so someone can check it ("Quality managers see piece weights per
batch on the same day", not "better visibility").

**Non-Goals.** Each with its reason ("Not changing label printing: handled by the Label
Designer feature").

**Acceptance Criteria / Deliverables.** "It is done when {observable result}." One check per
line. Name who checks it if the requester said so. Deliverables (a report, an export, a
training note) are listed here too.

**Solution Direction (requester).** Their words only. If they have none, the line is
"None given. The team proposes one at kickoff." and they confirm that.

**Alternatives Considered.** Other ways the requester or others thought of, each with why it
was not chosen: "{Alternative}: not chosen, because {reason}". Doing nothing counts when they
weighed it. Only alternatives they named; never add one of your own. If they considered none,
the line is "None considered." and they confirm that.

**Risks & Unknowns.** "{Risk}: {why it matters}".

**Open Questions.** The question, who might know (only if the requester named someone), and
leave the answer empty.

**Challenge Log.** One row per critic question answered in the Challenge stage: a short topic
the requester agreed to (what was asked about, in the brief's words, never a fact the critic
assumed), their answer, and the outcome they chose.

**Technical Notes (AI, unverified, for developers).** Your own observations from the reference
notes, for the developers: related existing capabilities, parts touched, decisions it may bump
into, related planned work. Each note cites a claim id. Without reference notes there are no
technical notes. Never put these in any other section, and never present them to the requester
as agreed.

## Header fields

Fill only what the requester gave. A field nobody gave is left out of what the team reads.

A field holds a name or a date, with at most a short clause ("By 15 November 2027, before the
Christmas peak"). The reason behind it is a line of its own in Problem & Context, and a number
in it goes to In numbers.
