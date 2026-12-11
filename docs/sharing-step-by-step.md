# Sharing a brief, step by step

This page follows one brief out of Kvasir and back in, screen by screen: as a Confluence page,
then as a file. It shows both sides: Dana, who asked for the feature and wrote the brief, and a
developer who opens it in their own Kvasir.

The feature is made up: "Recipients extend their pickup time", about parcels in locker banks. The
Confluence pictures come from a made-up site called "acme" that runs on the same computer, so
nothing here touched a real Confluence. Confluence shows the same content in its own look. To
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

**Step 3: read what Kvasir will do.** Before anything is sent, the panel says that Kvasir will
create a **new page** in your name, with its title, where it goes and the readiness it will show.
**Still empty for Confluence** lists details the page would show as missing; **Ask me for the
missing details** takes you back to the interview for them, or you can create the page as it is.

![Export: Kvasir will create a new page, with this title, under this folder](images/sharing/01-ready-to-create.jpg)

**Step 4: press Create page.** Kvasir sends one request. When the page is there, the panel links
to it and says the developers will @-mention you on the page with their questions. From now on
the panel offers **Update the page** instead, and says when there is nothing to update.

![Export: the page is published](images/sharing/02-page-created.jpg)

If the answer to the request does not come back, Kvasir does not send it again by itself. It looks
for the page first, so a second press never makes a second page.

## What the page holds

The page opens with a line saying Kvasir wrote it from an interview, and asking developers to
@-mention the requester with their questions. The summary comes first, with the details that are
set: status, readiness and what is missing for the next level, who asked for it and when it is
expected.

![The page: summary and details](images/sharing/03-page-top.jpg)

Then every part of the brief, in the order a planning meeting reads it. Only lines the requester
accepted are on the page. A tester's note that the requester chose to keep shows beside its line.

![The page: acceptance criteria, with the tester's notes that were kept](images/sharing/04-page-criteria.jpg)

The Challenge Log shows what each critic asked about, in the words the requester filed, with the
answer and what it meant for the feature. Open questions are a table the team can fill in.

![The page: the Challenge Log and the open questions](images/sharing/05-page-challenge-log.jpg)

Technical notes come last, under a heading that says they are the AI's and nobody checked them.
Each cites the reference note it came from.

![The page: technical notes for the developers, not confirmed by anyone](images/sharing/06-page-technical-notes.jpg)

At the end, **Updates** lists every time Kvasir wrote the page: when, by whom, the readiness and
what changed. Under it is a folded part, **Kvasir data**: the brief once more, as data, so someone
who uses Kvasir can open the brief from the page. Leave it as it is. If it is removed, the page
still reads as a page, but Kvasir can no longer open or update it.

![The page: Updates, and the Kvasir data part unfolded](images/sharing/07-page-updates-data.jpg)

A drawing the requester accepted is attached to the page as a picture, under the lines it was
drawn from, with the same content as a list under it. The pictures are sent on the same press,
one request each.

![The page: a drawing, with the same content as a list](images/sharing/08-page-drawing.jpg)

## 2. Keep the page up to date

**Step 1: change the brief.** Change a line, accept a new one, or fill in a detail. The Export
panel reads the page again and lists what an update would write into the page's history, before
anything is sent. Here Dana made one acceptance criterion exact and filled in the Product Manager;
the readiness drops to DOR 1 until the tester reads the changed criterion.

![Export: what the update writes into the history](images/sharing/09-update-preview.jpg)

**Step 2: press Update the page.** The page gets the new brief and a new row in **Updates**.
**Show the changes** unfolds the lines that were added, changed or removed.

![The page: a new row in Updates, with its changes unfolded](images/sharing/10-page-updated.jpg)

**When someone else edits the page.** A teammate adds a note to the page in Confluence. Their
name is now on the page, as version 3.

![The page: a teammate added a note in Confluence](images/sharing/11-teammate-edit.jpg)

Kvasir sees it the next time you open Export, and says what replacing the page would lose. The
button is now **Replace the page**, and nothing is written until you press it. If the teammate's
note matters, put it in the brief first: answer it in the interview, or write a line yourself.

![Export: the page was changed in Confluence after Kvasir wrote it](images/sharing/12-page-changed.jpg)

Kvasir only ever writes to a page it created, and only when it holds Kvasir's own data.

## 3. A developer opens the page and adds a plan

**Step 1: paste the link.** On **Features**, the developer chooses **or open a brief someone
shared**, then **As a Confluence page**, pastes the page's link and presses **Read**. A link to
another site than the one they connected is refused.

![Open a brief someone shared: the page's link](images/sharing/13-open-from-page.jpg)

**Step 2: read what it is about.** Kvasir reads its own data from the page: the summary, who sent
it, how ready it was and how many lines it holds. The sender's name is what they typed; Kvasir
can check the data is whole, not who wrote it.

If the page was changed in Confluence after Kvasir wrote it, as in step 2 above, Kvasir says so.
The brief can then only be gone through again, and the page as it reads now comes along as text
Kvasir may cite. Nothing in it counts until a line is accepted.

![Open a brief: the page was changed in Confluence, so it can only be gone through again](images/sharing/14-open-changed-page.jpg)

On a page that was not changed, both ways are open. **Accept it as it is** keeps the lines as Dana
confirmed them; **Go through it again** makes each one a suggestion. Here the developer accepts
it as it is and presses **Open it as it is**. That always makes a new feature.

![Open a brief: accept it as it is](images/sharing/15-accept-as-is.jpg)

**Step 3: the received feature.** The banner says who sent it and that its lines are locked. Every
export says they were accepted as received. **Go through it again** is still there. The feature
has one more step, **Plan**, for the developer.

![The received feature, with the Plan step](images/sharing/16-received.jpg)

**Step 4: the Plan step.** Kvasir asks how the developer would build it, and turns the answers into
suggested lines of a plan: how we would build it, slices, technical risks, a rough estimate and
questions for the requester. It checks the plan against the brief, here asking how the couriers
get the new last day in time. The developer accepts the lines that hold. Kvasir does not design
anything.

![The Plan step: the developer's answers become suggested plan lines](images/sharing/17-plan-step.jpg)

**Step 5: put the plan on the page.** In the developer's Export, the page is the same one, and
**Update the page** adds the plan to it.

![The developer's Export: the update adds the plan](images/sharing/18-plan-update.jpg)

On the page, the plan has a heading of its own, **Developer's plan**, with a note that a developer
wrote it and the requester has not confirmed it. The brief's lines are as Dana confirmed them.

![The page: the developer's plan, apart from the brief](images/sharing/19-page-plan.jpg)

**What Dana sees.** When Dana opens Export again, Kvasir says the page was updated from another
Kvasir feature, and lists what replacing it would remove: the developer's plan. Dana leaves it.

![Dana's Export: the page was updated from another Kvasir feature](images/sharing/20-updated-elsewhere.jpg)

## 4. The developers' design on a page of its own

When the developers have written a design from the brief, for example with EGM, they send it to
Dana. Under **The developers' design** in Export, Dana uploads the file or pastes its text. It is
kept as it came, and is never part of the brief. When the brief has a page, **Put the design on a
Confluence page** is there too.

![Export: the developers' design, with the button to put it on a page](images/sharing/21-design-panel.jpg)

One press creates a page of its own, under the brief's page. The panel links to it and says when
the page holds the design as it is now.

![Export: the design page is made](images/sharing/22-design-page-made.jpg)

The design page opens with a note: the developers wrote it, nobody checked it in Kvasir, and it is
not part of the brief, which is on the page above. Then the design follows, as text: headings,
lists, tables and code as the developers wrote them.

![The design page: the note, then the design](images/sharing/23-design-page-top.jpg)

![The design page: a table and code, as text](images/sharing/24-design-page-body.jpg)

Kvasir never reads a design page back, as an idea, as a brief or as context. **Compare it with
the brief** in the same panel has one reader ask Dana, in the Gaps step, where the design and the
brief disagree. The design here is a good case for it: it charges €7 by card and starts at all 140
locker banks, where the brief says the extension is free and starts at ten.

## 5. Pick up a page Kvasir didn't write

Not every idea starts in Kvasir. A teammate wrote this page by hand.

![A hand-written page in Confluence](images/sharing/25-hand-written-page.jpg)

On **Features**, choose **or pick up an existing feature**, paste the page's link and press
**Read**. Kvasir shows the text it read. Say who is checking it, here someone else than the person
who asked for it.

![Pick up an existing feature: the page's text](images/sharing/26-pick-up-page.jpg)

**Add context (optional)** can add what Kvasir should read beside it: context saved with other
features, files, or links, also to other Confluence pages. Then press **Create feature**.

![Pick up: context for the feature](images/sharing/27-pick-up-context.jpg)

The feature starts with a **Check** step. Kvasir suggests lines from the page, says which questions
only the person who asked for it can answer, and asks whether the rest still holds. Nothing from
the page counts until you accept it, and Kvasir never changes the page it came from.

![The picked-up feature: lines suggested from the page](images/sharing/28-picked-up.jpg)

## 6. The same with files

Without Confluence, the brief goes out as files. In Export, **As files** gives `brief.md` and
`planning-page.md` to read, copy or download. **Copy with formatting** pastes headings, lists and
tables into an email, a chat or a document.

![Export: As files](images/guide/17-share-files.jpg)

**Send it to someone who uses Kvasir** makes one file, `<feature>-kvasir.md`, with the accepted
lines only. It shows what the receiver reads first. Send it any way you like.

![Export: the Kvasir file](images/guide/18-kvasir-file.jpg)

The receiver chooses **or open a brief someone shared**, then **As a file**, and picks the file or
pastes its whole text.

![Open a brief someone shared: as a file](images/sharing/29-open-file.jpg)

From here it goes as with a page: read what it is about, then **Accept it as it is** or **Go
through it again**. A file can always be gone through again. A developer who accepts it gets the
Plan step, and their plan goes along in the Kvasir file they send back.

![Open a brief: what it is about, and how to take it](images/sharing/30-file-read.jpg)

[Examples](examples/README.md#files) has the files from a made-up feature, and its Kvasir file
opens in Kvasir.

## What Kvasir never does

- Send anything to Confluence before you press the button for it, or send a request again by itself.
- Write to a page it didn't create, or to a page someone changed, unless you pressed **Replace**.
- Read a design page back, or count text from a page as part of the brief before you accept it.
- Keep your token anywhere but encrypted in your own browser.
