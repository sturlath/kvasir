# Prompts

This folder is the only place Kvasir's AI behaviour is written down. The M0 skills
(`.claude/skills`, `.github/skills`) read these files directly, and the app (M1) loads the same
files, so tuning in M0 carries over to the app unchanged.

| File | Used in | What it does |
|---|---|---|
| `core-rules.md` | every stage | Who Kvasir is, the scribe rule, one question at a time, language, reference notes, untrusted material |
| `interviewer.md` | Idea, Interview | What to ask and in what order, how to confirm, the readiness gate |
| `drafter.md` | every confirmation | How answers become brief lines, section by section |
| `developer.md` | Plan (app only) | The step for a developer who received a brief: what to ask about how they would build it, and that the brief is read-only there |
| `lenses/_shared.md` | Gaps | Rules and output format for the fresh-eyes readers |
| `lenses/newcomer.md` | Gaps | Teach-back by a developer who wasn't there |
| `lenses/tester.md` | Gaps, readiness | Verdict per acceptance criterion (feeds DOR 2) |
| `lenses/scope.md` | Gaps | Goals vs non-goals, hidden scope |
| `lenses/measurement.md` | Gaps | Is the hypothesis measurable |
| `lenses/plain-words.md` | Gaps | Words that sound good but say nothing a team can build or check |
| `lenses/platform-expert.md` | Gaps | Brief vs the requester's reference notes; writes the technical notes. Runs only when the feature has notes with ids |
| `critics/_shared.md` | Challenge | Rude Q&A method, rules, output format, filing outcomes |
| `critics/intensity.md` | Challenge | Friendly, Tough, Rude Q&A |
| `critics/*.md` | Challenge | The six critics; `inventor.md` asks whether an accepted trade-off has to be made at all |
| `app/turn-protocol.md` | Idea, Interview, folding answers (app only) | The JSON reply the app reads, and what the STATE block holds |
| `app/plan-protocol.md` | Plan (app only) | The JSON reply for the Plan step: plan sections only, each line resting on an answer of the developer |
| `app/same-questions.md` | Gaps, Challenge (app only) | Finds questions that several readers or critics asked in different words, so each is asked once |
| `m0/*.md` | M0 skills only | The facilitation flow the app later implements in code |

Templates the prompts refer to are in `../templates/`. Reference notes are not in the repo: they
are the user's own. In the app they come from a context source the user marked as reference
notes in a feature's context; the skills read them from a `context/notes/` folder, which git ignores. The
format of a note is described in `../docs/examples/notes/README.md`.

## Editing rules

- Plain words, short sentences. The prompts set the tone the requester hears.
- Never weaken the scribe rule in a stage prompt. Stage prompts add to `core-rules.md`; they
  don't override it.
- Keep output formats stable: the app will parse the lens and critic output.
- After a change, re-run the M0 transcripts in `tests/fixtures/transcripts/` (when there are
  some) and check that nothing unconfirmed reaches the brief.
