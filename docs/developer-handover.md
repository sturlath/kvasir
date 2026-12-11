# Hand over to developers, step by step

Kvasir's work ends with a brief that says *what* is wanted and *why*. How to build it is the
developers' job. This page follows one brief from the requester to the developers and back. The
developers use the [Elephant-Goldfish Model](https://egm.dev) (EGM), a free plugin for coding
agents such as Claude Code and Codex.

The feature is made up: "Recipients extend their pickup time", about parcels in locker banks.
It is the same feature as in [Sharing a brief, step by step](sharing-step-by-step.md): Dana wrote
the brief in Kvasir for Robin Hale, head of locker operations, and Lee Park works out the design
with EGM. Everything EGM wrote here comes from a real run of EGM 0.2.0 in Claude Code, on a small
made-up codebase. The pictures show the part that matters, and their numbers match the list under
each one.

**On this page:** [Kvasir and EGM](#kvasir-and-egm) · [Why hand over this way](#why-hand-over-this-way) ·
[1. Hand over the brief](#1-hand-over-the-brief) · [2. The developer drafts a design](#2-the-developer-drafts-a-design) ·
[3. Fresh reviewers check it](#3-fresh-reviewers-check-it) · [4. The design comes back](#4-the-design-comes-back) ·
[What is kept where](#what-is-kept-where)

## Kvasir and EGM

Kvasir and EGM both ask questions and both use fresh AI readers. They work on different things,
for different people.

| | Kvasir | EGM |
|---|---|---|
| **Who uses it** | The person who wants the feature | The developers who build it |
| **What it asks about** | The problem, the goals, what "done" means, what is out of scope | How to build it: data, parts, interfaces, order of work |
| **Where it runs** | The Kvasir app, or the Kvasir skill | The developer's coding agent, in the project's repository |
| **What it reads** | The requester's answers and the context they add | The brief **and the code** |
| **Who decides** | The requester confirms every line | The developer chooses between design options |
| **What it writes** | The brief (`brief.md`, a page, a Kvasir file) | A design document, under `docs/designs/` in the repository |

EGM has its own first step, `egm-brainstorm`, where a developer works out the problem with the
agent. The file Kvasir hands over, `concepts_brief.md`, takes its place: the developers start at
the next step, the draft, with the problem, goals and criteria already confirmed by the person
who asked for the feature.

Kvasir also has a lighter way for a developer to answer: open the brief in their own Kvasir and
add a plan in plain words, in the Plan step
([Sharing a brief, step 3](sharing-step-by-step.md#3-a-developer-opens-the-page-and-adds-a-plan)).
Use that for a rough plan and estimate. Use EGM when the developers want a design they can build
from.

## Why hand over this way

- **The developers don't interview the requester again.** The brief holds the problem, the
  numbers, the acceptance criteria, the open questions and the critics' questions, each confirmed.
- **The design is checked against the code.** EGM reads the repository before it plans, and it
  says where the brief and the code don't fit.
- **The design is checked against the brief.** Before it saves the design, EGM lists every place
  where the design decides something differently from the brief, and the developer decides each.
- **Reviewers with no shared history.** EGM's reviewers start fresh: they never saw the
  conversation that led to the design, so they read it as a newcomer would.
- **Nothing slips into the brief.** What the developers decide comes back as questions for the
  requester. The brief changes only when the requester accepts a line.

## 1. Hand over the brief

In the **Export** step, under **Hand over to developers**, Dana gives Lee one file.

![Export: the hand-over card](images/handover/01-card.jpg)

1. **Whether it was handed over.** Copying or downloading the file marks the feature as handed
   over. When the brief changes later, the card says so, and Dana hands over the new file.
2. **The file**, `concepts_brief.md`: the confirmed brief, laid out the way EGM's draft step
   reads it. **Show** reads it, **Copy** and **Download** take it. It is also in the feature's
   folder. [An example](examples/files/concepts_brief.md), from another made-up feature.
3. **The command** Lee runs, to copy.
4. **How to install EGM**, for a developer who doesn't have it yet.
5. **Who does what.** The left is settled in Kvasir; the right is for the developers.

## 2. The developer drafts a design

Lee installs EGM once (`claude plugin marketplace add google/elephant-goldfish-model`, then
`claude plugin install egm@egm`; other agents are on [egm.dev/install](https://egm.dev/install)),
saves the file in the project's repository, and runs:

```text
/egm:egm-draft concepts_brief.md
```

**EGM reads the brief and the code first.** Before it writes anything, it says what it took from
the brief and where the code and the brief don't fit. In this run it read the twelve files of the
project and found five problems, among them:

```text
The extension window is only 10 hours. ReminderJob runs at 08:00 on the day
before the last day, and the brief stops extensions at 18:00 that same day.
Someone who misses the reminder that day can't extend.

The 18:00 cut-off may not be needed. CollectionList lists a parcel only after
its dwell time has run out [...] This also answers one of the brief's open
questions: carriers learn what to collect by polling /collection-list.
```

The brief could not know either: they come from the code. Lee keeps both as questions for Robin.

**One section at a time.** EGM writes the design into `design_draft.md` in the repository, in
four parts: overview and goals, the technical plan, the alternatives, and the detailed
implementation plan. After each part it stops, and Lee approves it or asks for changes.

**The developer decides the architecture.** Where a choice has more than one defensible answer,
EGM gives up to three options, with what each costs and when it fails, and doesn't pick. In this
run there were three such choices. The first:

```text
D1: how does the extend link identify the parcel and the customer database,
and stop strangers from making one?
1. Signed link.        ...  Fails when the secret leaks.
2. Random stored token. ... Fails when the write fails after the message has gone out.
3. Link plus pickup code. ... Fails when the recipient doesn't have the code to hand.
```

Lee chose the signed link, a central table of counts for the pilot measures, and a report from
the courier app when a locker bank is full.

**A check against the brief.** When Lee asks to finish, EGM compares the draft with
`concepts_brief.md` and lists every place where the draft decides something differently. In this
run there were five; Lee kept the draft in four and followed the brief in one:

```text
3. The exact cut-off.
   Brief: "no longer possible after 18:00".
   Draft: refused at 18:00 itself, allowed at 17:59.
```

EGM doesn't change the draft to match the brief on its own: the draft can be right, because it
read code the brief never saw. Where Lee decided against the brief, the design says so, and asks
Robin where it matters. Then EGM saves the design as
`docs/designs/recipients-extend-pickup-time.md`.

![The design EGM saved: who wrote it, from which brief, and the overview](images/handover/02-design.jpg)

1. **Who wrote it**: Lee. **Robin** is named as the one who asked for it.
2. **The brief it came from**, `concepts_brief.md`, saved next to the code.
3. **The overview**, in plain words, with the numbers from the brief.
4. **What changes in the code**, named by the parts of the code it touches.

![Open questions in the design: what goes back to Robin](images/handover/03-open-questions.jpg)

1. **Which questions are for Robin.** The others the developers answer themselves.
2. **A decision for Robin**, with the choices: when extending stops.
3. **A fact from the code**: the time a recipient has to extend is only about 10 hours.
4. **More from the code**, including the answer to one of the brief's open questions: how
   carriers know which parcels to collect.

(This is the design after the review in step 3, which merged two of these questions into one.)

The design ends with a detailed implementation plan: every file to change or create in the
repository, with the reason, and a list of the work outside it.

## 3. Fresh reviewers check it

Lee asks for a review in a new session:

```text
/egm:egm-review docs/designs/recipients-extend-pickup-time.md
```

EGM asks which files the reviewers may read besides the design; Lee gives them
`concepts_brief.md`. Then it runs five stages, each with reviewers that start fresh: a look at the
whole design from a distance, a test of whether a newcomer can follow it, critics for the design,
its structure and its wording, a second look from a distance, and a test of whether it is ready to
build. Each stage writes a report, and one report brings them together.

![The review: the stages, the verdict and what to do first](images/handover/04-review.jpg)

1. **What the reviewers read**: the design, the brief and the two decisions the design links to,
   and nothing of the conversation. One report for each stage.
2. **The verdict.** Here: not ready yet.
3. **Why**: what holds up, and what is wrong around it.
4. **What to do first**, including which questions to take to Robin in one meeting.

In this run eleven reviewers found four blockers and sixteen major points, among them a claim in
the design that was false and a pilot measure that would have counted nothing. Then Lee runs
`/egm:egm-resolve` in the session that wrote the design. EGM checks each finding against the code,
proposes a fix or says why the reviewer is wrong, and changes the design only on Lee's word. Where
a fix would undo one of Lee's earlier choices, it asks first. Lee accepted all twenty fixes and
kept three earlier choices the reviewers had questioned.

In this run the draft took about ten minutes of the agent's time, the review about twenty, and
resolving the findings about fifteen. The review uses the most, because every reviewer reads the
whole design.

## 4. The design comes back

Lee sends the design file, `recipients-extend-pickup-time.md`, to Dana. In Kvasir, in the
**Export** step, under **The developers' design**, Dana uploads it.

![Export: the developers' design, compared with the brief](images/handover/05-design-panel.jpg)

1. **The design**, kept as it came: **Show** reads it, **Download** gives the file back,
   **Remove** takes it away.
2. **It is not the brief.** No line of the brief cites it, and nothing Dana shares of the brief
   holds it.
3. **A Confluence page of its own**, when the brief has a page: one press puts the design under
   it, and the panel says whether the page holds the design as it is now
   ([what the page looks like](sharing-step-by-step.md#4-the-developers-design-on-a-page-of-its-own)).
4. **Compare it with the brief.** One reader reads both and asks Dana, in the Gaps step, where the
   design does something the brief rules out, settles something the brief leaves open, or leaves
   out a goal or a criterion. Here it asked three questions.

![Gaps: a question from the design reader](images/handover/06-design-question.jpg)

1. **Who asks**: the design reader, about the acceptance criteria. A blocker comes first.
2. **The line of the brief** it is about, as Dana confirmed it.
3. **What the design does** instead. Here Lee accepted a risk the brief doesn't allow for.
4. **The question** for Dana.
5. **Dana answers** like any other finding, or chooses **I don't know**, **Keep as is** or **Not
   relevant**.

Dana answered that the risk is acceptable for the pilot, if the ten banks were rarely offline.
Kvasir suggested two lines from that answer: a change to a goal, and a new risk.

![The brief: a line suggested from Dana's answer](images/handover/07-suggested-line.jpg)

1. **The suggested line**, in Risks & Unknowns.
2. **Its source**: Dana's answer, A46. A line never cites the design itself.
3. **Dana decides.** The line counts only after Dana presses **Accept**.

When the brief changes this way, the hand-over card says so, and Dana hands over the new
`concepts_brief.md`. Lee can run the draft step on it again, or change the design by hand.

## What is kept where

| What | Where it lives | Who changes it |
|---|---|---|
| The brief | Dana's Kvasir: `brief.md`, the planning page, a Confluence page or a Kvasir file | Dana, line by line |
| `concepts_brief.md` | Made from the brief when Dana copies or downloads it; saved in the developers' repository | Nobody: a new one is made when the brief changes |
| The design | The developers' repository, under `docs/designs/` | The developers, with EGM |
| A copy of the design | Dana's feature in Kvasir, and its own Confluence page if Dana puts it there | Dana replaces it when the developers send a new one |
| The review reports | The developers' repository | EGM, on each review |
| What Dana decides about the design | The brief, as answers and lines Dana accepted | Dana |

After the code is built, `/egm:egm-drift-report` compares the design with the code, so the
design doesn't quietly go out of date.

[Examples](examples/README.md) has the design as it was put on the Confluence page
([`design-page.html`](examples/confluence/design-page.html)), and a `concepts_brief.md` from
another made-up feature.
