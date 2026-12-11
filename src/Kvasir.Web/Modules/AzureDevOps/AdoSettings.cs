using Kvasir.Core.Settings;

namespace Kvasir.Web.Modules.AzureDevOps;

/// <summary>The names Azure DevOps' values are kept under: in the user's settings, in their browser and with a feature.</summary>
public static class AdoSettings
{
    /// <summary>In the settings: the organisation, the part after <c>dev.azure.com/</c>.</summary>
    public const string OrganizationKey = "adoOrganization";

    /// <summary>In the browser: the personal access token.</summary>
    public const string TokenSecret = "ado-token";

    /// <summary>With a feature: the number of the work item it was picked up from.</summary>
    public const string WorkItemExtra = "adoWorkItem";

    public static string? Organization(KvasirSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Get(OrganizationKey);
    }
}
