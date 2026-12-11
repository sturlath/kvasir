---
name: kvasir-interview
description: INTERACTIVE ONLY, needs a live requester. Interviews a business requester about a feature idea and turns it into a confirmed feature brief (Idea, Interview, Gaps stages) at DOR 1-2, using the user's own reference notes in context/notes when there are any. Use when someone wants to describe, refine or resume a feature idea with Kvasir. Not for autopilot.
---

# Kvasir: interview

Read `prompts/m0/interview-session.md` and follow it exactly. It names every other file to
load. This file only adds how to do it in GitHub Copilot.

## GitHub Copilot notes

- **Autopilot off.** Run this in an interactive session. If `ask_user` reports that the user
  isn't available, stop and say the interview needs a live requester.
- **Asking.** Ask open questions as plain text and end your turn. Don't offer ready-made
  answer choices for interview questions; they steer the requester. Choices are fine for
  picking a feature to resume or for a yes/no verdict.
- **Fresh readers (Gaps stage).** If you can start a sub-agent (for example a task or agent
  tool), run each lens in its own sub-agent with a self-contained prompt:
  - the paths to read: `prompts/lenses/_shared.md`, its lens file, and the feature's
    `brief.md`; plus every file in `context/notes/` for the Platform expert only (leave that
    lens out when there are no notes);
  - "Read only these files. Don't open any other file, don't search the repository, don't
    use the web. Return your answer in the output format from _shared.md, nothing else."

  If you can't start sub-agents, run each lens yourself, one at a time, re-reading only those
  files. Then tell the requester, once, that the review ran in the same session and is
  therefore less independent.
- **Files.** Update `session.md` and `brief.md` after every answer.
