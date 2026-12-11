---
name: kvasir-challenge
description: INTERACTIVE ONLY, needs a live requester. Runs the Challenge stage (persona critics with Friendly, Tough or Rude Q&A intensity) on a Kvasir feature brief, then the soft-gated Export stage: brief.md and planning-page.md, and, if the requester uses them, the Aha fields as a file or a Confluence page that can also be created. Use after kvasir-interview, or when someone wants their feature idea challenged, exported or published.
---

# Kvasir: challenge and export

Read `prompts/m0/challenge-session.md` and follow it exactly. It names every other file to
load. This file only adds how to do it in GitHub Copilot.

## GitHub Copilot notes

- **Autopilot off.** As in kvasir-interview.
- **Asking.** Ask critic questions as plain text and end your turn. Choices are fine for the
  two set-up questions (critics, intensity), for choosing an outcome, for where the brief
  should go (the files only, or also Aha, Confluence or both), and for the yes before a page is
  created. Questions
  about an empty part of the brief are plain text, like the interview.
- **Critics.** If you can start sub-agents, run each chosen critic in its own sub-agent with a
  self-contained prompt:
  - the paths to read: `prompts/critics/_shared.md`, `prompts/critics/intensity.md`, its
    critic file, the feature's `brief.md`, and every file in `context/notes/` when there are
    any;
  - the chosen intensity;
  - "Read only these files. Don't open any other file, don't search the repository, don't
    use the web. Return your answer in the output format from _shared.md, nothing else."

  Otherwise run them yourself, one at a time, and say once that they weren't independent.
- **Confluence.** Only when the requester chose Confluence and an Atlassian MCP server is
  configured in this session. Create only after an explicit yes on the title and the parent
  id, and never update an existing page. Without such a server, give the requester
  `planning-page.md` to paste by hand.
