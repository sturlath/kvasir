using Kvasir.DocsDemo;
using Kvasir.Integrations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

// Runs Kvasir with a made-up Confluence for the pictures in docs/. Usage:
//   Kvasir.DocsDemo <data folder> [port]
// The data folder holds Kvasir's settings (Kvasir:DataFolder) and confluence.json, the made-up site.
if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: Kvasir.DocsDemo <data folder> [port]");
    return 1;
}

var dataFolder = Path.GetFullPath(args[0]);
var port = args.Length > 1 ? int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 5187;
Directory.CreateDirectory(dataFolder);
var confluence = new DemoConfluence(Path.Combine(dataFolder, "confluence.json"));

using var factory = new DocsFactory(dataFolder, confluence);
factory.UseKestrel(port);
factory.StartServer();
Console.WriteLine($"Kvasir docs demo on http://localhost:{port} (pages: http://localhost:{port}/confluence-preview)");
await Task.Delay(Timeout.Infinite).ConfigureAwait(false);
return 0;

namespace Kvasir.DocsDemo
{
    /// <summary>Kvasir as it runs on a computer, with the made-up Confluence in place of a real site.</summary>
    internal sealed class DocsFactory(string dataFolder, DemoConfluence confluence) : WebApplicationFactory<Kvasir.Web.Components.App>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Kvasir:DataFolder", dataFolder);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IConfluenceClient>(confluence);
                services.AddSingleton<IStartupFilter>(new PreviewEndpoints(confluence));
            });
        }
    }

    /// <summary>The made-up site's pages in a browser, and what a teammate does there.</summary>
    internal sealed class PreviewEndpoints(DemoConfluence confluence) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextStep) =>
            {
                var path = context.Request.Path.Value ?? "";
                if (!path.StartsWith("/confluence-preview", StringComparison.Ordinal))
                {
                    await nextStep(context).ConfigureAwait(false);
                    return;
                }

                var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 1)
                {
                    await Html(context, PagePreview.Index(confluence)).ConfigureAwait(false);
                    return;
                }

                if (parts.Length == 2 && parts[1] == "hand-written" && HttpMethods.IsPost(context.Request.Method))
                {
                    var page = confluence.AddHandWritten(
                        "Recipients choose a safe place for a parcel",
                        "<h2>Idea</h2><p>When nobody is home, recipients could say where the driver may leave the parcel: a porch, a neighbour or a shed.</p>"
                        + "<h2>Why</h2><p>Drivers take about 1,200 parcels a week back to the depot because nobody answered the door.</p>"
                        + "<p>Raised by the customer service team.</p>",
                        "Sam Teammate");
                    await context.Response.WriteAsync(page.Id).ConfigureAwait(false);
                    return;
                }

                if (confluence.Page(parts[1]) is not { } found)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                if (parts.Length == 4 && parts[2] == "files" && found.Files.TryGetValue(Uri.UnescapeDataString(parts[3]), out var file))
                {
                    context.Response.ContentType = file.MediaType;
                    await context.Response.Body.WriteAsync(file.Content).ConfigureAwait(false);
                    return;
                }

                if (parts.Length == 3 && parts[2] == "teammate-edit" && HttpMethods.IsPost(context.Request.Method))
                {
                    confluence.EditAsTeammate(found.Id, "Sam Teammate", "Note from the depot team: the locker banks at the two big depots are full on Mondays.");
                    await context.Response.WriteAsync("edited").ConfigureAwait(false);
                    return;
                }

                await Html(context, PagePreview.Render(confluence, found, context.Request.Query.ContainsKey("standalone"))).ConfigureAwait(false);
            });
            next(app);
        };

        private static Task Html(HttpContext context, string html)
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            return context.Response.WriteAsync(html);
        }
    }
}
