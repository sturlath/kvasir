# Sharing a brief, step by step

This page follows one brief out of Kvasir and back in, screen by screen: as a Confluence page,
then as a file. It shows both sides: Dana, who asked for the feature and wrote the brief, and a
developer who opens it in their own Kvasir.

The features are made up, about parcels; most pictures follow "Recipients extend their pickup
time", about parcels in locker banks. Each picture shows the part that matters, and its numbers
match the list under it. The Confluence pictures come from a made-up site called "acme" that runs
on the same computer, so nothing here touched a real Confluence. Confluence shows the same content in its own look. To
make the same pictures yourself, see [`tools/Kvasir.DocsDemo`](../tools/Kvasir.DocsDemo/README.md).
[Examples](examples/README.md) has the pages themselves, to open in a browser.

## The whole way, in one picture

The brief leaves the requester's Kvasir as a Confluence page or as a Kvasir file. A developer
opens it in their own Kvasir and adds a plan, which comes back the same way. Developers who use
EGM write a design from `concepts_brief.md`; it comes back to the requester, who keeps it apart
from the brief.

![A brief from the idea to the developers and back: the requester's Kvasir shares it as a Confluence page or a Kvasir file, a developer opens it and adds a plan, and the developers' design comes back](images/diagrams/round-trip.svg)

**On this page:** [One page over time](#one-page-over-time) · [1. Create the page](#1-create-the-page) ·
[What the page holds](#what-the-page-holds) ·
[2. Keep the page up to date](#2-keep-the-page-up-to-date) ·
[3. A developer opens the page and adds a plan](#3-a-developer-opens-the-page-and-adds-a-plan) ·
[4. The developers' design](#4-the-developers-design-on-a-page-of-its-own) ·
[5. Pick up a page Kvasir didn't write](#5-pick-up-a-page-kvasir-didnt-write) ·
[6. The same with files](#6-the-same-with-files)

## One page over time

Sections 1 to 4 follow one Confluence page. Kvasir writes to it only on a press, reads it first
every time, and never touches a page it didn't create.

![One Confluence page: created and updated from the requester's Kvasir, edited by a teammate, opened by a developer who adds a plan, and a design page under it](images/diagrams/confluence-page.svg)

## 1. Create the page

**Step 1: choose the page.** In the **Export** step, under **How do you want to share the
brief?**, choose **As a Confluence page**.

**Step 2: connect Confluence, once.** If Confluence isn't connected yet, the panel asks for four
things right there:

| Field | What to enter |
|---|---|
| **Confluence site** | The first part of your site's address: `acme` for `acme.atlassian.net` |
| **Your Atlassian email** | The email you sign in to Confluence with |
| **API token** | A token you create at id.atlassian.com, under **Security**, **API tokens** |
| **Where pages go** | A link to the page or folder that new pages go under |

Press **Save and check**. Kvasir checks the connection and the place, and creates nothing. The
token is kept encrypted in your browser, never in a file. Pages are created in your name, with
what your own account may do.

**Step 3: read what Kvasir will do, then press Create page.** Before anything is sent:

![Export: Kvasir will create a new page, with this title, under this folder](images/sharing/01-create-page.jpg)

1. **As a Confluence page** is chosen.
2. **What the page would show as missing.** When details are missing, **Ask me for the missing
   details** takes you back to the interview for them, or you can create the page as it is.
3. **What Kvasir will create**: a **new page** in your name, its title, where it goes
   (**Change where the page goes**) and the readiness it will show.
4. **Create page** sends one request.

When the page is there, the panel links to it and says the developers will @-mention you on the
page with their questions. From now on the panel offers **Update the page** instead, and says when
there is nothing to update.

If the answer to the request does not come back, Kvasir does not send it again by itself. It looks
for the page first, so a second press never makes a second page.

## What the page holds

![The page: summary and details](images/sharing/02-page-top.jpg)

1. **Who wrote it, and how.** A line says Kvasir wrote the page from an interview, and asks
   developers to @-mention the requester with their questions.
2. **The summary** comes first.
3. **The details that are set**: status, readiness and what is missing for the next level, who
   asked for it and when it is expected.
4. **Then every part of the brief**, in the order a planning meeting reads it. Only lines the
   requester accepted are on the page.

Further down:

- A tester's note that the requester chose to keep shows beside its line.
- The Challenge Log shows what each critic asked about, in the words the requester filed, with the
  answer and what it meant for the feature. Open questions are a table the team can fill in.
- Technical notes come last, under a heading that says they are the AI's and nobody checked them.
  Each cites the reference note it came from.
- A drawing the requester accepted is attached as a picture, under the lines it was drawn from,
  with the same content as a list under it. The pictures are sent on the same press, one request
  each.

The page ends like this:

![The page: Updates, Kvasir data and the design page under it](images/sharing/03-page-updates.jpg)

1. **Updates** lists every time Kvasir wrote the page: when, by whom, the readiness and what
   changed. This row is an update that replaced a teammate's edit (section 2).
2. **Show the changes** unfolds the lines that were added, changed or removed.
3. **Kvasir data**, folded: the brief once more, as data, so someone who uses Kvasir can open the
   brief from the page. Leave it as it is. If it is removed, the page still reads as a page, but
   Kvasir can no longer open or update it.
4. **The design page** under it (section 4).

## 2. Keep the page up to date

**Step 1: change the brief.** Change a line, accept a new one, or fill in a detail. Here Dana
made a risk line more exact.

![Export: what the update writes into the history](images/sharing/04-update.jpg)

1. **The page**, with its link.
2. **What the update writes into the page's history.** The Export panel reads the page again and
   lists it before anything is sent.
3. **Update the page.** The page gets the new brief and a new row in **Updates**, as in the
   picture of the page's end above.

**When someone else edits the page.** A teammate adds a note to the page in Confluence. Kvasir
sees it the next time you open Export:

![Export: the page was changed in Confluence after Kvasir wrote it](images/sharing/05-page-changed.jpg)

1. **What happened**, and that replacing the page loses the teammate's change.
2. **Replace the page.** Nothing is written until you press it. If the teammate's note matters,
   put it in the brief first: answer it in the interview, or write a line yourself.

Kvasir only ever writes to a page it created, and only when it holds Kvasir's own data.

## 3. A developer opens the page and adds a plan

**Step 1: open the page.** On **Features**, the developer chooses **or open a brief someone
shared**, then **As a Confluence page**. This page was changed by a teammate after Kvasir wrote it:

![Open a brief someone shared: a page that was changed](images/sharing/06-open-page.jpg)

1. **The page's link**, and **Read**. A link to another site than the one they connected is
   refused.
2. **What it is about.** Kvasir reads its own data from the page: the summary, who sent it, how
   ready it was and how many lines it holds. The sender's name is what they typed; Kvasir can
   check the data is whole, not who wrote it.
3. **The page was changed in Confluence.** The brief can then only be gone through again, and the
   page as it reads now comes along as text Kvasir may cite. Nothing in it counts until a line is
   accepted.
4. **How to take it, and who is checking it.** On a page that was not changed, **Accept it as it
   is** is there too: it keeps the lines as Dana confirmed them, as with a file
   ([user guide, step 8](user-guide.md#8-send-a-brief-to-someone-or-open-one)).
5. **Create feature.** That always makes a new feature.

**Step 2: the Plan step.** A feature that was accepted as it is has one more step, **Plan**, for
the developer:

![The Plan step: the developer's answers become suggested plan lines](images/sharing/07-plan-step.jpg)

1. **Who sent it.** Its lines are locked, and every export says they were accepted as received.
   **Go through it again** is still there.
2. **The Plan step.**
3. **Kvasir's question.** Kvasir asks how the developer would build it and checks the plan against
   the brief, here whether a parcel extended at 17:55 makes it into that night's file for the
   couriers. Kvasir does not design anything.
4. **The developer's plan**, apart from the brief, with a note that the requester has not
   confirmed it.
5. **A plan line**, from the developer's answer. Only lines the developer accepted count.

**Step 3: put the plan on the page.** In the developer's Export, the page is the same one, and
**Update the page** adds the plan to it:

![The page: the developer's plan, apart from the brief](images/sharing/08-page-plan.jpg)

1. **Developer's plan**, under a heading of its own, with a note that a developer wrote it and
   the requester has not confirmed it.
2. **The plan**: how they would build it, slices, technical risks and a rough estimate.
3. **Questions for the requester.**

The brief's lines above it are as Dana confirmed them. When Dana opens Export again, Kvasir says
the page was updated from another Kvasir feature, and lists what replacing it would remove: the
developer's plan. Dana leaves it.

## 4. The developers' design on a page of its own

When the developers have written a design from the brief, for example with EGM, they send it to
Dana. Under **The developers' design** in Export, Dana uploads the file or pastes its text. When the
brief has a page, **Put the design on a Confluence page** is there too, and one press creates a
page of its own, under the brief's page.

![Export: the developers' design, after it was put on a page](images/sharing/09-design-panel.jpg)

1. **The design**, kept as it came: **Show**, **Download**, **Remove**. It is never part of the
   brief.
2. **The design page**, with its link, and whether it holds the design as it is now.
3. **Compare it with the brief** has one reader ask Dana, in the Gaps step, where the design and
   the brief disagree.

![The design page: the note, then the design as text](images/sharing/10-design-page.jpg)

1. **Under the brief's page**, with a title that says it is the developers' design.
2. **The note**: the developers wrote it, nobody checked it in Kvasir, and it is not part of the
   brief, which is on the page above.
3. **The design itself**, as the developers wrote it.
4. **Tables, lists and code** stay as text.

Kvasir never reads a design page back, as an idea, as a brief or as context. The design here is a
good case for **Compare it with the brief**: it charges €7 by card and starts at all 140 locker
banks, where the brief says the extension is free and starts at ten.

## 5. Pick up a page Kvasir didn't write

Not every idea starts in Kvasir. A teammate wrote a page by hand: an idea and why, nothing more.
On **Features**, choose **or pick up an existing feature**:

![Pick up an existing feature: the page's text](images/guide/15-pick-up.jpg)

1. **The page's link**, and **Read**.
2. **The text Kvasir read**, and where from.
3. **Who is checking it**: here someone else than the person who asked for it.
4. **Create feature.** **Add context (optional)** above it can add what Kvasir should read beside
   it: context saved with other features, files, or links, also to other Confluence pages.

The feature starts with a **Check** step. Kvasir suggests lines from the page, says which questions
only the person who asked for it can answer, and asks whether the rest still holds. Nothing from
the page counts until you accept it, and Kvasir never changes the page it came from.

## 6. The same with files

Without Confluence, the brief goes out as files. In Export, **As files** gives `brief.md` and
`planning-page.md` to read, copy or download. **Copy with formatting** pastes headings, lists and
tables into an email, a chat or a document.

**Send it to someone who uses Kvasir** makes one file, `<feature>-kvasir.md`, with the accepted
lines only. Send it any way you like. The receiver chooses **or open a brief someone shared**, then
**As a file**, and picks the file or pastes its whole text.

From here it goes as with a page: read what it is about, then **Accept it as it is** or **Go
through it again**. A file can always be gone through again. A developer who accepts it gets the
Plan step, and their plan goes along in the Kvasir file they send back. The user guide shows
these screens: [As files](user-guide.md#7-export), and
[the Kvasir file, sent and opened](user-guide.md#8-send-a-brief-to-someone-or-open-one).

[Examples](examples/README.md#files) has the files from a made-up feature, and its Kvasir file
opens in Kvasir.

## What Kvasir never does

- Send anything to Confluence before you press the button for it, or send a request again by itself.
- Write to a page it didn't create, or to a page someone changed, unless you pressed **Replace**.
- Read a design page back, or count text from a page as part of the brief before you accept it.
- Keep your token anywhere but encrypted in your own browser.
