using System.Text.Json;
using System.Text.Json.Serialization;
using Kvasir.Core.Storage;

namespace Kvasir.Core.Settings;

public enum ProviderKind
{
    ClaudeCode,
    GitHubCopilot,
    Foundry,
}

/// <summary>Which model family an Azure AI Foundry deployment is. They speak different APIs.</summary>
public enum FoundryModelFamily
{
    Claude,
    Gpt,
}

/// <summary>
/// One user's settings. Local mode keeps them in <c>%LOCALAPPDATA%\Kvasir\settings.json</c>; hosted
/// mode keeps them with the user's data. No secrets here: a key or token for a connected tool lives
/// encrypted in the user's browser.
/// </summary>
public sealed class KvasirSettings
{
    public ProviderKind? Provider { get; set; }

    /// <summary>Where features are stored (local mode). Default: Documents\Kvasir.</summary>
    public string? FeaturesFolder { get; set; }

    /// <summary>Optional model override for Claude Code (alias or full name), e.g. "sonnet".</summary>
    public string? ClaudeModel { get; set; }

    /// <summary>Optional model for GitHub Copilot, e.g. "claude-sonnet-4.5" or "gpt-5".</summary>
    public string? CopilotModel { get; set; }

    /// <summary>Azure AI Foundry resource name (the first part of its address).</summary>
    public string? FoundryResource { get; set; }

    /// <summary>Foundry deployment name of the model.</summary>
    public string? FoundryDeployment { get; set; }

    /// <summary>Whether the deployment is a Claude or a GPT model.</summary>
    public FoundryModelFamily FoundryFamily { get; set; }

    /// <summary>Entra tenant for az login, if not the default.</summary>
    public string? FoundryTenantId { get; set; }

    /// <summary>
    /// The name this user puts on a brief they send as a Kvasir file. It is what they typed: nothing
    /// checks it. Not set until they send one.
    /// </summary>
    public string? YourName { get; set; }

    /// <summary>
    /// True once this user went through the first-start setup, or skipped it. Not set until then, so
    /// a settings file from before the setup existed is written back as it was.
    /// </summary>
    public bool? Welcomed { get; set; }

    /// <summary>
    /// What the tools a user connected keep in their settings: a site name, an email, where pages
    /// go. Each tool owns its own names; read and write them with <see cref="Get"/> and
    /// <see cref="Set"/>. Anything else found in the file is kept here too and written back as it is.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? More { get; set; }

    /// <summary>A tool's text setting, or null. The name is matched without regard to case.</summary>
    public string? Get(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (More is null)
        {
            return null;
        }

        foreach (var (key, value) in More)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase) && value.ValueKind == JsonValueKind.String)
            {
                return string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString();
            }
        }

        return null;
    }

    /// <summary>
    /// Sets a tool's text setting; null or blank removes it. The name must not be one of Kvasir's
    /// own settings: a tool keeps its own values and never changes another one.
    /// </summary>
    public void Set(string name, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (OwnNames.Contains(name))
        {
            throw new ArgumentException($"'{name}' is one of Kvasir's own settings.", nameof(name));
        }

        More ??= [];
        foreach (var key in More.Keys.Where(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            More.Remove(key);
        }

        if (!string.IsNullOrWhiteSpace(value))
        {
            More[name] = JsonSerializer.SerializeToElement(value);
        }
    }

    /// <summary>The names this class is stored under. Stored names are read without regard to case.</summary>
    private static readonly HashSet<string> OwnNames = new(
        typeof(KvasirSettings).GetProperties().Select(p => p.Name),
        StringComparer.OrdinalIgnoreCase);

    public string ResolveFeaturesFolder() =>
        string.IsNullOrWhiteSpace(FeaturesFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Kvasir")
            : FeaturesFolder;
}

/// <summary>One user's settings, wherever they are kept.</summary>
public interface IUserSettingsStore
{
    Task<KvasirSettings> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(KvasirSettings settings, CancellationToken cancellationToken);
}

/// <summary>Loads and saves <see cref="KvasirSettings"/> in a file. Local mode only.</summary>
public sealed class SettingsStore(string path) : IUserSettingsStore
{
    private readonly Lock _gate = new();

    public static string DefaultPath =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kvasir", "settings.json");

    public string Path { get; } = path;

    public KvasirSettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(Path))
            {
                return new KvasirSettings();
            }

            try
            {
                return JsonSerializer.Deserialize<KvasirSettings>(File.ReadAllText(Path), SessionJson.Options) ?? new KvasirSettings();
            }
            catch (JsonException)
            {
                return new KvasirSettings();
            }
        }
    }

    public void Save(KvasirSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            AtomicFile.Write(Path, JsonSerializer.Serialize(settings, SessionJson.Options));
        }
    }

    public Task<KvasirSettings> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Load());

    public Task SaveAsync(KvasirSettings settings, CancellationToken cancellationToken)
    {
        Save(settings);
        return Task.CompletedTask;
    }
}
