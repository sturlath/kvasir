# Using Kvasir

This guide walks through Kvasir from the first start to a brief you can hand to a development
team, one screen at a time. The pictures come from made-up features about parcels; most of them
follow one feature, "Recipients rate their delivery", from the first answer to the export. Kvasir's
own **How it works** page says the same in fewer words. To install Kvasir, see
[Install and start Kvasir](install.md).

Kvasir asks you about your idea, one question at a time, and writes down only what you confirm.
You don't need to know how software is built. You need to know what you want, who it is for, and
why it matters.

![Inside Kvasir: five steps; in each the AI reads your context, asks and suggests lines, and only the lines you accept make the brief and everything that goes out](images/diagrams/inside-kvasir.svg)

**In this guide:** [1. The first start](#1-the-first-start) ·
[2. Start a feature](#2-start-a-feature) · [3. The interview](#3-the-interview) ·
[4. Gaps](#4-gaps-fresh-readers) · [5. Challenge](#5-challenge-hard-questions) ·
[6. Drawings](#6-drawings) · [7. Export](#7-export) ·
[8. Send a brief, or open one](#8-send-a-brief-to-someone-or-open-one) ·
[9. Context](#9-context) · [10. Pick up a feature](#10-pick-up-a-feature-that-already-exists) ·
[11. Language and look](#11-language-and-look) · [12. Connect a tool](#12-connect-a-tool-optional)

**More:**

- [Sharing a brief, step by step](sharing-step-by-step.md): a Confluence page from the first
  press to the developers' design page, and the same with files.
- [Examples](examples/README.md): what Kvasir writes, as files and as Confluence pages, from a
  made-up feature.

## 1. The first start

The first time Kvasir opens, it asks a few things, one at a time:

1. the language of the screens, English or Icelandic;
2. light or dark;
3. which AI asks the questions;
4. where your work is kept;
5. which tools you use, if any.

![The first start: one question at a time](images/guide/00-welcome.jpg)

Each step has **Skip setup**, and everything can be changed later in **Settings**. Settings also
has a link to go through the setup again.

For the AI, pick the one you already use and press **Save and check**. Kvasir asks it one short
question to see that it answers.

![The first start: which AI asks the questions](images/guide/01-welcome-ai.jpg)

- **Claude Code** and **GitHub Copilot** use the account you are signed in to on this computer.
  Sign in once in a terminal (`claude` or `copilot`).
- **Azure AI Foundry** uses your organisation's deployment and your `az login`.

**Settings** opens with what leaves your computer: the interview and the context go to the AI you
chose, and Kvasir writes to a tool you connected only when you press a button for it. Under it is the
same choice of AI, with the answer of the last check:

![Settings: what leaves this computer, then the AI provider](images/guide/02-settings.jpg)

Kvasir needs nothing else. Tools such as Confluence or GitLab are optional; choose **No tools,
just files** if you don't use any (see [step 12](#12-connect-a-tool-optional)).

## 2. Start a feature

**Features** shows your features as cards, in the step each one has reached. The bar under a
title shows its readiness (DOR), and **published** means it has a page in a tool.

![Features: every feature in the step it has reached](images/guide/03-board.jpg)

Press **+ New feature** and give it a working title; you can change it later.

![A new feature: title, language and context](images/guide/04-new-feature.jpg)

- **Language of the brief**: English or Icelandic. Kvasir's headings and notes in every file
  follow it. You can answer in any language. It can't be changed later.
- **Add context (optional)** is folded away. Open it to add files, web pages or notes Kvasir
  reads so it asks sharper questions. The line beside it says what Kvasir will read, or that it
  works from your answers alone. Then press **Create feature**.

Two other ways in, under the button:

- **or pick up an existing feature**: paste its text, or a link Kvasir can read. Kvasir suggests
  lines from it and asks whether each still holds (step 10).
- **or open a brief someone shared**: a brief someone exported from their own Kvasir, as a file
  or as a Confluence page (step 8).

## 3. The interview

Answer Kvasir's questions in your own words. The question to answer is in bold, under what Kvasir
says first. Kvasir turns your answers into suggested lines, shown on the right under the part of
the brief they belong to. Under Kvasir's reply, a line says how many new suggestions are waiting.
Kvasir suggests a short summary as soon as it knows the problem and what you expect to happen,
and suggests a new one when those change.

Figures you give, such as how many calls a week or what an hour costs, go to **In numbers**, one
figure a line. When Kvasir works a figure out from yours, the line shows the sum, for example
"€3,600 a week (900 × €4)". Kvasir never adds a number you didn't give.

![The interview, with suggested lines on the right](images/guide/05-interview.jpg)

For each suggested line:

- **Accept** it if it says what you mean. Only accepted lines go into the brief.
- **Edit** it first if a word is wrong, then accept your version.
- **Reject** it if it is not true or not wanted.

The small tags under a line, such as **A1**, say which of your answers it comes from.

When a part of the brief has several suggestions you have read, **Accept all N in this section**
accepts them in one press. It never accepts lines in other sections.

![Accept all lines of one section](images/guide/06-accept-all.jpg)

Other things you can do:

- **I don't know** turns the question into a suggested open question for the team, at once.
  That is a fine answer.
- **Skip for now** leaves it unanswered.
- **Write a line yourself** under any section, or **Fill in** a detail at the top.

The meter at the top right shows how ready the brief is, from DOR 0 to DOR 2. At **DOR 2**
developers can plan from it. Under the meter, **For DOR 1** or **For DOR 2** says what is still
missing for the next level. **Planning parts** counts the four parts a planning meeting looks
for: goals, non-goals, risks and deliverables. Point at it to see which are missing.

When Kvasir sees that a new answer goes against a line you accepted, it says which two lines and
asks which one holds. When an answer narrows the idea, for example to a first version for fewer
people, Kvasir suggests new versions of the summary, hypothesis, goals or figures it makes wrong.

Once the basics and all four planning parts are there, the interview says so above the answer
box: more questions add little, and the fresh readers find what is still missing.

![The interview says when the brief is ready for the fresh readers](images/guide/07-ready-for-gaps.jpg)

## 4. Gaps: fresh readers

When the basics are covered, press **Find gaps →**. One press starts the fresh readers. If the
brief has no summary yet, Kvasir first suggests one, which waits on the right. The readers were not
in the conversation and read only the confirmed brief: a newcomer developer, a tester, and readers
for scope, measurement and plain words.

**Step 1: check that it was understood.** First you see what a developer would build from the
brief, in their words. If that is what you mean, press **Yes, that's it**. If it is not, **No, not
quite** puts that at the top of the list. The tester's notes appear under the acceptance criteria
on the right, where you change the line or keep it.

![Gaps: what a developer who wasn't there understood](images/guide/08-gaps-understood.jpg)

**Step 2: the findings.** Then come the findings, the most serious first. Each one quotes the line
it is about, says why it matters and asks one question. Each reader raises at most three, and one
run adds at most eight in all: when the readers ask more, the least serious are left out. When
several readers ask the same thing, it is asked once, and the finding says who else asked.

![Gaps: findings, the most serious first](images/guide/09-gaps-findings.jpg)

If you open the Gaps step another way, nothing starts until you press **Let the readers read the
brief**.

**Step 3: answer them.** Answer a finding like a question, or press **Keep as is**, **Not
relevant** or **I don't know**. Your answers become suggested lines again, which you accept as
before. **I don't know** needs no waiting: the question becomes a suggested open question. When
one answer also answers other findings, Kvasir closes them too and says so. When an answer is
about something else, the finding stays open with a note from Kvasir, so you can answer it again.

![Gaps: an answered finding, and the lines it suggested on the right](images/guide/10-gaps-answered.jpg)

**Ask a developer to read code (optional)** sits under the findings when the feature's context
holds files. Tick the files a developer should read, such as code you uploaded or linked, and say
what to look for if you want. One reader then reads the brief beside those files, once, and asks
up to three questions like any other reader: what the code already does, what it does another way,
what else the idea would touch. Kvasir reads code only when you press **Read the code and the
brief**, only the files you ticked, and never as part of **Run all readers again**.

## 5. Challenge: hard questions

**Step 1: pick the critics.** Choose the critics, such as a skeptical developer or the person who
pays, and how hard they ask: **Friendly**, **Tough** or **Rude Q&A**. Three critics are picked to
start with: a skeptical developer, an everyday user and finance. Each asks one or two questions,
the kind a planning meeting or a customer would ask. Press **Start the round**.

![Challenge: pick the critics and how hard they push](images/guide/11-challenge-pick.jpg)

**Step 2: answer.** One question at a time, with why it matters. It's practice. "We accept that"
and "I don't know yet" are fine answers.

![Challenge: a critic's question](images/guide/12-challenge-question.jpg)

**Step 3: say what your answer means.** Kvasir says which lines it suggested from your answer, and
what it thinks the answer means for the feature: an **Accepted consequence**, an **Open question**
or **Idea changed**. Its suggestion is the first button, and you choose. When you accept a
downside, Kvasir suggests a line for **Risks & Unknowns**.

**In the Challenge Log as:** holds a few words that say what was asked about, which Kvasir suggests
and you can change. The brief's Challenge Log shows those words and your answer, never the
critic's own question, so nothing a critic assumed reaches the brief. Leave the field empty to keep
a question out of the log.

![Challenge: what the answer means, and how it goes in the Challenge Log](images/guide/13-challenge-outcome.jpg)

When the round is done you can start another one, or go on with **Go to Export →**.

## 6. Drawings

When confirmed lines describe steps in order, or a hand-over between people or systems, Kvasir
may suggest a drawing. You can also ask for one with **Draw these lines** under a section.

![A drawing of confirmed lines, in the brief](images/guide/14-drawing.jpg)

A drawing is a picture of lines you already accepted. You accept or reject it like a line.
**As text** shows the same content as a list, and **Show the lines it was drawn from** marks
them. If you later change a line it shows, the drawing is marked as possibly out of date, and you
can keep or remove it. A drawing goes out with the brief: as an `.svg` file, and as a picture on a
Confluence page ([what that looks like](sharing-step-by-step.md#what-the-page-holds)).

## 7. Export

**Before you export** lists how ready the brief is and what is still open. You can export at any
level; every export says what the brief reached. When reader findings are still open, or you
haven't said whether the newcomer developer understood the brief, **Open the Gaps step** takes
you there. When the tester has not read an acceptance criterion yet, **Ask the Tester now** does
that here.

![Export: before you export](images/guide/15-export.jpg)

**Hand over to developers** comes next. Developers who use the
[Elephant-Goldfish Model](https://egm.dev) (EGM) in their coding agent start from one file,
`concepts_brief.md`: the brief in the shape EGM's draft step reads. Copy or download it and give
it to them, or let them take it from the feature's folder. They save it in their project and run
`/egm:egm-draft concepts_brief.md`. EGM writes a design document in their project (by default under
`docs/designs/`), and fresh reviewers check it there. That part is theirs. The card says when you
handed the file over, and tells you when the brief changed since. You can switch the card off in
Settings, under the EGM row.

![Hand over to developers: one file for EGM](images/guide/16-handover.jpg)

**The developers' design** comes under the card. When the developers send you their design
document, upload it (a Markdown or text file) or paste its text. Kvasir keeps it with the feature,
as it came: **Show** reads it, **Download** gives the file back, **Remove** takes it away. It is
not part of the brief, nobody in Kvasir checked it, and nothing you share of the brief holds it.
When Confluence is connected and the brief has a page there, **Put the design on a Confluence
page** puts the design on a page of its own, under the brief's page. That page starts with a note
that the developers wrote it, nobody checked it in Kvasir, and it is not part of the brief. When the
design changes, **Update the design page** writes the new one there. If someone changed that page
in Confluence, Kvasir tells you and writes only when you press **Replace the design page**. Kvasir
never reads that page back, as an idea or as context.
[Sharing a brief, step by step](sharing-step-by-step.md#4-the-developers-design-on-a-page-of-its-own)
shows it from the press to the page.

**Compare it with the brief** has one reader read both and ask you, in the Gaps step, where the
design does something the brief rules out, settles something the brief leaves open, or leaves out
a goal or a criterion. You answer like any other finding, so what you decide reaches the brief
as lines you accept.

Then Kvasir asks **How do you want to share the brief?** The files are shown first. Pick another
way if you want one. Kvasir keeps the choice with the feature, and you can change it at any time.
Nothing is sent anywhere until you press the button for it.

**As files**: you read, copy or download

- `brief.md`: the confirmed lines with their sources, the challenge log and the technical notes;
- `planning-page.md`: the same lines laid out for the team that plans the work. It starts with
  the summary and the details that were set, leaves out the parts with nothing in them, and names
  them in one line at the end;
- each accepted drawing as an `.svg` picture;

and under them is the file to send to someone who uses Kvasir (step 8). **Show** reads a file
right there. **Copy** gives the Markdown text. **Copy with formatting** gives headings, lists and
tables that paste well into an email, a chat or a document. [Examples](examples/README.md) has
each file from a made-up feature.

![As files: the brief and the planning page](images/guide/17-share-files.jpg)

**As a Confluence page**: Kvasir creates a page from the brief, in your name, and updates it when
the brief changes. Anyone with access can read it, and someone who uses Kvasir can open the brief
from it. If Confluence isn't connected yet, Kvasir asks for the site, your email and an API token
right there. The token is kept encrypted in your browser.
[Sharing a brief, step by step](sharing-step-by-step.md) goes through it with pictures, from
**Create page** to updates, a teammate's edit and the page someone opens.

![As a Confluence page: what Kvasir will create, before the press](images/sharing/01-ready-to-create.jpg)

Other tools you connected in Settings, such as Aha, show under **Also send to**.

## 8. Send a brief to someone, or open one

The brief can travel to a developer and back, as a Confluence page or as a file.
[Sharing a brief, step by step](sharing-step-by-step.md) follows it all the way, with pictures.

![A brief from the idea to the developers and back](images/diagrams/round-trip.svg)

**Send it to someone who uses Kvasir** makes one file with the accepted lines only: no
conversation, no answers, no suggestions. It shows what the receiver reads first, and the name
they will see as the sender. Send it any way you like.

![Send it to someone who uses Kvasir: one file](images/guide/18-kvasir-file.jpg)

The person who gets it uses **or open a brief someone shared** on their Features page, and says
how it came: **As a file** (pick the file or paste its text) or **As a Confluence page** (paste
the page's link; Confluence is connected right there if it isn't yet). They press **Read**.

![Open a brief someone shared: as a file](images/sharing/29-open-file.jpg)

They read what it is about: the summary, who sent it, how ready it was and how many lines it
holds. **Read the whole brief** unfolds all of it. Then they choose:

- **Accept it as it is**: the lines stay locked as the sender confirmed them. A developer can then
  add their own plan in the **Plan** step: how they would build it, slices, risks and a rough
  estimate. The plan is kept apart from the brief.
- **Go through it again**: every line comes back as a suggestion, to accept, change or reject.

![What the brief is about, and how to take it](images/sharing/30-file-read.jpg)

A page that holds no brief from Kvasir can still be picked up as an idea, with one press (step 10).

**The Plan step (for a developer).** A feature opened from a Kvasir file or page has one more
step, **Plan**, between Challenge and Export. Kvasir asks how you would build what the brief
describes: the approach, the slices, the technical risks, a rough estimate and your questions for
the requester. You accept, change or reject each suggested line, or write one yourself. Kvasir
does not design anything for you. In Export the plan is a file of its own, `developer-plan.md`,
and it goes along in the Kvasir file you send on and on a page Kvasir creates. Each says that a
developer wrote it and that the requester has not confirmed it. `brief.md` does not change, and
the fresh readers and critics never read the plan.
[The walkthrough](sharing-step-by-step.md#3-a-developer-opens-the-page-and-adds-a-plan) shows a
developer doing this from a page.

Good to know:

- The sender's name is what they typed. Kvasir checks that the file was not changed after it was
  made; it cannot check who made it.
- Opening a file always makes a new feature. A file that comes back to its author does not merge
  into the feature it was made from.
- Each line carries its own id, and the receiver's feature keeps it. A file made by this version
  is format 4 (**Settings**, **About** shows it). An older Kvasir cannot open it and says so.
  Files of format 1 to 3 still open.
- A page Kvasir creates holds the brief twice: as text for people, and at the end as data in a
  folded part ("Kvasir data"). **Update the page** in Export writes the brief to the same page
  again and adds a row to its **Updates** table: who, when, and which lines were added, changed or
  removed. Kvasir reads the page first. If someone changed it, or updated it from another feature,
  Kvasir says so and writes nothing until you press **Replace the page**. A page without Kvasir's
  data is never written to. If someone removes the data part, the page still reads as a page, but
  Kvasir can no longer open the brief from it or update it.

## 9. Context

**Manage**, next to "Context" under the feature's title, opens what the feature reads.

![The context of a feature](images/guide/19-context.jpg)

- Add files (text, Markdown, Word, PDF or code) or links to public web pages. With a tool
  connected, you can also add its pages, files, issues, features or work items, read with your own
  access; a linked folder of a repository gives its text files first, then its code. Settings files such as `.json`, `.yaml` or `.env` are
  not read: that is where keys tend to be written down.
- **+ New feature** and picking up a feature ask which context to read: context saved with your
  other features, the same as an earlier feature, or files and links you add there and then.
- What you add is kept as a source named after the feature, so other features can reuse it. Each
  source says which other features read it too; deleting one removes it from all of them.
- A web page is read when you add it and again when you press **Refresh**. Kvasir only reads
  `https://` pages on the public internet: not pages on your own computer or a private network,
  not a page that needs a sign-in, and not a page that moved. Save such a page as a file and
  upload it instead.
- Context is **unreviewed**: Kvasir uses it to ask better questions and to suggest lines, which you
  still accept or reject.
- Tick **Use as reference notes** for text that says how things are today and that someone has
  checked. Kvasir then cites notes by their id and may write technical notes for the developers
  from them. [The notes format](examples/notes/README.md) has sample notes to try; the pictures in
  this guide use them.
- **Copy for a teammate** gives a source as a few lines of text: its name and its links. Your
  teammate pastes it into a feature of their own, and Kvasir reads the links with their access.
  It holds no document and no key.

## 10. Pick up a feature that already exists

On **Features**, choose **or pick up an existing feature**. Paste a link or the text of an idea
that is written down somewhere else, press **Read**, and say whether you asked for it yourself or
are checking one someone else asked for.

![Pick up an existing feature: a page from Confluence](images/sharing/26-pick-up-page.jpg)

- A link is read by the tool it belongs to, once you connected that tool (Aha, Azure DevOps,
  Confluence, GitHub or GitLab). A link to a tool you haven't connected is not read: Kvasir tells
  you to connect it first. Any other `https://` link is read as a public web page.
- Kvasir keeps the text as unreviewed material and suggests lines from it. Then it checks whether
  the feature still holds: is the problem still real, what shows it, what happens if nothing is
  done, and who decided the solution the text describes.
- Nothing from the text counts until you accept it. When you are checking someone else's
  feature, what you can't answer becomes an open question for the person who asked for it, and
  every output says a reviewer confirmed it.

![A picked-up feature: the Check step, with lines suggested from the page](images/sharing/28-picked-up.jpg)

## 11. Language and look

At the bottom of **Settings** you choose the language of the screens, English or Icelandic, and
light or dark. Both are kept in your browser. A feature's brief keeps its own language whatever
the screens are in. **About** says which version you run and which Kvasir file format it writes.

![Language, appearance and About in Settings](images/guide/21-language-and-look.jpg)

![Kvasir in dark mode](images/guide/22-dark.jpg)

![Kvasir in Icelandic, with a brief written in Icelandic](images/guide/23-icelandic.jpg)

## 12. Connect a tool (optional)

Kvasir works on its own. Under **Settings**, **Connections** you can connect the tools you
already use. Keys and tokens are kept encrypted in your browser, never in a file. Kvasir only
sends something to a tool when you press the button for it.

![Settings: Connections](images/guide/20-connections.jpg)

| Tool | What you enter | What Kvasir does with it |
|---|---|---|
| **Aha** | Your Aha account name, and an API key if you want to pick up features from Aha | Fills the fields of an Aha feature for you to copy (under **Also send to** in Export), and with the key picks up a feature by its link or reads one, with its requirements, as context. It never writes to Aha. Without connecting, tick **Keep the Aha fields as a file with each feature** to get `aha-feature.md` |
| **Azure DevOps** | Your organisation (the part after `dev.azure.com/`) and a personal access token with **Work Items: Read** | Picks up a work item, and the items directly under it, by its link, or reads them as context. Read only |
| **Confluence** | Your site, your Atlassian email, an API token, and where new pages go | Creates and updates a page from the brief (step 7), opens a brief from a page (step 8), and reads pages as context. You can also connect it right where you choose it. [Step by step](sharing-step-by-step.md) |
| **GitHub** | A personal access token; a fine-grained token with read access to contents, issues and pull requests is enough | Picks up an issue or pull request by its link, and reads a repository's README, a file, a folder or an issue as context. Read only, github.com only |
| **GitLab** | A personal access token with the `read_api` scope, made on gitlab.com under **Edit profile**, **Access tokens** | Picks up an issue or merge request by its link, and reads a project's README, a file, a folder, an issue or a merge request as context. Read only, gitlab.com only |
| **EGM** | Nothing: it is on from the start. Untick **Keep an EGM concept brief with each feature** to switch it off | Each feature also gets `concepts_brief.md`, for developers who use the [Elephant-Goldfish Model](https://egm.dev). A developer copies it into the project and runs `/egm:egm-draft concepts_brief.md`. EGM then writes a design document in the developers' own project (by default under `docs/designs/`). You can add that document to the feature to read it and compare it with the brief. The Export step opens with a **Hand over to developers** card. Nothing is sent anywhere |

Without Confluence, `planning-page.md` is the page to paste into any wiki.

Whoever runs a copy of Kvasir can leave a tool out of it with `Kvasir:Modules:<id>=false`, where
the id is `aha`, `azure-devops`, `confluence`, `egm`, `github` or `gitlab`.

## Where your work is kept

On your own computer, each feature is a folder in your features folder (shown on the Features
page). It holds `session.json` with every answer word for word, and the files from step 7. They
are rewritten each time the feature is saved. [Install](install.md#where-your-work-is-kept) lists
the files. Your AI provider receives the interview to write
its replies; nothing else leaves your computer unless you press a tool's button.
