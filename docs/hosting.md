# Hosted mode

Kvasir normally runs on one person's computer. Hosted mode runs it as a shared service: users
sign in, each user's features and sources are kept apart in a SQL database, and one AI is
configured for everyone.

**Status: built and tested on a developer machine, never deployed.** Treat this page as a
starting point, not as a tested guide. What has not been verified is listed at the end.

This repo holds no deployment manifests and no pipeline. How you run the container is yours to
decide.

## What changes in hosted mode

- Users sign in with an organisation account (Microsoft Entra ID).
- Features, context sources and settings are stored per user in SQL Server. Every query filters
  on the owner.
- The AI is one Azure AI Foundry deployment, set in configuration. Users do not choose it.
- A user's keys and tokens for connected tools still stay in their own browser, encrypted. The
  server never stores them.
- The app reads no file from the server's own profile.

## Try it on your own computer

You need the .NET 11 SDK, SQL Server LocalDB, `az login`, and a Foundry deployment you may use.

```powershell
cd src/Kvasir.AppHost
dotnet user-secrets set Kvasir:Foundry:Resource <your Foundry resource name>
dotnet user-secrets set Kvasir:Foundry:Deployment <your deployment name>
dotnet run --launch-profile hosted
```

Kvasir is then at <http://localhost:5190>, with a fake sign-in that offers two test users. Set
`Kvasir:Sql` to use another database than LocalDB. The fake sign-in only starts in the
Development environment.

## Configuration

Set these as environment variables (`__` stands for `:`).

| Setting | Meaning |
|---|---|
| `Kvasir__Mode` | `Hosted`. Without it Kvasir runs in Local mode |
| `ConnectionStrings__kvasir` | The SQL Server database. Kvasir creates and upgrades its own tables at start |
| `AzureAd__Instance`, `AzureAd__TenantId`, `AzureAd__ClientId`, `AzureAd__CallbackPath` | The app registration users sign in through |
| `Kvasir__Auth__Flow` | `IdToken` (default; needs no client credential) or `Code` (needs `AzureAd:ClientCredentials`) |
| `Kvasir__Auth__Mode` | `Entra` (default) or `Dev`, the fake sign-in. `Dev` is refused outside the Development environment |
| `Kvasir__Foundry__Resource`, `Kvasir__Foundry__Deployment` | The Foundry resource and deployment every user's turns go to |
| `Kvasir__Foundry__Family` | `Gpt` (default) or `Claude` |
| `Kvasir__Ai__MaxConcurrent` | How many AI calls run at once, for all users. Default 8 |
| `Kvasir__Ai__MaxPerUser` | How many AI calls one user may have running. Default 3 |
| `Kvasir__DataProtection__KeyVaultKeyUri` | Optional. Wraps the key ring with that Key Vault key |
| `Kvasir__Modules__<id>` | `false` leaves a tool module out, for example `Kvasir__Modules__aha=false` |
| `Kvasir__Context__WebPages` | `false` stops Kvasir reading public web pages users link to. On by default. The server then makes https requests to addresses users paste; it refuses its own machine and private networks, but if the host can reach anything else that should stay unreachable, switch it off or limit the host's outbound traffic |

Keep ids and connection strings out of tracked files.

## The container image

```powershell
docker build -f src/Kvasir.Web/Dockerfile -t kvasir .
```

The image holds the app, `prompts/` and `templates/`. It holds nothing from `context/`:
reference notes are each user's own and are added from their features.

## What the platform around it must do

- **Keep connections open.** Kvasir is a Blazor Server app. The browser holds one long-lived
  connection to the server, so the proxy in front must allow web sockets and long requests.
- **Send a user back to the same instance.** With more than one instance, use cookie affinity.
  Start with one instance: the stores save optimistically, and running several has not been
  tried.
- **Pass on the original address and scheme.** The app trusts `X-Forwarded-For` and
  `X-Forwarded-Proto`, so run it only behind a proxy you control.
- **Give the app an identity** that may read and write the database and call the Foundry
  deployment.

## Keys

The key ring that protects sign-in cookies and the users' browser-held secrets is stored in the
database and rotates every 90 days. You can wrap it with a Key Vault key. If the key ring is
lost, users are signed out and enter their tool keys again; no feature is lost.

## Things to know before you offer it to others

- Up to 120,000 characters of a feature's reference notes go to the AI on every turn. Check
  what that costs with your deployment.
- Anyone who can sign in can mark one of their own sources as reference notes. Kvasir trusts
  what a user marks.
- A tool is called with the key of the user who connected it, and only when that user presses a
  button.
- A signed-in user's browser may send up to 512 KB in one message, not the usual 32 KB, so that
  a brief someone sent can be pasted in (`Program.cs`). A file they pick is read in memory and
  never written to the server. A proxy in front of Kvasir must let a message of that size
  through.
- The name on a brief someone sent is typed by the sender. Kvasir does not tie it to the account
  that made the file.

## Not verified

- Sign-in with Entra ID from end to end. Only the fake sign-in has been run.
- Web sockets through a gateway or ingress.
- The app's own identity signing in to SQL and to Foundry.
- More than one instance.
- Claude on Foundry has never made a live call. GPT on Foundry has been spot-checked only.
