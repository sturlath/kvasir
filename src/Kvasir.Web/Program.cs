using Kvasir.Web.Components;
using Kvasir.Web.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// A brief someone sent can be pasted into the board as text, which is more than the 32 KB a browser
// may send in one message by default. The limit is the largest Kvasir file there is.
builder.Services.AddRazorComponents().AddInteractiveServerComponents()
    .AddHubOptions(options => options.MaximumReceiveMessageSize = Kvasir.Core.Sharing.KvasirFile.MaxBytes);

var mode = KvasirServices.ReadMode(builder.Configuration);
builder.Services.AddSingleton(new KvasirRuntime(mode));
builder.Services.AddKvasirCore(builder.Configuration);
if (mode == KvasirMode.Hosted)
{
    builder.AddKvasirHosted();
}
else
{
    builder.Services.AddKvasirLocal(builder.Configuration);
}

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
}

if (mode == KvasirMode.Hosted)
{
    await app.UseKvasirHostedAsync().ConfigureAwait(false);
}

app.UseScreenLanguage();
app.UseAntiforgery();
app.MapStaticAssets();
var components = app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
var language = app.MapScreenLanguage();
if (mode == KvasirMode.Hosted)
{
    components.RequireAuthorization();
    language.RequireAuthorization();
}

app.MapDefaultEndpoints();

await app.RunAsync().ConfigureAwait(false);
