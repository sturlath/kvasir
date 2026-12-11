namespace Kvasir.Core.Tests;

/// <summary>
/// Files as an earlier Kvasir wrote them, frozen. The names in them are ones that real stored data
/// holds, so a change that stops one of these from loading, or that rewrites it differently, breaks
/// someone's features, settings or sources. The content is made up. Two names are stand-ins,
/// because the real ones named one company's platform: <c>useBuiltInNotes</c>, a switch this
/// version no longer reads (any name it does not know is kept the same way), and the reader key
/// <c>acme-expert</c> (any key ending in <c>-expert</c> is read the same way).
/// </summary>
public static class StoredData
{
    public const string SourceId = "0123456789abcdef0123456789abcdef";

    /// <summary>
    /// <see cref="Session"/> as this version writes it back: the same, but for the reader that an
    /// earlier version named after one platform, which is now the Platform expert.
    /// </summary>
    public static string SessionAsSaved => Session.Replace("\"acme-expert\"", "\"platform-expert\"", StringComparison.Ordinal);

    /// <summary>A finished feature that was imported, used a context source, and was published.</summary>
    public const string Session =
        """
        {
          "schemaVersion": 2,
          "id": "5f0c2b7e9a1d4c3e8b6a7d9e0f1a2b3c",
          "slug": "label-weight",
          "title": "Parcel weight on the label",
          "stage": "ready",
          "revision": 41,
          "createdAt": "2026-11-12T09:00:00+00:00",
          "updatedAt": "2026-11-14T15:30:00+00:00",
          "notesDate": "2026-11-07",
          "conversation": [
            { "role": "kvasir", "text": "I have read APP-12. What happens today?", "at": "2026-11-12T09:00:00+00:00" },
            { "role": "requester", "text": "Couriers weigh each parcel twice.", "answerId": "A1", "at": "2026-11-12T09:01:00+00:00" }
          ],
          "answers": [
            { "id": "A1", "kind": "answer", "question": "What happens today?", "text": "Couriers weigh each parcel twice.", "stage": "idea", "at": "2026-11-12T09:01:00+00:00" }
          ],
          "items": [
            {
              "id": "B1",
              "section": "problem-and-context",
              "text": "Couriers weigh each parcel twice.",
              "sourceIds": [ "A1", "M1" ],
              "status": "confirmed",
              "origin": "ai-suggestion",
              "revision": 1,
              "confirmedRevision": 1,
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-12T09:02:00+00:00"
            },
            {
              "id": "B2",
              "section": "header",
              "field": "aha-link",
              "text": "https://example.aha.io/features/APP-12",
              "sourceIds": [ "A1" ],
              "status": "confirmed",
              "origin": "requester-edit",
              "revision": 1,
              "confirmedRevision": 1,
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-12T09:00:00+00:00"
            },
            {
              "id": "B3",
              "section": "header",
              "field": "target-pi",
              "text": "2027.1",
              "sourceIds": [ "A1" ],
              "status": "confirmed",
              "origin": "requester-edit",
              "revision": 1,
              "confirmedRevision": 1,
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-12T09:03:00+00:00"
            },
            {
              "id": "B4",
              "section": "acceptance-criteria",
              "text": "The label shows the weight in grams.",
              "sourceIds": [ "A1" ],
              "status": "confirmed",
              "origin": "ai-suggestion",
              "revision": 2,
              "confirmedRevision": 2,
              "replaces": "B1",
              "tester": { "state": "flagged", "forRevision": 2, "reason": "Which label?", "keptDespiteFlag": true },
              "updatedAt": "2026-11-12T09:04:00+00:00"
            },
            {
              "id": "B5",
              "section": "technical-notes",
              "text": "The label service already stores a weight.",
              "sourceIds": [ "OV-012" ],
              "status": "confirmed",
              "origin": "ai-suggestion",
              "revision": 1,
              "confirmedRevision": 1,
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-12T09:05:00+00:00"
            },
            {
              "id": "B6",
              "section": "open-questions",
              "text": "Who owns the label layout?",
              "sourceIds": [ "A1" ],
              "status": "suggested",
              "origin": "ai-suggestion",
              "revision": 1,
              "whoMightKnow": "The depot lead",
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-12T09:06:00+00:00"
            }
          ],
          "ahaKey": "APP-12",
          "materials": [
            {
              "id": "M1",
              "kind": "aha-field",
              "title": "Description",
              "origin": "Aha APP-12",
              "text": "Show the weight on the parcel label.",
              "addedAt": "2026-11-12T09:00:00+00:00"
            },
            {
              "id": "M2",
              "kind": "source-document",
              "title": "Weighing",
              "origin": "https://example.atlassian.net/wiki/spaces/OPS/pages/111",
              "text": "Parcels are weighed at the depot.",
              "sourceId": "0123456789abcdef0123456789abcdef",
              "documentKey": "D2",
              "addedAt": "2026-11-12T09:10:00+00:00"
            }
          ],
          "contextSourceIds": [ "0123456789abcdef0123456789abcdef" ],
          "useBuiltInNotes": false,
          "readyForGaps": true,
          "gaps": {
            "runs": 1,
            "lastFindingNumber": 1,
            "readRevision": 30,
            "lenses": [
              { "lens": "newcomer", "state": "passed", "at": "2026-11-13T10:00:00+00:00" },
              { "lens": "acme-expert", "state": "failed", "error": "The reader did not answer.", "at": "2026-11-13T10:00:00+00:00" }
            ],
            "findings": [
              {
                "id": "G1",
                "lens": "acme-expert",
                "severity": "important",
                "section": "goals",
                "quote": "the weight",
                "problem": "Two weights exist.",
                "question": "Which weight goes on the label?",
                "claims": [ "OV-012" ],
                "status": "answered",
                "answerId": "A1",
                "note": "Added one line.",
                "run": 1
              }
            ],
            "teachBack": "Couriers get the weight on the label.",
            "teachBackVerdict": "right"
          },
          "challenge": {
            "rounds": 1,
            "questions": [
              {
                "id": "CH1",
                "critic": "operator-on-the-floor",
                "intensity": "tough",
                "ask": "Who reads the label in the rain?",
                "whyItMatters": "A label nobody can read helps nobody.",
                "claims": [],
                "status": "answered",
                "answerId": "A1",
                "proposedOutcome": "open-question",
                "outcome": "accepted-consequence",
                "note": "Filed.",
                "round": 1
              }
            ],
            "failedCritics": [ "finance-roi" ]
          },
          "publishAttempts": [
            {
              "id": "a1b2c3d4",
              "briefRevision": 39,
              "title": "Parcel weight on the label",
              "parentId": "123456",
              "spaceId": "7890",
              "body": "<p>First try.</p>",
              "startedAt": "2026-11-14T15:00:00+00:00",
              "state": "failed",
              "error": "Confluence did not answer."
            },
            {
              "id": "e5f6a7b8",
              "briefRevision": 40,
              "title": "Parcel weight on the label",
              "parentId": "123456",
              "spaceId": "7890",
              "body": "<p>Second try.</p>",
              "startedAt": "2026-11-14T15:20:00+00:00",
              "state": "succeeded",
              "pageId": "555",
              "pageUrl": "https://example.atlassian.net/wiki/spaces/OPS/pages/555"
            }
          ]
        }
        """;

    /// <summary>Settings of someone who connected both tools.</summary>
    public const string Settings =
        """
        {
          "provider": "claude-code",
          "featuresFolder": "C:\\Work\\Features",
          "claudeModel": "sonnet",
          "foundryFamily": "claude",
          "ahaSite": "example",
          "confluenceSite": "example",
          "confluenceEmail": "requester@example.com",
          "planningParent": "https://example.atlassian.net/wiki/spaces/OPS/folder/123456"
        }
        """;

    /// <summary>A context source with one page, one page tree and one uploaded file.</summary>
    public const string Source =
        """
        {
          "id": "0123456789abcdef0123456789abcdef",
          "name": "Depot handbook",
          "description": "How the depot works today.",
          "items": [
            {
              "id": "I1",
              "kind": "confluence-page",
              "reference": "111",
              "label": "Weighing",
              "addedAt": "2026-11-10T08:00:00+00:00",
              "refreshedAt": "2026-11-11T08:00:00+00:00",
              "capped": false
            },
            {
              "id": "I3",
              "kind": "confluence-tree",
              "reference": "222",
              "label": "Depot (folder)",
              "addedAt": "2026-11-10T08:05:00+00:00",
              "lastError": "Confluence did not answer.",
              "capped": true
            },
            {
              "id": "I5",
              "kind": "file",
              "reference": "routes.pdf",
              "label": "routes.pdf",
              "addedAt": "2026-11-10T08:10:00+00:00",
              "capped": false
            }
          ],
          "documents": [
            {
              "key": "D2",
              "itemId": "I1",
              "title": "Weighing",
              "origin": "https://example.atlassian.net/wiki/spaces/OPS/pages/111",
              "fetchedAt": "2026-11-11T08:00:00+00:00",
              "chars": 33,
              "truncated": false
            },
            {
              "key": "D6",
              "itemId": "I5",
              "title": "routes.pdf",
              "origin": "routes.pdf",
              "fetchedAt": "2026-11-10T08:10:00+00:00",
              "chars": 1200,
              "truncated": true
            }
          ],
          "createdAt": "2026-11-10T08:00:00+00:00",
          "updatedAt": "2026-11-11T08:00:00+00:00",
          "counter": 6
        }
        """;
}
