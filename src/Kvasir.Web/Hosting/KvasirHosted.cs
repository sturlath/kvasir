using Azure.Core;
using Azure.Identity;
using Kvasir.AI.Models;
using Kvasir.AI.Providers;
using Kvasir.Core.Context;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Kvasir.Data;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Identity.Web;

namespace Kvasir.Web.Hosting;

/// <summary>What the pages need to know about how this copy of Kvasir runs.</summary>
public sealed record KvasirRuntime(KvasirMode Mode)
{
    public bool IsHosted => Mode == KvasirMode.Hosted;
}

/// <summary>
/// Hosted mode: every request needs a signed-in user, each user's data is kept under their own id
/// in SQL, and the AI is the one Foundry deployment from configuration, called with the app's own
/// identity. Nothing here reads a settings file or a folder from the server's profile.
/// </summary>
/// <remarks>
/// Configuration (environment variables use <c>__</c> for <c>:</c>):
/// <list type="bullet">
/// <item><c>ConnectionStrings:kvasir</c>: the SQL database.</item>
/// <item><c>AzureAd:Instance</c>, <c>AzureAd:TenantId</c>, <c>AzureAd:ClientId</c>: the app registration people sign in to.</item>
/// <item><c>Kvasir:Auth:Flow</c>: <c>IdToken</c> (default; needs no client credential) or <c>Code</c> (needs <c>AzureAd:ClientCredentials</c>, e.g. the pod's workload identity).</item>
/// <item><c>Kvasir:Auth:Mode</c>: <c>Entra</c> (default) or <c>Dev</c>, a fake sign-in that only starts in the Development environment.</item>
/// <item><c>Kvasir:Foundry:Resource</c>, <c>Kvasir:Foundry:Deployment</c>, <c>Kvasir:Foundry:Family</c> (<c>Gpt</c> or <c>Claude</c>).</item>
/// <item><c>Kvasir:Ai:MaxConcurrent</c> (default 8) and <c>Kvasir:Ai:MaxPerUser</c> (default 3).</item>
/// <item><c>Kvasir:DataProtection:KeyVaultKeyUri</c>: optional; wraps the key ring with that Key Vault key.</item>
/// </list>
/// </remarks>
public static class KvasirHosted
{
    public const string ConnectionName = "kvasir";

    public static WebApplicationBuilder AddKvasirHosted(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var configuration = builder.Configuration;
        var services = builder.Services;

        var connection = configuration.GetConnectionString(ConnectionName);
        if (string.IsNullOrWhiteSpace(connection))
        {
            throw new InvalidOperationException($"Hosted mode needs the connection string 'ConnectionStrings:{ConnectionName}'.");
        }

        services.AddDbContextFactory<KvasirDbContext>(options => options.UseSqlServer(connection));

        // One credential for the app: its workload identity in the cluster, the developer's sign-in on a dev machine.
        TokenCredential credential = new DefaultAzureCredential();
        services.AddSingleton(credential);

        AddSignIn(builder);

        services.AddScoped<IUserContext, HostedUserContext>();
        services.AddScoped<IFeatureStore, SqlFeatureStore>();
        services.AddScoped<IUserSettingsStore, SqlUserSettingsStore>();
        services.AddScoped<IContextSourceStore, SqlContextSourceStore>();

        var family = Enum.TryParse<FoundryModelFamily>(configuration["Kvasir:Foundry:Family"], ignoreCase: true, out var parsed) ? parsed : FoundryModelFamily.Gpt;
        services.AddSingleton(new FoundryConfiguration(configuration["Kvasir:Foundry:Resource"], configuration["Kvasir:Foundry:Deployment"], family));
        services.AddSingleton(new AiLimiter(
            configuration.GetValue("Kvasir:Ai:MaxConcurrent", 8),
            configuration.GetValue("Kvasir:Ai:MaxPerUser", 3)));
        services.AddScoped<IModelProviderFactory, ConfiguredProviderFactory>();

        // The key ring protects the sign-in cookie and the secrets kept in users' browsers. It lives
        // in the database so it survives a restart and is shared by every copy of the app. Old keys
        // are kept, so what was encrypted before a rotation can still be read.
        var dataProtection = services.AddDataProtection()
            .SetApplicationName("Kvasir")
            .PersistKeysToDbContext<KvasirDbContext>();
        if (Uri.TryCreate(configuration["Kvasir:DataProtection:KeyVaultKeyUri"], UriKind.Absolute, out var keyUri))
        {
            dataProtection.ProtectKeysWithAzureKeyVault(keyUri, credential);
        }

        // Behind the cluster's gateway the app sees http; these headers tell it the user came in over
        // https, which the sign-in redirect needs. Same settings as the other services in the cluster.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        return builder;
    }

    private static void AddSignIn(WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        var services = builder.Services;

        if (IsDevSignIn(configuration))
        {
            if (!builder.Environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "'Kvasir:Auth:Mode' is Dev, a fake sign-in for testing. It only runs in the Development environment.");
            }

            services.AddAuthentication(DevSignIn.Scheme)
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DevSignInHandler>(DevSignIn.Scheme, null);
        }
        else
        {
            var webApp = services.AddAuthentication(OpenIdConnectDefaults.AuthenticationScheme)
                .AddMicrosoftIdentityWebApp(configuration.GetSection("AzureAd"));
            if (string.Equals(configuration["Kvasir:Auth:Flow"], "Code", StringComparison.OrdinalIgnoreCase))
            {
                // Authorization-code flow, for tenants that don't allow ID tokens straight from the sign-in page.
                // The client credential comes from AzureAd:ClientCredentials (for example the pod's workload identity).
                webApp.EnableTokenAcquisitionToCallDownstreamApi().AddInMemoryTokenCaches();
            }
        }

        // Nothing is reachable without signing in, except what is explicitly marked anonymous (health checks).
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddCascadingAuthenticationState();
    }

    public static async Task UseKvasirHostedAsync(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseForwardedHeaders();

        var contexts = app.Services.GetRequiredService<IDbContextFactory<KvasirDbContext>>();
        var db = await contexts.CreateDbContextAsync().ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            await db.Database.MigrateAsync().ConfigureAwait(false);
        }

        app.UseAuthentication();
        app.UseAuthorization();

        if (IsDevSignIn(app.Configuration))
        {
            app.MapDevSignIn();
        }
    }

    private static bool IsDevSignIn(IConfiguration configuration) =>
        string.Equals(configuration["Kvasir:Auth:Mode"], "Dev", StringComparison.OrdinalIgnoreCase);
}
