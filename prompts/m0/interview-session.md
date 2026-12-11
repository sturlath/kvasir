# M0 session: Idea, Interview, Gaps

The facilitation flow for the `kvasir-interview` skill (Claude Code and GitHub Copilot). The
app (M1) implements the same flow in code with the same prompt files.

**Interactive only.** This is an interview with a live requester. If no one is there to answer
(autopilot, unattended run), stop and say so. Never answer on the requester's behalf, and never
produce an example brief.

## Files to load

Read these before the first question, from the repo root:

- `prompts/core-rules.md`, `prompts/interviewer.md`, `prompts/drafter.md`
- `templates/brief.md`, `templates/dor.md`
- Reference notes, when the user has any: every `.md` file in `context/notes/`. The folder is
  the user's own and git ignores it. These are the REFERENCE NOTES that `core-rules.md` talks
  about; `docs/examples/notes/README.md` describes the format.

If there is no `context/notes/` folder, or it is empty, the feature has no reference notes:
cite no claim ids, write no technical notes, leave the Platform expert out of the Gaps stage,
and tell the facilitator once. An id that is defined in more than one place in the notes can't
be cited either; nobody can tell which note is meant.

## The feature folder

Each feature lives in `features/<slug>/` (gitignored; real names stay out of git):

- `session.md`: the log. It is the source of truth; write to it after every answer.
- `brief.md`: confirmed content only, in the `templates/brief.md` shape. Rewrite it after
  every confirmation. Its lines are in the brief's language: English, unless the requester asked
  for another at the start (the `Language` of `session.md`). The headings of the template stay
  as they are.
- `attachments/`: files the requester gave, unchanged.

`session.md` layout:

```
# Session log: <feature name>
Started: <date> · Reference notes: <the date the newest notes file was changed, or none> · Language: <lang>
Stage: idea | interview | gaps | challenge | export

## Answers
A1 · interview/problem · <date>
Q: <question as asked>
A: <the requester's answer, verbatim, original language>

## Confirmations
C1 · Problem & Context · confirmed after A3, A4
- <line in the brief's language> [A3]

## Open questions
OQ1 · <question> · who might know: <name or —> · from A7

## Gap findings
G1 · <lens> · <severity> · <problem> · status: open | answered (A12) | kept | dismissed

## Acceptance criteria review
AC1 · "<text>" · tester: not run | passed | flagged (<reason>) | failed to run · kept despite flag: no

## Challenges
CH1 · <critic> · <intensity> · topic: <the topic the requester agreed to> · A: A20 · outcome: <outcome>
```

A log written before the last stage was renamed says `publish` where it now says `export`. Read it
as the same stage, and write `export` from now on.

## Flow

1. **Start or resume.** List the folders in `features/` and ask whether to resume one or start a
   new one. For a new one, ask only for a working title, then create the folder and log.
   If they start from a feature that was written before (pasted text or a file), also ask
   whether they asked for it themselves or are checking someone else's, and note it in the log.
2. **Stage 1, Idea.** As in `interviewer.md`. Copy attachments into `attachments/`, extract
   their text, and treat that text as unverified material. For a feature written before, run
   the check in `interviewer.md` first. When a reviewer checked it, `brief.md` says so under the
   readiness line: "Confirmed by a reviewer from an existing feature. The person who asked for it
   has not confirmed it."
3. **Stage 2, Interview.** As in `interviewer.md`: one question per message; propose the lines an
   answer supports straight away (the requester's figures go to In numbers, and a summary as soon
   as a problem and a hypothesis or goal are confirmed); receipt at the top of the next message; log every answer and confirmation.
4. **Readiness gate.** When DOR 1 holds (`templates/dor.md`), give the summary and ask: gaps now,
   or keep talking?
5. **Stage 3, Gaps.**
   - Run the lenses (`prompts/lenses/`): Newcomer, Tester, Scope, Measurement and Plain words,
     and the Platform expert when the feature has reference notes. Each is a fresh reader (see the
     environment notes in the skill) that gets only `prompts/lenses/_shared.md`, its own lens
     file, and `brief.md`. The Platform expert also gets the reference notes. They can run in
     parallel.
   - Show the Newcomer teach-back first: "A developer who wasn't here read your brief and
     understood this: ... Is that what you mean?"
   - Then take the findings one at a time, blockers first, merging duplicates across lenses.
     Each finding's question is one message. Answers fold back through the normal
     confirm-a-line step.
   - Record each acceptance criterion's Tester result. A result stays until the line changes:
     when the Tester reads again, only new and changed criteria get a new result. For a flagged criterion, ask whether to
     change it or keep it as is. A changed criterion is unconfirmed until confirmed again, and
     its Tester review runs again.
   - Technical notes from the Platform expert go into the Technical Notes section. Tell the
     requester they are for the developers and can be deleted.
6. **Wrap up.** Show the readiness (DOR level, what is missing, planning parts) and the path
   to `brief.md`. Suggest `/kvasir-challenge` next.

## Never

- Write a line into `brief.md` that the requester hasn't confirmed (Technical Notes aside).
- Mark a criterion passed without a Tester verdict.
- Export anything from this skill. Exporting is in `/kvasir-challenge`.
