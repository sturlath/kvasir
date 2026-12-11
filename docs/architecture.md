# How Kvasir is built

This page is for someone who wants to change Kvasir or add a tool to it. The rules an agent or a
contributor must keep are in [`AGENTS.md`](../AGENTS.md); this page explains why the code looks
the way it does.

## The idea in one paragraph

A requester describes a feature idea. An AI interviews them and suggests lines for a brief. A
line is in the brief only after the requester accepted it. Everything Kvasir produces (the file,
what a tool gets, what the reviewing readers see) is built from those accepted lines and nothing
else. The AI is a scribe, not an author.

## Projects

| Project | What it holds |
|---|---|
| `src/Kvasir.Core` | The feature session model, the brief editing rules, `ConfirmedBrief`, readiness, the renderers, context sources and reference notes, and the folder stores. No UI, no HTTP |
| `src/Kvasir.AI` | The AI providers, the JSON turn protocol and its parser, and the three engines: interview, Gaps and Challenge |
| `src/Kvasir.Integrations` | Every outbound call except the AI: one client per tool, the request policy, and turning HTML and documents into plain text |
| `src/Kvasir.Data` | Hosted mode storage: EF Core SQL Server stores keyed by user, and the migrations |
| `src/Kvasir.Web` | The Blazor Server pages, the Local and Hosted service sets (`Hosting/`), the services a page works through (`Services/`), and the tool modules (`Modules/`) |
| `src/Kvasir.AppHost`, `src/Kvasir.ServiceDefaults` | Aspire: runs the web app with a dashboard. Project resources only, no containers |

`prompts/` and `templates/` are copied next to the app and read through `ContentLibrary`. The
skills in `.claude/skills` (Claude Code), `.github/skills` (GitHub Copilot) and
`desktop-skill/` (the Claude app) read the same files, so the app and the skills behave the same
way. `desktop-skill/build.ps1` packs the Claude app skill with the prompt files into one zip
(`artifacts/kvasir-skill.zip`); `DesktopSkillTests` checks that every file the prompts point at
is in it.

| Folder | What it is |
|---|---|
| `prompts/` | All AI behaviour: core rules, interviewer, drafter, lenses, critics, the developer's Plan step, and the app's turn protocol (`prompts/app/`) |
| `templates/` | The brief, the DOR ladder, and what each export place gets |
| `.claude/skills/`, `.github/skills/`, `desktop-skill/` | Skill wrappers for Claude Code, GitHub Copilot and the Claude app |
| `tests/` | Unit and component tests; `tests/fixtures/transcripts/` for anonymised sessions |
| `docs/` | The user guide with its pictures, install, Claude Desktop, this page, hosting, the Icelandic word list, and sample reference notes in `examples/notes/` |

## From an answer to the brief

1. **A turn.** `InterviewEngine` builds a prompt from the files in `prompts/`, the session so far
   and the feature's context, and sends it to the provider the user chose.
2. **A reply is only a suggestion.** `ReplyParser` reads the model's JSON. Every suggested line
   must name where it comes from: an answer the requester gave, a piece of material, or a
   reference note. A reply that cites something unknown is invalid as a whole. No reply can mark
   a line as confirmed.
3. **The requester decides.** `BriefEditor` holds the rules for accepting, editing and rejecting
   lines. Only it changes the brief.
4. **Outputs read the confirmed view.** `ConfirmedBrief`
   (`src/Kvasir.Core/Brief/ConfirmedBrief.cs`) is the session with everything unconfirmed taken
   out. `brief.md`, each destination's text and what the Gaps readers and the Challenge critics
   see are all built from it. A new output takes a `ConfirmedBrief`, never a `FeatureSession`.

**What a fold may say beyond its lines.** Folding an answer to a reader's finding
(`fold-gap-answer`) may also return `settles`, the ids of other findings the answer answers, and
`answered: false` when it does not answer its own question. STATE lists the open findings, and a
reply that names any other id is invalid, so a finding that was kept, dismissed or answered is
never changed by it. `GapsEngine` applies these only after a valid reply: recording an answer
leaves the finding open, and a failed call changes no finding. Folding a critic's answer
(`fold-challenge-answer`) may return `logTopic`, a short line naming what was asked, in the
brief's and the answer's words. It is only a proposal: the Challenge Log row of a question asked
in this version holds the topic the requester filed (`ChallengeQuestion.Topic`), and without one
the question has no row. A question stored before topics (`TopicNeeded` unset) keeps printing
as it was asked. "I don't know", to a finding or a critic, calls no model: the question is
suggested as an open question that cites the answer. The app counts the suggestions a turn added
(`ConversationTurn.NewLines`) and says so under the turn; the model's own words never claim it.

**The readers.** `GapsEngine.RunAsync` runs the readers that apply (`Lenses.All`, the Platform
expert only with notes). Each asks at most three questions; repeated questions are merged by
`SameQuestions`, and one run adds at most `MaxFindingsPerRun` (8) new findings, the most serious
first. Two more readers run only on the requester's press and never in a run of all readers
(`Lenses.OnRequest`): the design reader (`CheckDesignAsync`) reads the brief beside
`FeatureSession.Design`, and the code reader (`CheckCodeAsync`) reads it beside documents the
requester ticked, by source id and document key and only while in the feature's own list (never a path), within 60,000 characters,
for that run only: nothing is pinned as material. Neither counts as a run of the readers, and only
the Platform expert's findings keep note ids.

**The developers' design.** `FeatureSession.Design` (`ReturnedDesign`) is a design document the
developers wrote from the brief, added by the requester as a file or pasted text and kept as it
came. It is not a `Material`: the interviewer, the fresh readers and the critics never see it, no
line can cite it, and no output, Kvasir file or page holds it. It is shown as plain text, given back
as it came on Download, and read only by the design reader, on the requester's press. Its questions
are findings like any other, so what the requester decides reaches the brief through the usual fold
and Accept. An earlier Kvasir keeps it as extension data, so no new schema is needed.

A connected tool may offer a place for the design apart from the brief (`IDesignShare`, shown under
the design in Export). Confluence does: `ConfluenceDesignPublisher` puts it on a child page of the
feature's own page, on the requester's press, like the brief's page: the attempt is saved first, one
request a press, an unknown result is settled by the page's marker (`kvasirdesign<id>`) and a
fingerprint of the design, and a page that changed in Confluence is replaced only on Replace. The page
opens with a note that the developers wrote it and nobody checked it in Kvasir, then the design,
converted by `MarkdownXhtml` (headings, lists, tables, quotes, code; every character text). The
record is kept with the feature as a module value (`confluenceDesignPage`). The import and the
context reader refuse a page with the design marker, so it never comes back in.

**Source tags.** The skills' `brief.md` tags each line with its sources, `[A3]` meaning answer 3
in the `session.md` beside it. The app's `brief.md` leaves the answer ids out, since no file
beside it holds the answers, and keeps the tags a reader can look up: note ids, attachments and
materials.

**In numbers.** `BriefSection.Figures` holds one figure a line. It was added last to the enum, so
a section stored as a number keeps its meaning, and its place after Problem & Context comes from
`Sections.BodySections`. It is optional: an empty one is left out of every output, and Export
never asks for it. A feature that holds a figure, or a critic question that needs a topic, is
written with schema 5, which an earlier Kvasir refuses.

**Settings the top bar shows.** `SettingsChanged` is a scoped notifier, one per circuit, holding
no user data. The AI choice, Settings and the first-start setup raise it after a save, and
`MainLayout` reloads the AI it names.

**Brief files.** Every output that is a file implements `IBriefFile`
(`src/Kvasir.Core/Publish/IBriefFile.cs`): `brief.md` and `planning-page.md` are built in, and a
module may add one that the user switches on, as the Aha module does with `aha-feature.md` and the
EGM module with `concepts_brief.md`. A file
is built as a `MarkdownDocument`: the same blocks are written to the file and shown in the Export
step's Files tab, where every value is plain text, so a requester's words never become markup.
In Local mode `FolderFeatureStore` rewrites the files that are on at every save and removes one
that was switched off; in Hosted mode they are only built when asked for.

The one kind of line the requester does not confirm is a technical note for developers. It is
labelled as unverified, it must cite reference notes, and it exists only when the feature uses
reference notes.

**Drawings.** A reply may offer one drawing: a flow (boxes and arrows) or a sequence (who tells
whom what) of lines that are already confirmed. `ReplyParser` checks it with `DrawingRules` and
refuses one that cites anything but confirmed lines of its own part. `BriefEditor` adds it as a
suggestion, and it counts when the person accepts it. `SvgDrawing` lays the picture out and
writes the SVG from XML nodes: rows by the longest path from the start, a lane of its own for
every arrow that does not go to the next row. `ConfirmedBrief.Drawings` holds the accepted
drawings whose lines are all still confirmed, each marked when a line changed since. The files
show a drawing as a link to `drawings/<id>.svg`, a caption and the same content as a list
(`MarkdownDrawing`); a Kvasir file carries the data (`SentDrawing`) and the receiver's Kvasir
draws it again; a page a tool creates shows the picture as a file attached to it. The fresh
readers and the critics get the brief without drawings.

**A page that can be picked up and updated.** A page a tool module creates from the whole brief
ends with two parts of Kvasir's own: a history (`SentUpdate`, one row an update) and the brief
as data, the same block a Kvasir file holds (`KvasirFile.TryWriteBlock`). A module that reads
such a page back offers its data like a file (`ReceivedOffer`), and the feature keeps which
page it came from. Updating is a read, then one write: `BriefChanges.Same` decides whether
there is anything to send, `BriefChanges.Between` is the list a person reads, and the page's
version tells whether it changed since the feature last wrote or read it. The data also says
which version it was written as, so a page that someone changed by hand shows as such to any
Kvasir. An update attempt is saved before it is sent and settled by reading the page; a feature
that holds one is written with schema 4, which an earlier Kvasir refuses.

**What the team reads.** `brief.md` is the working file: a body section with nothing confirmed
says so, but a detail nobody gave, an empty Challenge Log and empty technical notes are left out.
The planning page and a page a tool creates start with the summary and the details that were set,
leave out empty parts, and end with one line naming the parts not covered yet (In numbers and Open
Questions are optional, so they are never named there). `MarkdownDocument.ToHtml` gives any file
as HTML with every value escaped, for **Copy with formatting**.

**From one person to the next.** A brief travels as a Kvasir file (`src/Kvasir.Core/Sharing`).
`SentBrief.From` takes a `ConfirmedBrief` and a stamp (who sends it, when, from which feature),
so nothing unconfirmed can be in it. `KvasirFile.TryWrite` writes the text a person reads
(`SentBriefDocument`) and, under it, a block of data: the JSON of the `SentBrief` with its
SHA-256 in front, as Base64 between two marker lines. `KvasirFile.TryRead` finds the block by
its markers, skips every character that is not Base64 (so a quoted or re-wrapped file still
reads), checks the checksum and then checks the data whole: an unknown value, section or field
refuses the file. The readable text is never parsed. It is not an `IBriefFile`: those are
rebuilt at every save, and this file has a sender and a time, so it is made on a button press.

The receiver opens the file on the board (`ReceivePanel`, `ReceivedImporter`). Nothing is
created and no AI is called until they choose:

- *Go through it again*: every line becomes a `Suggested` item that cites one material of kind
  `received`, and the feature is checked like any picked-up feature.
- *Accept it as it is*: `BriefEditor.AddReceived` adds the lines as `Confirmed`, with the
  Tester verdicts the sender's Kvasir gave them, so the readiness is the one that was sent.
  The feature keeps a `Received` record (sender, dates, checksum, mode, earlier hops, the
  sender's Challenge Log and technical notes). While the mode is `Accepted`, a line with origin
  `Import` is locked: `BriefEditor` refuses to edit, remove, replace or add, `ReplyParser`
  refuses a reply that replaces one, and the three engines refuse to run. `ConfirmedBrief`
  carries the hops, and `ConfirmationNote` is what every renderer prints about who confirmed
  the lines. `ReopenReceived` is the one way back: the lines become suggestions again.

A feature with a `Received` record is stored with schema 3, every other feature with schema 2,
so an earlier Kvasir refuses a received feature and cannot open it with its locks off.

**The developer's part.** A received feature has a Plan step (`PlanView`), which is a view on
the feature page and not a stage. A brief that was accepted as it is opens on that step until a
plan exists. The step shows its fixed first question without storing anything: a plan starts with
the developer's first answer. Its lines are ordinary `BriefItem`s in five plan sections
(`Sections.PlanSections`), which are not among `Sections.BodySections`: every loop that builds
the brief, its readiness, the readers' and the critics' text passes them by. The step has its own
conversation (`FeatureSession.Plan`) and its own turn, `TurnTask.Plan` in `InterviewEngine`,
read from `core-rules.md`, `developer.md`, `drafter.md` and `app/plan-protocol.md`. The brief is
in its STATE as read-only lines. Three rules keep the two parts apart, each held by both
`ReplyParser` and `BriefEditor`: a plan turn suggests plan sections only and no other turn
suggests one; a plan line cites an answer given in the Plan step (`Answer.InPlan`), and no line
of the brief may cite one; a line replaces only a line of its own part. No other turn is shown
the plan lines or the plan answers. A plan that came with a received brief is kept as material
of its own (kind `received-plan`), apart from the received brief's text: only the Plan step
reads it, and no line of the brief may cite it. The plan stays open while the brief is accepted
as received.

`ConfirmedBrief.Plan` holds the confirmed plan lines. `DeveloperPlanFile` is an `IBriefFile`
with `AppliesTo`, so `developer-plan.md` is written and offered only while there is a plan. The
page built from the whole brief appends the plan under its own heading, and
`ExportNeeds.WholeBrief` lists the empty plan parts once a plan was started; Export sends such a
part to the Plan step, not to the interviewer. A Kvasir file of format 2 or later carries the plan, and from
format 3 every line carries its id, which the receiver's feature keeps. Format 4 may hold the In
numbers section. Kvasir writes format 4 and still reads 1 to 3; a file of an earlier format with
figures in it is refused. A received plan arrives locked when the brief is accepted, and as
suggestions when it is gone through again.

## Context and reference notes

Kvasir ships knowing nothing about anyone's product. Each feature reads **context sources**:
uploaded files, public web pages and pages read from a connected tool. A source is stored once per
user (`IContextSourceStore`) and a feature keeps the ids of the sources it reads
(`FeatureSession.ContextSourceIds`), so several features can read the same source. Context is managed
from the feature (`FeatureContextPanel`): what is added there goes into a source named after the
feature, and the board summary (`FeatureSummary.ContextSourceIds`) tells which other features read a
source. Settings has no context part.

- A document of an ordinary source is **material**. The interviewer can look it up
  (`S1/D3`: source 1, document 3) and cite it next to a suggestion. Material never confirms
  anything and never supports a technical note. Uploads and repository folders also read code
  files (`CodeFiles`: source code only, no settings or data files, where keys tend to be written
  down); the code reader in Gaps reads them on request.
- A source the user marked as **reference notes** is different. A note has an id and a status
  (`ClaimText` finds them; [`examples/notes`](examples/notes/README.md) describes the format).
  Notes that are read on every turn can be cited by id, and technical notes may rest on them.

Three rules keep notes honest (`FeatureContext`, built once per run by `FeatureContextLoader`):

- An id can be cited in a run only when the note's text was in that run's prompt. Notes that do
  not fit under the cap (120,000 characters, whole documents only) can still be looked up, but
  then they are material.
- An id that stands for two notes cannot be cited.
- A cited note is kept with the feature as it read when it was first cited
  (`FeatureSession.CitedNotes`), so the brief still shows what a line rested on after the notes
  change.

**Sharing.** `ShareText` writes a source as a few lines of text: its name, whether it is
reference notes, and one link per line. A teammate pastes it into a feature of their own, sees what it
would add, and presses Add. The links are then read with their own access. The text holds no
document and no key, and nothing in it is followed as an instruction.

A source gets its documents through a provider (`src/Kvasir.Core/Context/IContextProvider.cs`):
`IUploadContextProvider` for files, which is built in, and `ILinkContextProvider` for links,
which a tool module brings. One link provider needs no tool: `WebContextProvider`
(`src/Kvasir.Web/Services`) reads a public https page through `WebPageClient`
(`src/Kvasir.Integrations/Web`). It is registered after the modules, so a connected tool still
reads its own links, and it is the only code that requests a link a user pasted. `WebAddress`
refuses anything but https on the default port without user info, and refuses this computer and
private networks; the client's handler checks every address again when it connects, follows no
redirect, sends no cookie or credential, and stops at 20 seconds or 2 MB. A page read this way is
unreviewed material, like an uploaded file. `Kvasir:Context:WebPages=false` switches it off.

## Tools are modules

Kvasir works with no tool: the brief is a file you download. A tool adds to that through a small
set of contracts in `src/Kvasir.Web/Modules/`:

| Contract | What a module provides |
|---|---|
| `KvasirModule` in `ModuleCatalog` | The module's id, its name, the words that give it away in code, and a function that registers its services |
| `IToolConnection` | A row and a panel under Settings, Connections. `StatusAsync` reads settings and the browser secret and sends nothing. A tool with nothing to connect to sets `ConnectionStatus.Label` and `OpenLabel`, so its row never says "Connected" |
| `IExportDestination` | A place in the Export step, `Needs(ConfirmedBrief)` for the places it has for text, and an optional link to what it created. With a `ShareChoice` it is one of the ways to share the whole brief, next to files, offered also before it is connected; without one it is a tab under "Also send to" once connected |
| `IIdeaImport` | Reads a feature from a pasted link (`Recognises`, `ReadAsync`) for the Features page's pick-up panel. It never requests the pasted link: it takes an id out of it, refuses another site, and builds its own request. `IsOnSite` says a link is on the tool's site even when it can't read it: such a link is never read as a public web page, and when the tool isn't connected the user is told to connect it. Every text it returns becomes material. `FeaturePickUp` asks the connected tools first; a link no tool claims goes to `WebPageImport`, the same public page reader as for context |
| `ILinkContextProvider` | Reads a pasted link into documents for a context source |
| `IBriefFile` | A Markdown file made from the brief, kept with each feature when the user switches it on. It needs no connection |
| `IOpenFeature` | What a module may do with the open feature: send on a button press, read, and see the last result. A module never gets the store |

A module's code lives in three folders that carry its name:
`src/Kvasir.Web/Modules/<Tool>/`, `src/Kvasir.Integrations/<Tool>/` and
`src/Kvasir.Core/Publish/<Tool>/`. Nothing else in `src/` names the tool.
`CoreNamesNoToolTests` scans the source for each module's words and fails when it finds one
outside those folders.

A tool whose module offers a `ShareChoice` (`src/Kvasir.Web/Modules/ShareChoice.cs`) is named
in two places before it is connected: the Export step's "How do you want to share the brief?"
and the Features page's "How was it shared?". Choosing it shows the tool's own connect panel in
place (`ConnectInPlace`, the same panel as in Settings). How a feature is shared is kept with it
(`FeatureSession.ShareAs`, the id of the place; nothing when never chosen). Any other tool is
named only after it is connected; until then the Connections list in Settings is the only place
that names it.

The modules today are Aha, Azure DevOps, Confluence, EGM, GitHub and GitLab. The Azure DevOps module only reads:
it has a connection (an organisation and a personal access token kept in the browser), an
`IIdeaImport` that reads a work item and the items directly under it from a pasted link, and an
`ILinkContextProvider` that reads the same as context, one document a work item. The Aha module
reads a feature with its requirements as context the same way, with the API key, from the site
the user connected. Its
requests go to `dev.azure.com/{organisation}` only; a child's link in an answer is never
requested, only its number is taken. The GitHub module also only reads, and only from github.com:
its connection is a token kept in the browser, its `IIdeaImport` reads an issue or pull request,
and its `ILinkContextProvider` reads a repository's README, a file, the Markdown and text files of
a folder, or an issue with its comments. `GitHubLinks` takes a pasted link apart into checked parts
(owner, repository, number, ref, path); `GitHubClient` builds each request from those parts on
`api.github.com` and never uses a link from an answer. Its name patterns leave "GitHub Copilot",
one of the AI providers, alone. The GitLab module has the same shape for gitlab.com:
`GitLabLinks` reads a project's full path (groups and subgroups) and what follows `/-/` (an
issue, a merge request, a file or a folder), and `GitLabClient` builds each request on
`gitlab.com/api/v4` with the project path escaped as one id. What both read from a repository
(a path checked segment by segment, a file's base64 text) is shared in
`src/Kvasir.Integrations/Http/RepositoryText.cs`, which names no tool. The EGM module is the smallest kind: EGM (the
Elephant-Goldfish Model, https://egm.dev) is a plugin developers run in their coding agent, so the
module has no client and no key. It is a switch in its Settings row and one brief file,
`concepts_brief.md`, laid out under EGM's concept brief headings
(`src/Kvasir.Core/Publish/Egm/EgmConceptBrief.cs`) so EGM's draft step starts from the confirmed
brief. Its Alternatives Weighed section is left out when the requester confirmed no alternative,
so the draft step asks for it instead of reading an empty section. A copy of Kvasir can leave a module out with
`Kvasir:Modules:<id>=false`; that module then registers nothing, and a test renders the pages
with every module off.

### Adding a module

1. **Client.** Put the tool's REST client in `src/Kvasir.Integrations/<Tool>/`. Follow the
   request policy there: https only, a host built from a validated site name, no redirects, the
   credential passed per request. Never build a request from a link a user pasted; read an id out
   of it and refuse a link on another site than the connected one. (The public web page reader
   is the one exception, and a module never uses it.)
2. **Renderer.** If the tool takes the brief, put the code that builds its text in
   `src/Kvasir.Core/Publish/<Tool>/`. It takes a `ConfirmedBrief`. List the fields it fills in
   `ExportNeeds`, so the Export step can show which are still empty.
3. **Module folder.** In `src/Kvasir.Web/Modules/<Tool>/` add:
   - a settings class that owns the names of the module's keys in the user's settings;
   - a connection (`IToolConnection`) and its panel, derived from `ConnectionPanelBase`. Keys and
     tokens go to `IUserSecrets`, which keeps them encrypted in the user's browser;
   - whichever of `IExportDestination` (tab derived from `ExportTabBase`), `IIdeaImport` (a link
     reader for picking up a feature), `ILinkContextProvider` and `IBriefFile` the tool supports.
     A brief file is for users who don't connect the tool, so its switch lives in the module's
     connection panel and works without a connection;
   - a `<Tool>Module` class with a `KvasirModule Definition`. Register the client with
     `AddToolClient`, which turns redirects and automatic retries off.
4. **Catalog.** Add the definition to `ModuleCatalog.All`. That file is the one place outside
   the module's folders that names it.
5. **Tests.** Component tests use `KvasirHarness`, which starts with no tool connected. Add a
   helper that connects yours with a fake client. `CoreNamesNoToolTests`,
   `ModuleSwitchTests` and the tests on registered component types pick the new module up from
   the catalog.

Two rules a module cannot bend: nothing is sent to the tool except on the user's own press of a
button, and a create request is sent once and never retried automatically.

## Two modes

`Kvasir:Mode` chooses the service set (`src/Kvasir.Web/Hosting/KvasirServices.cs`).

- **Local** (default): one person, no sign-in. Features are folders under the user's documents,
  sources and settings are files in their profile, and they choose their own AI.
- **Hosted**: users sign in, every store call is for the current user, data is in SQL, and one
  AI is configured for everyone. No user data is held in a singleton and no file is read from
  the server's own profile. See [`hosting.md`](hosting.md).

In both modes a user's keys and tokens stay in their browser, encrypted. They are never written
to a file, a database, a log or an exception message.

**The first start.** The Features page sends a user to the setup (`Components/Pages/Welcome.razor`)
until `KvasirSettings.Welcomed` is set. In Local mode, a user who already chose an AI is not sent
there either. The setup asks one thing at a time through the same parts Settings shows
(`ProviderChoice`, `FeaturesFolderField`, `ConnectionList`, `LanguageChoice`, `ThemeChoice`
in `Components/Shared`), so the two pages can't drift apart. It saves what a step changed
before moving on, and it leaves out the AI and folder steps when hosted, and the tools step when a
copy offers no tool.

## Two languages

Kvasir speaks English and Icelandic, in two separate places:

- **The screens** follow the language the person chose in Settings. It is the request's UI culture
  (`src/Kvasir.Web/Hosting/ScreenLanguage.cs`), kept in a cookie; numbers and dates are written
  the same way in both, so nothing written to a file or sent to the model changes with it.
- **A brief** has its own language (`FeatureSession.Language`, absent for English), chosen when
  the feature is made, and carried by `ConfirmedBrief.Texts` to every file and page made from it.
  A received brief keeps the sender's language.

The English text is the key (`T["Save"]` on a screen, `t["Summary"]` in Core). The Icelandic
text is in a `<Name>.is.json` file beside the source, embedded in its assembly and read by
`src/Kvasir.Core/Text/Texts.cs`. A text with no entry shows in English. `TranslationTests`
keeps the source and the files in step.

The model always gets STATE and the brief's headings in English, with a line naming the brief's
language; the prompts ask it to write what a person reads in that language.

## Stored data keeps loading

A feature, a settings file or a source saved by an earlier version still opens, and is written
back without loss:

- Names an earlier version wrote are read through `src/Kvasir.Core/Storage/LegacyNames.cs`.
- Properties the current code does not know are kept as extension data and written back as they
  were. A module reads its own keys from there.
- Kinds are stored as open strings, so a kind a module introduced loads even when that module is
  off.
- Files are replaced through `AtomicFile`, which writes a temporary file and moves it into place.

`StoredDataTests` loads files frozen from earlier versions, saves them and compares.

## Tests that guard the boundaries

| Test | What it keeps true |
|---|---|
| `CoreNamesNoToolTests` | Only a module's own folders name its tool |
| `ModuleSwitchTests` | A module that is switched off registers nothing, and the pages work with every module off |
| `PromptNeutralityTests` | The prompts for Idea, Interview, Gaps and Challenge name no tool |
| `ExportNeedsTests` | Each destination's fields and `ExportNeeds` stay in step |
| `ConfirmedBriefTests` | Unconfirmed content never reaches an output |
| `ReferenceNotesTests`, `FeatureContextTests` | Only notes that were read can be cited; a duplicate id cannot |
| `StoredDataTests` | Files from earlier versions load and are written back unchanged |
| `KvasirFileTests` | A Kvasir file holds confirmed lines only, reads back as written, and is refused when damaged, cut off or from a newer version |
| `DeveloperPlanTests`, `PlanStepTests` | The developer's part: only on a received feature, only in plan sections, resting on what the developer said in the Plan step, absent from the brief's own outputs, and labelled wherever it is printed |
| `ReceivedTests` | Lines accepted as received are locked and every output says so; gone through again, none reaches an output unaccepted |
| `RenderedFilesTests`, `IcelandicTests` | `brief.md`, the planning page, the Aha file and the page a tool creates stay as frozen in `tests/Kvasir.Core.Tests/Golden/`, in English and in Icelandic |
| `TranslationTests` | Every text the code asks for has an Icelandic entry, every entry is used, a text has one translation, and no value or tag is lost |
| `DesktopSkillTests` | The Claude app skill zip holds every file its prompts point at, and its front matter is what the Claude app accepts |

All tests that need reference notes use the made-up notes in `docs/examples/notes`.

## Build and test

```powershell
dotnet build Kvasir.slnx
dotnet test --solution Kvasir.slnx        # Microsoft.Testing.Platform, opted in via global.json
```

- The build needs the .NET 11 SDK ([install](install.md)). Zero warnings is the rule.
- The live provider checks are skipped unless you set `KVASIR_LIVE=1`.
- The SQL store tests use LocalDB and are skipped where it isn't installed.
- While Kvasir is running from this folder it locks `bin\Debug`. Stop it, or build and test with
  `-c Release`.
- New database migration: `dotnet tool restore`, then
  `dotnet ef migrations add <Name> --project src/Kvasir.Data --startup-project src/Kvasir.Data`.
- The version and the repository address that Settings shows under About are set in
  `Directory.Build.props`. The build adds the commit it was made from.

## Packages

Every package and why it is here. A new one is added to this list with its reason.

| Package | Why |
|---|---|
| `Microsoft.Extensions.Http.Resilience`, `Microsoft.Extensions.ServiceDiscovery`, `OpenTelemetry.*` | Aspire service defaults (telemetry to the dashboard, resilient HTTP) |
| `GitHub.Copilot.SDK` | The GitHub Copilot provider |
| `Anthropic`, `Anthropic.Foundry` | Claude on Azure AI Foundry |
| `Azure.AI.OpenAI` | GPT on Azure AI Foundry |
| `Azure.Identity` | Foundry sign-in: the user's `az login` locally, the app's own identity when hosted |
| `AngleSharp` | Turning HTML from a connected tool or a public web page into plain text, without loading anything it links to |
| `DocumentFormat.OpenXml`, `PdfPig` | Reading the text of uploaded Word and PDF files |
| `Microsoft.Identity.Web` | Hosted mode: sign-in with an organisation account |
| `Microsoft.Bcl.Cryptography` | Comes with `Microsoft.Identity.Web`; named so the version without a known vulnerability is used |
| `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Design`, `dotnet-ef` (local tool) | Hosted mode: per-user storage in SQL, and its migrations |
| `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore`, `Azure.Extensions.AspNetCore.DataProtection.Keys` | Hosted mode: the key ring kept in the database, optionally wrapped with a Key Vault key |
| `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `Shouldly`, `FakeItEasy`, `bunit` | Tests |
| `Microsoft.Extensions.Validation` | Comes with `bunit`; named in the web tests so the version without a known vulnerability is used |
| `Microsoft.AspNetCore.Mvc.Testing` | `tools/Kvasir.DocsDemo` only: runs Kvasir with a made-up Confluence for the pictures in `docs/` |
