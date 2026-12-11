# Kvasir for Claude Desktop users

If Claude Desktop (or claude.ai) is the only AI tool you use, there are two ways to use Kvasir.

| | The Kvasir app | The Kvasir skill in Claude Desktop |
|---|---|---|
| What you install | .NET and Claude Code | Nothing; you upload one zip file |
| Your Claude plan | Pro, Max, Team or Enterprise | Any plan that has skills, including Free |
| Your features | Kept in a folder; pick up where you left off | Downloaded as files; upload them to carry on |
| Fresh readers and critics | Separate readers that only see the brief | Run in the same chat, so less independent |
| Also | Drawings, Icelandic screens, passing a brief on as a Kvasir file, picking up a feature from a tool | Not available |

Both ask the same questions from the same prompt files, and both write down only what you
confirmed.

## Option 1: the Kvasir app, with your Claude account

Claude Desktop and Claude Code use the same Claude account. Kvasir talks to Claude through
Claude Code, so:

1. Install the .NET 11 SDK and get Kvasir: steps 1 and 2 of [Install and start Kvasir](install.md).
2. Install Claude Code, run `claude` once in a terminal, and sign in with the account you use in
   Claude Desktop: step 3 of the same page.
3. Start Kvasir (`dotnet run --project src/Kvasir.Web`). When it asks which AI should ask the
   questions, choose **Claude Code** and press **Save and check**.

Then follow the [user guide](user-guide.md).

## Option 2: the Kvasir skill in Claude Desktop

### Get the skill file

The skill is one zip file, `kvasir-skill.zip`. If someone gave it to you, skip to the next part.
To make it yourself from a copy of Kvasir (step 2 of [Install](install.md)), open PowerShell in
the Kvasir folder and run:

```powershell
powershell -ExecutionPolicy Bypass -File desktop-skill/build.ps1
```

It writes `artifacts/kvasir-skill.zip`. It needs no .NET.

### Add it to Claude

1. Turn on code execution: in Claude, open **Settings**, then **Capabilities**, and switch on
   **Code execution and file creation** (newer versions call it **Create and edit files**). On a
   Team or Enterprise plan your administrator may have to allow skills first.
2. Upload the skill: open **Customize**, then **Skills**, press **+** and choose **Upload a
   skill**. In newer versions it is **Plugins** in the sidebar, then **Add** and **Upload
   plugin**. Choose `kvasir-skill.zip`.

The menus in Claude change from time to time. Anthropic's article
[Using Skills in Claude](https://support.claude.com/en/articles/12512180-using-skills-in-claude)
has the current steps.

### Use it

- Start a new chat and write: "Let's write a feature brief with Kvasir." Kvasir asks for a
  working title and starts the interview.
- Reference notes (your own checked notes about how things work today, see
  [the format](examples/notes/README.md)) can be uploaded to the chat, or kept as files in a
  Claude Project. Tell Kvasir they are your reference notes.
- At the end of each stage, and whenever you stop, Kvasir gives you `session.md` and `brief.md`
  to download. Keep them.
- To carry on later, start a new chat, upload both files and write: "Carry on with this Kvasir
  feature."
- After the interview Kvasir offers the challenge and the export in the same chat. The export
  gives you `brief.md` and `planning-page.md` to download.
