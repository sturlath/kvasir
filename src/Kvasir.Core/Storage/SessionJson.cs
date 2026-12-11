using System.Text.Json;
using System.Text.Json.Serialization;
using Kvasir.Core.Model;

namespace Kvasir.Core.Storage;

/// <summary>The one JSON shape of <c>session.json</c>.</summary>
public static class SessionJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    /// <summary>
    /// The feature as text. It is written with the lowest schema that holds everything it has, so a
    /// feature that uses nothing new still opens in an earlier Kvasir.
    /// </summary>
    public static string Serialize(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.SchemaVersion = session.SchemaToWrite;
        return JsonSerializer.Serialize(session, Options);
    }

    public static FeatureSession Deserialize(string json)
    {
        FeatureSession session;
        try
        {
            session = JsonSerializer.Deserialize<FeatureSession>(json, Options)
                      ?? throw new InvalidDataException("session.json is empty.");
        }
        catch (JsonException ex)
        {
            // A value this version has no name for, or a file that is not whole. Either way the
            // feature is left as it is on disk: nothing is written back.
            throw new InvalidDataException(
                "session.json holds something this Kvasir can't read. If a newer Kvasir wrote it, update Kvasir to open it.", ex);
        }

        if (session.SchemaVersion > FeatureSession.NewestSchemaVersion)
        {
            throw new InvalidDataException(
                $"session.json was written by a newer Kvasir (schema {session.SchemaVersion}). Update Kvasir to open it.");
        }

        // Migrations, oldest first.
        // 1 → 2 added materials, context sources and the Gaps, Challenge and Publish data. A file
        // from schema 1 has none of them, and a hand-edited file may hold explicit nulls.
        session.Materials ??= [];
        session.ContextSourceIds ??= [];
        session.Gaps ??= new GapsState();
        session.Gaps.Lenses ??= [];
        session.Gaps.Findings ??= [];
        session.Challenge ??= new ChallengeState();
        session.Challenge.Questions ??= [];
        session.Challenge.FailedCritics ??= [];
        session.PublishAttempts ??= [];

        // 3 is the schema of a feature opened from a Kvasir file, 4 of one that holds a page update;
        // every other feature stays at 2.
        session.SchemaVersion = session.SchemaToWrite;
        return session;
    }
}
