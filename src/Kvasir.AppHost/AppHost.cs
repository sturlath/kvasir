// Kvasir runs as one web project on the user's own machine. No containers, so no Docker needed.
var builder = DistributedApplication.CreateBuilder(args);

var web = builder.AddProject<Projects.Kvasir_Web>("kvasir")
    .WithExternalHttpEndpoints();

// The "hosted" launch profile: for developers, to try the shared, signed-in mode on their own
// machine. It uses a fake two-user sign-in and a LocalDB database, and runs next to a normal
// local Kvasir (other ports). The Foundry resource and deployment come from this AppHost's user
// secrets or environment (Kvasir:Foundry:Resource, Kvasir:Foundry:Deployment), never from a tracked file.
if (builder.Configuration["KVASIR_HOSTED"] == "1")
{
    var sql = builder.Configuration["Kvasir:Sql"]
              ?? "Server=(localdb)\\MSSQLLocalDB;Database=KvasirDev;Trusted_Connection=True;TrustServerCertificate=True";

    web.WithEndpoint("http", endpoint => endpoint.Port = 5190)
        .WithEnvironment("Kvasir__Mode", "Hosted")
        .WithEnvironment("Kvasir__Auth__Mode", "Dev")
        .WithEnvironment("ConnectionStrings__kvasir", sql)
        .WithEnvironment("Kvasir__Foundry__Resource", builder.Configuration["Kvasir:Foundry:Resource"] ?? "")
        .WithEnvironment("Kvasir__Foundry__Deployment", builder.Configuration["Kvasir:Foundry:Deployment"] ?? "")
        .WithEnvironment("Kvasir__Foundry__Family", builder.Configuration["Kvasir:Foundry:Family"] ?? "Gpt");
}

await builder.Build().RunAsync().ConfigureAwait(false);
