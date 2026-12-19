using System.Text;
using System.Text.Json;

namespace PakPulse.Core.Narratives;

/// <summary>The model's name and summary for one group of posts.</summary>
public sealed record NarrativeName(string Title, string Summary);

/// <summary>Asks the stronger model to name one narrative from its most typical posts.</summary>
public static class NarrativePrompt
{
    public const string SchemaName = "narrative";

    public static string SystemPrompt(string topicName, string? topicDescription) => $"""
        You help analysts understand public reaction on social media in Pakistan. Posts are in English, Urdu or Roman Urdu.

        Topic: {topicName}
        {topicDescription}

        You get posts that were grouped together because they say similar things. Describe the shared story (the narrative):
        - title: at most 8 English words, stating the claim or feeling, e.g. "Drills waste money while bills soar". Not a topic label.
        - summary: one or two plain English sentences on what these posts say and their tone (including sarcasm, if any).
        Describe what the posts say; don't judge whether it's true. Don't name or describe individual users.
        """;

    public static string UserPrompt(int postCount, IEnumerable<string> examples)
    {
        var sb = new StringBuilder($"The group has {postCount} posts. Typical examples:\n");
        int i = 1;
        foreach (var e in examples) sb.Append('[').Append(i++).Append("] ").AppendLine(e.ReplaceLineEndings(" "));
        return sb.ToString();
    }

    public static readonly string Schema = JsonSerializer.Serialize(new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "title", "summary" },
        properties = new { title = new { type = "string" }, summary = new { type = "string" } },
    });

    public static NarrativeName Parse(string json) =>
        JsonSerializer.Deserialize<NarrativeName>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
        ?? throw new JsonException("Empty answer.");
}
