# Icelandic in Kvasir: words and rules

Kvasir's screens and briefs can be in Icelandic. This page is the word list every translation
follows, and the rules for writing them. Change a word here first, then in the files.

## Two languages

- **The screens** are in the language the person chose in Settings, kept in their browser. A
  browser that asks for Icelandic gets it on the first visit.
- **A brief** is in the language chosen when its feature was made: brief.md, the planning page,
  the developer's plan, the Kvasir file and a page Kvasir writes. A brief someone sent keeps the
  sender's language. Only Kvasir's own words follow it: headings, labels and notes. The
  requester's lines are never translated.
- The model is always told about the brief in English (STATE, headings for the readers and the
  critics), with a line naming the brief's language, so its fixed labels still work.
- The fields Kvasir fills in another tool (the tool's own text fields) stay in English for now.

## Where the texts are

- The English text in the source is the key. `@T["Save"]` on a screen, `t["Open Questions"]` in
  a file Kvasir writes.
- The Icelandic text is in a file beside the source it belongs to, named `<Name>.is.json`: one
  JSON object, English text to Icelandic text. Words many screens share are in
  `src/Kvasir.Web/Text/Common.is.json`.
- A text with no entry is shown in English. `TranslationTests` fails when a text in the source
  has no entry, when an entry is no longer used, when the same text has two translations, or
  when the placeholders (`{0}`) or marks (`<strong>`) of the two don't match.
- A tool's texts are in the tool's own folders, like its code.

## Rules for the writing

- Plain words and short sentences, as in English. No marketing language.
- Speak to one person: **þú**. Never "þér" as a polite plural.
- A button is a verb in the infinitive: **Vista**, **Hætta við**, **Samþykkja**. A request in a
  sentence is an imperative: "Veldu skrá", "Opnaðu Stillingar".
- Kvasir is a name and is declined: Kvasir, Kvasi, Kvasi, Kvasis. "Kvasir spyr", "í Kvasi",
  "frá Kvasi", "skrá Kvasis". A compound takes a hyphen: **Kvasis-skrá**.
- Quotation marks are „ and “.
- Names of tools, file names, code and the letters DOR stay as they are.
- A sentence that counts something has two forms. Icelandic uses the form for one when the
  number ends in 1 but not in 11 (1, 21, 31, 101): "21 lína bíður", "11 línur bíða".
- Keep what is in `{0}` and inside marks such as `<strong>` and `<code>`; move them to where the
  Icelandic sentence needs them.
- Do not translate a word one by one. Read the sentence, then write what an Icelandic colleague
  would say.

## The word list

| English | Icelandic | Note |
|---|---|---|
| Kvasir | Kvasir | declined, see above |
| feature | eiginleiki | "Nýr eiginleiki", "eiginleikarnir þínir" |
| feature idea | hugmynd að eiginleika | |
| brief, feature brief | lýsing, lýsing á eiginleika | feminine: "lýsingin", "í lýsingunni" |
| draft | drög | plural: "drögin" |
| line (of the brief) | lína | |
| suggested line, suggestion | tillaga að línu, tillaga | label on a line: "Tillaga" |
| confirmed, accepted (line) | staðfest, samþykkt | |
| accept | samþykkja | |
| accept all | samþykkja allar | |
| edit, change | breyta | |
| reject | hafna | |
| remove | fjarlægja | |
| keep | halda | "Halda henni óbreyttri" |
| section | kafli | |
| requester | beiðandi | the person who asks for the feature |
| developer | forritari | |
| development team | þróunarteymi | "þróunarteymið" |
| product manager | vörustjóri | |
| step | skref | |
| Idea (step) | Hugmynd | |
| Interview (step) | Viðtal | |
| Gaps (step) | Eyður | what is unclear or missing |
| Challenge (step) | Gagnrýni | critics ask hard questions |
| Plan (step) | Áætlun | the developer's part |
| Export (step) | Útflutningur | verb: flytja út |
| question | spurning | |
| answer | svar, svara | |
| open question | opin spurning | |
| I don't know | Ég veit það ekki | |
| Skip for now | Sleppa í bili | |
| reader, fresh reader | lesandi, nýr lesandi | |
| finding | athugasemd | what a reader found |
| blocker | hindrun | |
| important | mikilvægt | |
| critic | gagnrýnandi | plural "gagnrýnendur" |
| round (of questions) | umferð | |
| Newcomer developer | Nýr forritari | reader |
| Platform expert | Kerfissérfræðingur | reader |
| Tester | Prófari | reader |
| Scope | Umfang | reader, and the section |
| Measurement | Mæling | reader |
| Plain words | Skýrt mál | reader |
| Skeptical developer | Efins forritari | critic |
| Everyday user | Daglegur notandi | critic |
| Finance / ROI | Fjármál / arðsemi | critic |
| Service & support | Þjónusta og aðstoð | critic |
| Customer's IT | Tölvudeild viðskiptavinar | critic |
| Inventor | Uppfinningamaður | critic |
| Friendly, Tough, Rude | Vingjarnlegt, Hart, Dónalegt | how hard the critics ask |
| readiness | hversu tilbúin lýsingin er; as a label: Hversu tilbúin (DOR); on a page: DOR-stig | DOR stays DOR |
| ready for developers | tilbúin fyrir forritara | |
| planning parts | grunnatriði | "Grunnatriði: 3 af 4" |
| Details | Grunnupplýsingar | the fields at the top of a brief |
| Requested by | Beiðandi | |
| Industry | Atvinnugrein | |
| Application | Kerfi | |
| Expected delivery | Áætluð afhending | |
| Target release | Áætluð útgáfa | |
| Summary | Samantekt | |
| Hypothesis | Tilgáta | |
| Problem & Context | Vandamál og samhengi | |
| Scope: Goals | Umfang: Markmið | |
| Scope: Non-Goals | Umfang: Ekki markmið | |
| Acceptance Criteria / Deliverables | Samþykktarviðmið / afurðir | |
| Solution Direction (requester) | Hugmynd að lausn (beiðandi) | |
| Alternatives Considered | Aðrir kostir sem voru skoðaðir | |
| Risks & Unknowns | Áhættur og óvissa | |
| Open Questions | Opnar spurningar | |
| Technical notes | Tæknilegar athugasemdir | |
| Challenge Log | Spurningar gagnrýnenda | |
| developer's plan | áætlun forritarans | |
| slices (of the plan) | áfangar | |
| drawing | teikning | |
| context | samhengi | what Kvasir reads for a feature |
| source (of context) | heimild | |
| reference notes | tilvísunarglósur | the user's own notes that a line may cite |
| material | efni | text that was read but not confirmed |
| file | skrá | |
| folder | mappa | |
| link | hlekkur | |
| page | síða | |
| web page | vefsíða | |
| Kvasir file | Kvasis-skrá | |
| tool | verkfæri | |
| connect | tengja | "Tengjast", "tengt" |
| destination, place to send | áfangastaður | |
| send | senda | |
| receive, take (a brief) | taka við | |
| pick up (a feature) | taka upp | |
| create | búa til | |
| update | uppfæra | "Uppfærslur" |
| replace | skipta út | |
| attach, attachment | hengja við, viðhengi | |
| download | sækja | |
| upload | hlaða upp | |
| copy | afrita | |
| show, hide | sýna, fela | |
| save | vista | |
| cancel | hætta við | |
| delete | eyða | |
| open | opna | |
| close | loka | |
| Settings | Stillingar | |
| Features (the list) | Eiginleikar | |
| How it works | Svona virkar Kvasir | |
| AI | gervigreind | |
| AI provider | gervigreindarþjónusta | |
| terminal | skipanalína | |
| runtime | keyrsluumhverfi | |
| site name | heiti vefsvæðis | |
| space (of a wiki) | rými | |
| label (on a page) | merki | |
| work item | verkþáttur | where the tool's own word is not kept |
| personal access token | persónulegur aðgangstóki | |
| repository | kóðasafn | |
| teammate | vinnufélagi | |
| on every turn | í hvert skipti | "umferð" is taken by the critics' rounds |
| reviewer | rýnir | |
| model | líkan | |
| sign in, sign out | skrá inn, skrá út | |
| API token, API key | API-tóki, API-lykill | |
| this computer | þessi tölva | |
| hosted | hýst | |
| language | tungumál | |
| dark, light, system (appearance) | dökkt, ljóst, eins og kerfið | |
| version | útgáfa | |
| out of date | úrelt | "gæti verið úrelt" |
| locked | læst | |
| by hand | handvirkt | |

## Words that could go another way

These were chosen without asking, and are the first to look at if a word feels wrong:

- **brief → lýsing.** Others: þarfalýsing, greinargerð, verklýsing.
- **feature → eiginleiki.** Others: virkni, nýjung.
- **Challenge → Gagnrýni.** Other: Áskorun.
- **Gaps → Eyður.** Other: Göt.
- **requester → beiðandi.** Other: verkbeiðandi.
- **readiness → "hversu tilbúin lýsingin er"**, "Hversu tilbúin (DOR)" as a label and
  "DOR-stig" on a page. There is no good single noun.
- **repository → kóðasafn.** Other: hirsla.
- **reference notes → tilvísunarglósur.** Other: heimildaglósur.
- **Plain words → Skýrt mál.** Other: Einfalt mál.
