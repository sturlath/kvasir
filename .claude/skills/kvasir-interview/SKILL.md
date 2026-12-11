---
name: kvasir-interview
description: INTERACTIVE ONLY, needs a live requester. Interviews a business requester about a feature idea and turns it into a confirmed feature brief (Idea, Interview, Gaps stages) at DOR 1-2, using the user's own reference notes in context/notes when there are any. Use when someone wants to describe, refine or resume a feature idea with Kvasir. Not for unattended runs.
---

# Kvasir: interview

Read `prompts/m0/interview-session.md` and follow it exactly. It names every other file to
load. This file only adds how to do it in Claude Code.

## Claude Code notes

- **Asking.** Ask open questions as plain text and end your turn. Don't use AskUserQuestion
  for interview questions: ready-made options steer the requester's answer. AskUserQuestion is
  fine for picking a feature to resume or for a yes/no verdict.
- **Fresh readers (Gaps stage).** Start one Agent call per lens, all in one message so they run
  in parallel, `subagent_type: "general-purpose"`. Give each a self-contained prompt:
  - the absolute paths to read: `prompts/lenses/_shared.md`, its lens file, and the feature's
    `brief.md`; plus every file in `context/notes/` for the Platform expert only (leave that
    lens out when there are no notes);
  - "Read only these files. Don't open any other file, don't search the repository, don't
    use the web. Return your answer in the output format from _shared.md, nothing else."

  Never pass the conversation or `session.md` to a lens; that is what keeps it fresh.
- **Files.** Use Write and Edit for `session.md` and `brief.md`; update them after every answer.
- **Unattended.** If you are told the user is unavailable, or a "keep working" reminder
  arrives while a question is pending, stop and report that the interview needs a live
  requester. Do not continue on your own.
