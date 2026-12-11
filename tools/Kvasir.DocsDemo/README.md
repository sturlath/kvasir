# Kvasir.DocsDemo

Runs Kvasir with a made-up Confluence site, for the pictures in [`docs/`](../../docs) and the
example pages in [`docs/examples/confluence`](../../docs/examples/confluence). It is not part of
Kvasir: it is not in `Kvasir.slnx`, ships with nothing, and never talks to a real Confluence.

## What it is

- **Kvasir as it runs on a computer** (Local mode, the `Development` environment), started through
  `WebApplicationFactory` on a real port so a browser can use it.
- **A made-up Confluence** (`DemoConfluence`) in place of `IConfluenceClient`. It keeps pages,
  versions and attached files in `confluence.json` in the data folder. Any site name, email and
  token connect; use made-up ones, such as site `acme` and the token `demo-token-not-real`.
- **A preview of the made-up pages** (`PagePreview`): the storage format Kvasir sent, drawn as a
  plain wiki page. Info panels, folded parts, code and attached pictures are drawn more or less the
  way Confluence draws them.

## Run it

Build it from the folder above the repository (see [Install](../../docs/install.md) for the SDK):

```bash
dotnet build kvasir/tools/Kvasir.DocsDemo/Kvasir.DocsDemo.csproj
./kvasir/tools/Kvasir.DocsDemo/bin/Debug/net11.0/Kvasir.DocsDemo.exe <data folder> [port]
```

The data folder holds Kvasir's settings and features, and `confluence.json`. Start with an empty
folder outside the repository; nothing in it belongs in git. The port is 5187 unless you give one.
The AI is the one you pick in Kvasir's own first start, as usual.

| Address | What it does |
|---|---|
| `http://localhost:5187/` | Kvasir |
| `/confluence-preview` | The pages in the made-up folder "Plans 2027", as a tree |
| `/confluence-preview/{id}` | One page, under a note that it is a made-up site. Add `?standalone=1` for a page that holds its pictures and links nowhere, as saved in `docs/examples/confluence` |
| `/confluence-preview/{id}/files/{name}` | A file attached to a page, such as a drawing |
| `POST /confluence-preview/{id}/teammate-edit` | A teammate, "Sam Teammate", adds a note to the page, as a new version. Kvasir then sees the page was changed |
| `POST /confluence-preview/hand-written` | Adds a hand-written page that holds no Kvasir data, to pick up as an idea. Answers with its id |

A page's link in Kvasir is `https://acme.atlassian.net/wiki/spaces/PLAN/pages/{id}`, with the site
you connected. Paste that into **or open a brief someone shared** or **or pick up an existing
feature**; Kvasir reads it from the made-up site.

## Rules for the pictures

- Only made-up features, people and notes: the notes in
  [`docs/examples/notes`](../../docs/examples/notes) and names such as Dana and Lee Park.
- No company name, user name or real path in a picture. Set the features folder in Kvasir's
  Settings to a folder whose path names nothing real, before you shoot the Settings or Features
  page.
- Shoot after a password or token field was saved: a field with text in it makes a grey picture.
- Show only the part of the screen the text explains, and mark what it explains with numbers.
  Under the picture, a numbered list says what each number shows. Fewer pictures are better: one
  picture a step, unless a step has two screens that look different.

[`shots/annotate.js`](shots/annotate.js) draws the marks. Paste it into the browser's console on
a page of the demo, then call `kvShot({ focus, marks, pad })`: `focus` is what the picture
shows, and each mark boxes a target and puts its number at a corner. It hides real paths, and it
answers with the part of the screen to keep. Take a screenshot of that part and save it as a JPEG
of about quality 80 in `docs/images/guide`, `docs/images/sharing` or `docs/images/handover`,
named after its step.

The EGM pictures in `docs/images/handover` show files EGM wrote, not a terminal. EGM ran in Claude
Code without its screen (`claude -p`, then `claude -p --resume` for each answer), in a small
made-up repository about the same locker platform as the notes in `docs/examples/notes`. Its
Markdown files were then shown as plain web pages on this computer and marked the same way.

## The flow drawings

The drawings in [`docs/images/diagrams`](../../docs/images/diagrams) are not screenshots. They
come from [`tools/docs-diagrams/make-diagrams.js`](../docs-diagrams/make-diagrams.js): change the
boxes, arrows or legend there and run `node tools/docs-diagrams/make-diagrams.js` from the
repository folder. It needs Node.js and no packages.
