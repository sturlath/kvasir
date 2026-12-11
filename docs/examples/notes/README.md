# Reference notes: the format, with an example

The three other files in this folder are sample reference notes. The platform they describe, a
parcel-locker service, is made up. They show the format, and Kvasir's own tests run on them.

Don't upload this README as a source. It holds an example note, and Kvasir would read it as a
real one.

## What reference notes are

Reference notes are short, checked statements about how things are today: what the product does,
what the words mean, what it talks to. With them Kvasir can ask "the platform already does X; is
your idea different?" instead of guessing.

A context source is unreviewed until you say otherwise. Kvasir only uses an unreviewed document
to ask better questions and to suggest lines, which the requester accepts or rejects. When you
tick **Use as reference notes** for a source in a feature's context panel, two things change:

- Kvasir may cite a note by its id next to a line it suggests.
- Kvasir may write technical notes for the developers from the notes. These are the only lines
  in a brief that the requester does not confirm, so they are labelled as unverified.

Tick the box only for text that someone has checked. Kvasir cannot tell a checked note from a
guess: it trusts what you mark.

## The format

A note that can be cited has an id and a status:

```markdown
### EX-012 Lockers report door events
- Status: current
- Source: platform repository, locker-agent/README.md

Each locker bank sends an event when a compartment door opens or closes.
```

- **The id** starts the line: two to five capital letters, a hyphen and three digits (`EX-012`,
  `PLAT-003`). A heading mark in front (`###`) is fine and so is bold. What follows the id on the
  line is the title.
- **The status line** comes within the next four lines that have text: `Status:` and one word.
  Use `current` for what is true today, `planned` for what is decided but not built, `draft` for
  what is not checked yet, and `historical` for what used to be true. Kvasir treats only
  `current` as something that exists today, and describes the rest as not built or no longer so.
- **The text** runs to the next note or the next heading. Kvasir keeps at most 2,000 characters
  of one note with a feature, so keep a note short: one fact, where it comes from, and what it
  means for someone with an idea.
- A `Source:` line is not required, but it is what lets a reader check the note.

An id that is only mentioned in a sentence is not a note. Text without an id is still read, but
no line can cite it.

The same rules hold for a Markdown or text file, a Word or PDF file, and a page read from a tool
you connected. Kvasir works on the plain text, so heading marks may be missing.

## Rules Kvasir keeps

- **An id stands for one note.** If the notes a feature reads define an id twice, in one document
  or in two, Kvasir refuses to cite it. The feature's Context line and its context panel name such ids.
- **Only notes read on every turn can be cited.** Each item of a notes source has a "Read on
  every turn" box. A feature reads at most 120,000 characters of notes on every turn. A document
  that does not fit is left out whole. Kvasir can still look it up, but then it is an unreviewed
  document like any other.
- **A cited note is kept with the feature** as it read when it was first cited. The brief still
  shows what a line rested on after the notes change or are removed.

## Try it with the sample notes

1. Press **+ New feature** and call it "Parcel lockers".
2. In the context step, upload `overview.md`, `glossary.md` and `integrations.md` from this
   folder. They are kept as a source named after the feature. Create the feature.
3. Press **Manage** on the feature's Context line and tick **Use as reference notes** on the
   source. It shows 26 notes with an id.
4. Describe an idea about parcel lockers. Suggested lines now carry tags such as `OV-004`, and
   the Gaps step adds the Platform expert, who reads the brief against the notes. A later feature
   can reuse the same notes from its own context step.

## Writing your own

- One file per area works well: an overview, a glossary, the integrations.
- Give each file its own prefix (`OV`, `GL`, `IN`), so that ids never collide.
- Never reuse an id for a different fact. When a note stops being true, change its status to
  `historical` and write a new note.
- Write what is true, not what is hoped. A plan gets the status `planned`.
- Leave out anything the requesters who use these notes should not read. Kvasir sends the notes
  to the AI on every turn and may quote them in a brief.

To give a teammate the same notes, use **Copy for a teammate** on the source. For a source made of
links they get the links and read them with their own access. Uploaded files are listed by name
only, so send the files themselves some other way.
