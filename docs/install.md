# Install and start Kvasir

This page gets the Kvasir app running on your own computer. It takes about ten minutes the first
time. Kvasir is tried on Windows; macOS and Linux are expected to work the same way, but nobody
has checked them yet.

If you only use Claude Desktop, read [Kvasir for Claude Desktop users](claude-desktop.md) first:
it shows two ways, and one of them needs none of this.

## 1. Install the .NET 11 SDK

Kvasir is a .NET app. You need the .NET 11 SDK (version 11.0.100 or a newer 11.0 version).

- **Windows**: open a terminal (PowerShell) and run

  ```powershell
  winget install Microsoft.DotNet.SDK.11
  ```

  or download the installer from <https://dotnet.microsoft.com/download/dotnet/11.0>.
- **macOS**: download the installer from <https://dotnet.microsoft.com/download/dotnet/11.0>.
- **Linux**: follow <https://learn.microsoft.com/dotnet/core/install/linux> and install
  `dotnet-sdk-11.0`.

Close the terminal, open a new one, and check:

```powershell
dotnet --list-sdks
```

One line must start with `11.0.`. An older SDK, such as 10, is not enough: Kvasir asks for 11
(in `global.json`).

## 2. Get Kvasir

Either clone it:

```powershell
git clone https://github.com/sturlath/kvasir.git
cd kvasir
```

or, without git, open <https://github.com/sturlath/kvasir>, choose **Code**, then
**Download ZIP**, unzip it, and open a terminal in the unzipped folder.

## 3. Choose an AI and sign in once

Kvasir uses an AI you already have. Pick one and sign in to it once on this computer.

| AI | What you need | Sign in |
|---|---|---|
| **Claude Code** | A Claude account on a Pro, Max, Team or Enterprise plan (the free plan doesn't include Claude Code), or an Anthropic Console account | Install it (below), run `claude` once in a terminal, and follow the sign-in in your browser |
| **GitHub Copilot** | A GitHub Copilot seat | `winget install GitHub.Copilot`, then run `copilot` and type `/login` |
| **Azure AI Foundry** | Your organisation's Foundry resource and deployment | `az login` with the Azure CLI |

Installing Claude Code:

- Windows (PowerShell): `irm https://claude.ai/install.ps1 | iex`, or `winget install Anthropic.ClaudeCode`
- macOS and Linux: `curl -fsSL https://claude.ai/install.sh | bash`, or on macOS `brew install --cask claude-code`

Check it with `claude --version`. Anthropic's own page is
<https://code.claude.com/docs/en/setup>.

## 4. Start Kvasir

In the Kvasir folder, run:

```powershell
dotnet run --project src/Kvasir.Web
```

The first start takes a minute while .NET downloads what Kvasir needs. Your browser then opens
Kvasir at <http://localhost:5180>. Keep the terminal open while you use it; press `Ctrl+C` in it
to stop Kvasir.

## 5. First steps

1. The first time, Kvasir asks for the language of its screens, light or dark, your AI, where
   your work is kept and which tools you use. Pick the AI you signed in to and press **Save and
   check**. You can skip any of it and change it later in **Settings**.
2. On **Features**, press **+ New feature**.

The [user guide](user-guide.md) goes on from there, with pictures.

## Where your work is kept

Features are saved in `Documents\Kvasir`, one folder per feature (you can change the folder in
Settings):

- `session.json`: everything, including every answer word for word;
- `brief.md`: confirmed lines only, with their sources;
- `planning-page.md`: the same confirmed lines laid out for the team that plans the work;
- `aha-feature.md` and `concepts_brief.md`: only if you switched them on (see
  [Connect a tool](user-guide.md#12-connect-a-tool-optional));
- `drawings/D1.svg`: one picture for each drawing you accepted.

The `.md` files are rewritten every time the feature is saved. The context your features read is
kept under `%LOCALAPPDATA%\Kvasir\sources`.

To run a second copy on the same computer, for example one to try things in, start it with
`Kvasir__DataFolder` set to a folder of its own. Its settings and context are kept there, and you
choose its features folder in its Settings.

## If something goes wrong

- **"A compatible .NET SDK was not found"**: the .NET 11 SDK is missing. Go back to step 1.
- **Save and check says the AI can't be reached**: sign in to it again in a terminal (`claude`,
  `copilot` or `az login`), then press **Save and check** again.

## For developers

`dotnet run --project src/Kvasir.AppHost` starts the same app through Aspire, with its dashboard.
How to build and test, and how the code is laid out, is in [architecture.md](architecture.md).
Running Kvasir for several people (Hosted mode) is in [hosting.md](hosting.md).
