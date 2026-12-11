using Kvasir.Integrations;

namespace Kvasir.Web.Modules;

/// <summary>How a module registers the client that calls its tool.</summary>
public static class ModuleHttp
{
    /// <summary>
    /// Registers a tool's client the one way Kvasir allows. Redirects are never followed. The
    /// client keeps its own timeouts and turns every failure into a message for the user, so the
    /// shared retry, timeout and circuit-breaker handler is taken off it: nothing is ever sent
    /// twice, and none of that handler's exceptions can reach a page.
    /// </summary>
    public static IServiceCollection AddToolClient<TClient, TImplementation>(this IServiceCollection services)
        where TClient : class
        where TImplementation : class, TClient
    {
#pragma warning disable EXTEXP0001 // RemoveAllResilienceHandlers is marked experimental; it is the supported way to opt a client out.
        services.AddHttpClient<TClient, TImplementation>()
            .RemoveAllResilienceHandlers()
            .ConfigurePrimaryHttpMessageHandler(IntegrationHttp.CreateHandler);
#pragma warning restore EXTEXP0001
        return services;
    }
}
