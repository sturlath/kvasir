# Kvasir

Kvasir helps someone with a feature idea turn it into a brief a development team can plan from.
An AI interviews the requester, finds the gaps, challenges the idea, and writes down only what the
requester confirmed. The brief says how ready it is on a small Definition of Ready (DOR) ladder.

![The interview: Kvasir asks, and suggested lines for the brief appear on the right](docs/images/guide/04-interview.jpg)

- **[Read the user guide](docs/user-guide.md)**: every step, with pictures.
- **[Sharing a brief, step by step](docs/sharing-step-by-step.md)**: a Confluence page from the
  first press to the developers' design, and what someone who opens it sees.
- **[Hand over to developers, step by step](docs/developer-handover.md)**: the brief goes to the
  developers' coding agent, where the [Elephant-Goldfish Model](https://egm.dev) drafts and
  reviews a design, and the design comes back to the requester.
- **[Examples](docs/examples/README.md)**: the files and pages Kvasir writes, from a made-up feature.

Named after Kvasir, the wisest being in Norse myth, who travelled the world asking and answering
questions.

## What you get

- An interview, one question at a time, in any language. Only lines you accept go into the brief.
- Fresh readers who find the gaps, and critics who ask the hard questions a planning meeting would.
- The brief as Markdown files to read, copy or download, or as a Confluence page.
- A hand-over to developers who use EGM ([egm.dev](https://egm.dev)) in their coding agent: they
  start their design from the confirmed brief, and the design comes back to be compared with it.
- Screens in English or Icelandic, light or dark.

Kvasir works on its own. Aha, Azure DevOps, Confluence, GitHub and GitLab are optional: connect one
to pick up a feature from it or send the brief to it.

## What leaves your computer

> [!WARNING]
> **Kvasir sends your work to no one but the AI you choose and the tools you connect yourself.**
>
> - Your features, your answers and the context you add stay on your own computer.
> - The AI provider you choose (Claude Code, GitHub Copilot or your organisation's Azure AI
>   Foundry) receives the interview and the context the feature reads, to write Kvasir's questions
>   and suggestions. Nothing else gets them.
> - A tool is used only if you connect it. Kvasir reads from it with your own access, and writes to
>   it only when you press a button for it, and then only to a page it created itself.
> - Keys and tokens are kept encrypted in your browser, never in a file, a database or a log.
> - A link to a tool you connected is read with your own access to it. Any other link is read as
>   a public web page, without a sign-in or cookies.
> - Kvasir sends nothing to the people who make it: no usage data and no reports.
>
> In [hosted mode](docs/hosting.md), your work is saved to your own account on the server that runs
> Kvasir, and no other user can open it. Kvasir's **Settings** page says the same.

## Start

Choose the way that fits what you already have.

**The Kvasir app** (Windows tried; macOS and Linux expected to work). You need the .NET 11 SDK
and one AI you are signed in to: Claude Code ([set it up on Windows](#claude-code-on-windows)),
GitHub Copilot or Azure AI Foundry.

```powershell
winget install Microsoft.DotNet.SDK.11
git clone https://github.com/sturlath/kvasir.git
cd kvasir
dotnet run --project src/Kvasir.Web
```

Kvasir opens at <http://localhost:5180>. [Install and start Kvasir](docs/install.md) has every step,
for each system and each AI.

**Only Claude Desktop?** Either run the app with your Claude account through Claude Code, or
upload the Kvasir skill to Claude Desktop and use it in a chat, with no install.
[Kvasir for Claude Desktop users](docs/claude-desktop.md) shows both.

**Claude Code or GitHub Copilot in this repository.** Open the repository and run
`/kvasir-interview`, then `/kvasir-challenge`. Sessions are kept in `features/`, and your
reference notes go in `context/notes/` (both stay out of git).

## Claude Code on Windows

Kvasir can use any of the three AIs. If you have a Claude plan, Claude Code is the simplest.

**Why Claude Code**

- It uses the Claude plan you already pay for (Pro, Max, Team or Enterprise). There is no API key
  to create, and nothing for Kvasir to keep: you sign in to Claude Code, not to Kvasir.
- Kvasir runs it locked down. It switches off every tool, MCP server, skill, hook and settings
  file, runs it from an empty folder for one answer at a time, and keeps no session. The AI can
  only send back text.
- The same install runs the Kvasir skills in this repository (`/kvasir-interview`,
  `/kvasir-challenge`), so you can also work without the app.
- You can pick the model in Kvasir's **Settings**, or leave it on Claude Code's default.

**Set it up**

1. Open PowerShell and install it:

   ```powershell
   irm https://claude.ai/install.ps1 | iex
   ```

   or `winget install Anthropic.ClaudeCode`. If the installer asks for Git for Windows, install
   it first with `winget install Git.Git`.
2. Close PowerShell and open a new one, so `claude` is found. Check it with `claude --version`.
3. Run `claude` once and follow the sign-in in your browser. Use your Claude account; the free
   plan doesn't include Claude Code. Type `/exit` when you are signed in.
4. Start Kvasir (or restart it if it was running). In the first-start screen or in **Settings**,
   choose **Claude Code** and press **Save and check**.

If Kvasir says Claude Code isn't installed, it can't find `claude` on the path: open a new
terminal and start Kvasir from there. Anthropic's own setup page is
<https://code.claude.com/docs/en/setup>.

## Read more

| Page | For |
|---|---|
| [User guide](docs/user-guide.md) | Using Kvasir, step by step, with pictures |
| [Sharing a brief, step by step](docs/sharing-step-by-step.md) | A Confluence page and a Kvasir file, from both sides, with pictures |
| [Hand over to developers, step by step](docs/developer-handover.md) | The brief to the developers' EGM, and their design back, with pictures |
| [Examples](docs/examples/README.md) | `brief.md`, the planning page, a Kvasir file and Confluence pages from a made-up feature |
| [Install and start Kvasir](docs/install.md) | .NET, getting the code, choosing an AI, where your work is kept |
| [Kvasir for Claude Desktop users](docs/claude-desktop.md) | The app with a Claude account, or the skill in Claude Desktop |
| [How Kvasir is built](docs/architecture.md) | Changing Kvasir or adding a tool; building and testing |
| [Hosted mode](docs/hosting.md) | Running Kvasir for several people, with sign-in |
| [Icelandic word list](docs/translation-is.md) | Writing and checking the Icelandic texts |
| [`AGENTS.md`](AGENTS.md) | The rules for anyone, or any AI agent, changing the code |

## Status

- The app's five steps work end to end and are checked live with Claude Code, GitHub Copilot and
  GPT on Azure AI Foundry. Claude on Foundry has never made a live call.
- The tool connections are unit-tested, but none has been run against the real Aha, Azure
  DevOps, Confluence, GitHub or GitLab yet.
- Hosted mode runs on a developer machine with a fake sign-in; it has never been deployed.
- The Claude Desktop skill is built and checked for its layout; uploading it is still to be tried.

## Rules that matter

Kvasir is a scribe, not an author: the brief holds only what the requester said or confirmed,
each line traced to its source. Kvasir ships with no knowledge of anyone's product, and sends
nothing to a tool unless you press the button for it. The full list is in
[`AGENTS.md`](AGENTS.md).

## Author

Kvasir is made by Sturla Þorvaldsson ([github.com/sturlath](https://github.com/sturlath)). Issues and
ideas are welcome at <https://github.com/sturlath/kvasir/issues>.

## Credits

The alternatives topic in the interview, the Plain words reader, the Inventor critic and the EGM
concept brief take ideas from the [Elephant-Goldfish Model](https://egm.dev) (Apache 2.0). Kvasir's
prompts are in its own words; no EGM text is copied.

## Licence

MIT, see [`LICENSE`](LICENSE). You may use, change, fork and share Kvasir, also in your own
products, as long as the copyright notice and the licence text stay with every copy.

If you build on Kvasir, please say so where people can see it, with a link back to
<https://github.com/sturlath/kvasir>. That is a request, not a condition of the licence.
