# M0 session: Challenge and Export

The facilitation flow for the `kvasir-challenge` skill. It continues a feature that
`kvasir-interview` started.

**Interactive only.** Same rule as the interview: a live requester answers, or nothing happens.

## Files to load

- `prompts/core-rules.md`, `prompts/drafter.md`, `templates/dor.md`
- `prompts/critics/_shared.md`, `prompts/critics/intensity.md`, and the chosen critic files
- `templates/planning-page.md` at the export (step 9), and `templates/aha.md` only when the
  requester wants the Aha fields
- The feature's `features/<slug>/session.md` and `brief.md`
- The reference notes, when there are any (as in the interview), for critics and for checking
  answers

## Flow

1. **Pick the feature.** List `features/`, ask which one, read its log and brief. If the brief
   is below DOR 1, say what is missing and offer to go back to `/kvasir-interview` first. The
   requester may still continue.
2. **Pick critics and intensity.** One message, two parts:
   1. which critics (Skeptical developer, Operator on the floor, Finance and ROI, Service and
      support, The customer's IT, Inventor; default Skeptical developer, Operator on the floor
      and Finance and ROI, each asking 1 or 2 questions);
   2. intensity: Friendly, Tough or Rude Q&A (default Tough).
3. **Run the critics.** Each is a fresh reader (see the skill's environment notes). It gets
   `prompts/critics/_shared.md`, `intensity.md`, its own critic file, `brief.md`, and the
   reference notes when there are any. They can run in parallel.
4. **Ask the questions.** One per message, the hardest first, alternating between critics.
   When two critics ask the same thing, ask it once, for the critic who comes first.
   Say which critic is asking. Before the first Rude Q&A question, give the one-line warning
   from `intensity.md`. After each answer, propose an outcome (accepted consequence, open
   question or idea changed) and a short topic for the Challenge Log (what was asked about, in
   the brief's words, never a fact the critic assumed), and let the requester choose both. Log it
   as CH<n> with the topic they agreed to.
   - "Accepted consequence": also propose a line for Risks & Unknowns naming the downside they
     accepted, and add it only when they confirm it.
   - "I don't know": an open question. Propose the critic's question as an Open Questions line
     and file the outcome without asking. It has no Challenge Log row unless the requester gives
     a topic.
   - "Idea changed": go to the affected brief section, propose new lines, confirm them. Any edited
     acceptance criterion needs a new Tester review (run the Tester lens on it).
   - The requester can stop the round at any time. The question they were looking at is logged
     as skipped; the ones they never saw are logged as not asked.
5. **Offer another round.** When every question is answered, skipped or not asked, sum the round
   up in one or two sentences: how many were answered, skipped and not asked, and how many answers were filed as
   accepted consequence, open question and idea changed. Then ask once: "Another round of Rude
   Q&A?" On yes, run the same critics again at Rude Q&A (steps 3 and 4); they read the updated
   `brief.md`, so its Challenge Log tells them what was already asked. The requester may choose
   other critics or another intensity instead. On no, go on. Offer it again after each round.
6. **Export gate (soft).** Show:
   - readiness: DOR level and what is missing;
   - planning parts (goals, non-goals, risks, deliverables): how many of 4, and which are missing;
   - critic questions answered, skipped and not asked;
   - unresolved gap findings.

   Ask: export now, or go back? Exporting below DOR 2 is allowed. Every export states the
   level.
7. **Ask where the brief should go.** The export is two files in the feature folder, and they
   need no other tool: `brief.md`, with the sources of every line, and `planning-page.md`, the
   brief laid out for the team that plans the work. Ask one question: are the files enough, or
   should the brief also be prepared for a tool the requester uses? Offer the fields of an Aha
   feature as `aha-feature.md` to paste by hand, a Confluence page made from
   `planning-page.md`, or both. Never assume the requester has either tool. When the files are
   enough, build `planning-page.md` (step 9) and skip step 10.
8. **Say what is still empty, before building.** Each file is filled from `brief.md` by its
   template. Nothing is asked twice, and nothing is written for a place that the brief doesn't
   hold.
   - For the planning page (and a Confluence page): who asked for it (or the product manager),
     the expected delivery, and every section except Open Questions and In numbers. Industry,
     application and target release are left out when nobody gave them.
   - For Aha: Summary, Problem & Context, Hypothesis, Acceptance Criteria.

   List the parts that would be empty and ask: answer them first, or export as it is? If the
   requester wants to answer them, ask about one part at a time as the interviewer does
   (`prompts/interviewer.md`), propose the lines, and add only what they confirm to `brief.md`.
   Log each answer and confirmation in `session.md` as in the interview. An edited or new
   acceptance criterion needs a Tester review. Then come back to this step.
9. **Build the outputs** in the feature folder from confirmed brief content only, with source
   tags and template comments removed.
   - **Always:** `planning-page.md` following `templates/planning-page.md`. Ask whether the
     feature is also kept in another tool. If it is, ask for its link and put it in the
     "Feature link" row; if not, leave that row empty. Never make a link up.
   - **Aha fields:** `aha-feature.md` following `templates/aha.md`. Tell the requester to paste
     each block into the matching field of a feature in Aha. Kvasir never writes to Aha.
   - **Aha and a Confluence page:** first ask for the Aha link (the requester can create the
     feature in Aha with just its name to get one) and put it in the "Feature link" row. Build
     and create the page. Then build `aha-feature.md`, so its description ends with the link
     to the page.
10. **Create the Confluence page (optional, M0).**
   - Only if the requester chose Confluence, a Confluence tool is available (the Atlassian
     Rovo MCP connector) and the requester asks for it.
   - Ask for the parent folder or page id. For a first try, suggest a test location.
   - Show the title and the parent, and get a clear yes.
   - Then create a new page. Never update an existing page.
   - If the title is taken, add the date and time to it.
   - Log the URL in `session.md`.
11. **Wrap up.** The paths to `brief.md` and `planning-page.md`, the path to `aha-feature.md` if
    it was built, and the page URL if one was created. If a page was created, remind the
    requester that developers may ask follow-up questions on it.
