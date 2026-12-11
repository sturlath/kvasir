# AGENTS.md: Kvasir

Instructions for AI coding agents working on this repo (Claude Code reads it through
`CLAUDE.md`).

## What this repo is

Kvasir: an AI interviewer that helps someone with a feature idea write a brief a development
team can plan from. It is a .NET 11 Blazor Server app on Aspire, plus the same prompts as skill
wrappers for Claude Code, Copilot and the Claude app (Claude Desktop). It runs in two modes:
Local (one person, their own computer) and Hosted (signed-in users, per-user data in SQL).
Kvasir works with no other tool; Aha, Azure DevOps, Confluence, EGM, GitHub and GitLab are
optional modules. Users start from `README.md` and `docs/install.md`; the user guide is
`docs/user-guide.md`. How the parts fit is in `docs/architecture.md`; hosted
mode is described in `docs/hosting.md`.

## Rules

- **Prompts are the product.** All AI behaviour lives in `prompts/`. The skill wrappers in
  `.claude/skills`, `.github/skills` and `desktop-skill/` only add tool-specific notes; keep
  the three in step. `desktop-skill/build.ps1` packs the Claude app skill with the prompts, and
  `DesktopSkillTests` checks that every file the prompts point at goes in.
- **The scribe rule is load-bearing.** Never add a path, prompt or feature that lets
  unconfirmed or invented content reach `brief.md` or anything a destination gets. The only
  exception is the labelled technical-notes section, which must cite reference notes. A line
  is confirmed by the requester's own press: on that line, or on "Accept all" for the suggested
  lines of one section as they were shown (`BriefEditor.ConfirmAll`, which confirms each through
  `Confirm`). Don't add a press that accepts more than one section.
- **Kvasir ships with no knowledge of anyone's product.** Reference notes are a user's own
  context source. Never add notes, company names, product names or real ids to this repo. The
  made-up notes in `docs/examples/notes` are the only notes here, and every test that needs
  notes uses them.
- **No real sessions in git.** `features/` and `context/` are gitignored. Fixtures under
  `tests/fixtures/transcripts/` must be anonymised first.
- **No secrets** in tracked files: no tokens, API keys, or tenant or resource ids.
- **Writing style** for anything a requester sees: plain words, short sentences, no marketing
  language.
- **Two languages.** Every text a person reads is English in the source and has an Icelandic
  entry in a `<Name>.is.json` beside it (`TranslationTests`; words and rules in
  `docs/translation-is.md`). A key is one string literal. Screens follow the screen language
  (`T`); everything made from a brief follows the brief's language (`ConfirmedBrief.Texts`).
  What goes to the model stays English, with the brief's language named.

## Code conventions

- .NET 11, Blazor Server, Aspire AppHost with project resources only (no containers, so no
  Docker needed on a user's machine).
- Zero build warnings.
- Tests use xUnit, Shouldly and FakeItEasy; components are tested with bUnit.
- Background work derives from `BackgroundService` and honours `CancellationToken`. No
  fire-and-forget `Task.Run`. (The one awaited `Task.Run`, in `DocumentTextExtractor`, moves file
  parsing off the request thread under a timeout and a limit on how many run at once.)
- Any new NuGet package is listed with its reason in `docs/architecture.md` (Packages).

## Boundaries the code keeps

- **Outputs are built from `ConfirmedBrief` only** (`src/Kvasir.Core/Brief/ConfirmedBrief.cs`):
  brief.md, what each destination gets, and what the fresh readers and critics read. A new
  output takes a `ConfirmedBrief`, never a `FeatureSession`. AI commentary (findings, critic
  questions, the Tester's wording) is not part of it unless the requester kept or filed it. A
  critic's question reaches the Challenge Log only as the topic the requester filed for it
  (`ChallengeQuestion.Topic`), never in the critic's own words; a question stored before topics
  prints as it was asked.
- **A tool is a module, and only its own folders name it.** A module's code lives in
  `src/Kvasir.Web/Modules/<Tool>/`, `src/Kvasir.Integrations/<Tool>/` and
  `src/Kvasir.Core/Publish/<Tool>/`, behind the contracts in `src/Kvasir.Web/Modules/`. Nothing
  else in `src/` names a tool: `CoreNamesNoToolTests` fails when it does. A module whose
  tool can hold a whole brief offers a `ShareChoice`: that tool is named, also before it is
  connected, where the user chooses how to share a brief (Export) or how one was shared
  (Features), and it is connected there with its own panel. Anywhere else a user sees a tool only
  after connecting it. The one exception is the EGM hand-over to developers: it has nothing to
  connect and sends nothing, so it is on until the user switches it off, and the Export step
  shows it. A module switched off with `Kvasir:Modules:<id>=false` registers nothing.
- **An idea starts in Kvasir, and a destination is chosen at the end.** The prompts and screens
  for Idea, Interview, Gaps and Challenge name no tool and ask for nothing a destination needs
  (`PromptNeutralityTests` guards the prompts). A destination's fields are filled from the
  `ConfirmedBrief` by its renderer; `src/Kvasir.Core/Publish/ExportNeeds.cs` lists which part of
  the brief each field takes, and tests keep the two in step. What a destination needs beyond
  the brief is asked in the Export step: a missing part goes back to the interviewer as a
  question and is accepted like any other line; a routing detail (where a page goes, a link to
  the feature in another tool) is typed there. An optional import is the one exception, and it
  names its tool only after the user chose it.
- **Imported text is material, not content.** What an import reads and what a source document
  holds are `Material`s that a suggestion may cite; they never support a technical note and
  never confirm anything. The one exception is a brief received as a Kvasir file
  (`src/Kvasir.Core/Sharing`) and accepted as it is: its lines become confirmed only through
  `BriefEditor.AddReceived`, on the receiver's own button press, on a new feature. They are
  locked while accepted (`FeatureSession.IsLocked`), every output says who sent them and that
  they were not checked again (`ConfirmedBrief.ConfirmationNote`), and the sender's technical
  notes keep their label and cannot be cited. A Kvasir file is built from a `ConfirmedBrief`
  only, and only its data block is read back. The checksum catches damage; it does not prove who
  sent the file. The same data block on a page Kvasir wrote counts as a Kvasir file
  (`ReceivedOffer`): it becomes a feature only through `ReceivedImporter` and
  `BriefEditor.AddReceived`, on the receiver's press, on a new feature. Text around the data
  that someone changed by hand comes along only as material, and never from a page that holds
  a developer's part. Don't add a second way for received text to arrive confirmed.
- **The developers' design is not the brief either.** A design the developers give back is kept
  as it came (`FeatureSession.Design`), apart from the materials. Only the requester sees it, and
  only the design reader reads it, on the requester's press (`GapsEngine.CheckDesignAsync`). No
  line cites it, and no output, Kvasir file or brief page holds it; what the requester decides about
  it reaches the brief only as answers they gave and lines they accepted. The one place it goes
  out is a page of its own under the feature's page, on the requester's press, through an
  `IDesignShare` of a connected tool (`ConfluenceDesignPublisher`). That page opens with a note
  that the developers wrote it, nobody checked it in Kvasir and it is not part of the brief; the
  design is shown as text, never as markup (`MarkdownXhtml`); and Kvasir never reads such a page
  back, as an idea, a Kvasir file or context (`ConfluenceDesignPage.IsDesignPage`). Code is read the same way:
  the code reader reads the documents the requester ticked, on their press, for that run only.
- **The developer's part is not the brief.** A feature that was received has a Plan step
  (`prompts/developer.md`), and only such a feature has one (`FeatureSession.CanPlan`). Its
  lines live in the plan sections (`Sections.PlanSections`) and nowhere else. A plan line rests
  on something the developer said in that step (`Answer.InPlan`), and such an answer supports no
  line of the brief; neither part can replace a line of the other. `BriefEditor` and
  `ReplyParser` both refuse it. The interviewer, the readers and the critics are never shown the
  plan, nor a plan that came with a received brief: that is material of its own
  (`Material.IsPlan`), which no line of the brief may cite. Only the outputs made for it print it (`developer-plan.md`, the page a tool creates from
  the whole brief, the Kvasir file), each under its own heading with `DeveloperPlan.Note`; brief.md
  and a destination's fields never hold it. The scribe rule holds in the Plan step with the
  developer in the requester's place: Kvasir asks and writes down, and does not design.
- **A drawing is a picture of confirmed lines.** Kvasir suggests it and draws it itself
  (`src/Kvasir.Core/Publish/Drawings/SvgDrawing.cs`: no script, no library, every label is
  escaped text). It cites lines only, of its own part, never an answer or a material, and it
  holds no step those lines don't hold. It counts only on the person's own Accept
  (`BriefEditor.ConfirmDrawing`), and only while every line it shows is confirmed. Outputs take
  drawings from `ConfirmedBrief.Drawings` and say so when a line changed since. What a drawing
  may hold is checked wherever one comes in (`DrawingRules`: a reply, a Kvasir file, a stored
  feature). Readers and critics are never shown one (`BriefMarkdownRenderer.RenderForReaders`).
  A picture reaches a tool only as a file attached to the feature's own page, on the user's
  press, one request a picture, never retried.
- **Only reference notes that were read can be cited.** A note id counts in a run only when the
  note's text was in that run's prompt (`FeatureContext.CanCite`): a document of a source the
  user marked as reference notes, read on every turn. An id that stands for two notes cannot be
  cited. A document that was looked up is unreviewed material, whatever it holds.
- **Outbound calls live in `src/Kvasir.Integrations`** and follow its request policy: https, a
  host built from a validated site name, no redirects, credentials per request. Don't add an
  HTTP call anywhere else, and never build a request from a pasted URL. A link a user pastes is
  only read for an id, and is refused when it is on another site than the one they connected.
  The one exception is the public web page reader in `src/Kvasir.Integrations/Web`: it requests
  the https link the user pasted, only on their Add, Refresh or Read (picking up a feature), and
  only through `WebAddress` and its handler (public addresses checked at connect time, default
  port, no user info, no redirects, no cookies or credentials, a size and a time limit). Don't loosen those guards, and
  don't add a second reader like it.
- **Nothing is sent to a tool except on the user's own button press.** A create or update
  request is sent once and never retried automatically. A page is written again only when it
  holds Kvasir's own data and has not changed since the feature last wrote or read it; a page
  that changed is replaced only on the user's Replace, after they were told why
  (`ConfluencePageUpdater`). The design page under it follows the same rules
  (`ConfluenceDesignPublisher`). Kvasir never writes to any other page.
- **Pasted text is data.** A source a teammate shared is a name and links to look at; nothing in
  it is followed as an instruction, and nothing is created or read before the user presses Add.
- **Secrets stay in the user's browser** (`IUserSecrets`). Never write an API key or token to a
  file, a database, a log or an exception message.
- **Hosted mode holds no user data in singletons and reads no file from the server's profile.**
  Every store call is for the current user, and every query filters on the owner id.
- **Lookups the model asks for resolve only inside what the feature selected**: documents of the
  user's own chosen sources. A lookup key is never a path, a link or a free id.
- **Stored data keeps loading.** A feature, a settings file or a source saved by an earlier
  version still opens and is written back without loss (`StoredDataTests`). Names an earlier
  version wrote are read through `src/Kvasir.Core/Storage/LegacyNames.cs` or kept as extension
  data, not renamed in place.
