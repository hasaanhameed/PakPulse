using System.Text;
using System.Text.Json;

namespace PakPulse.Core.Briefs;

/// <summary>A post the brief may cite, as shown to the model (no author: aggregate analysis only).</summary>
public sealed record EvidencePost(long Id, string Text, string Stance, string Sentiment, long Engagement);

/// <summary>A narrative as shown to the model.</summary>
public sealed record NarrativeFacts(string Title, string Summary, int Posts, float? Share, float? PreviousShare, List<EvidencePost> Examples);

/// <summary>Asks the stronger model (D-012) to write the daily brief from figures the code worked out and posts it may cite.</summary>
public static class BriefPrompt
{
    public const string Version = "brief-v1";
    public const string SchemaName = "daily_brief";

    public static string SystemPrompt(string topicName, string? topicDescription) => $"""
        You write a short daily brief for PR analysts on public reaction on social media in Pakistan.

        Topic: {topicName}
        {topicDescription}

        Write three sections, with these headings: "Summary" (2-3 claims), "Narratives to watch" (3-5 claims),
        "Mood and tone" (1-3 claims, including sarcasm if notable).
        Rules:
        - Each claim is one or two plain English sentences, specific and useful to an analyst.
        - Use only the figures and posts given. Never invent numbers, events or quotes.
        - Every claim cites 1 to 3 post ids from the list as evidence, in "cites".
        - Describe what people say and how they feel; don't judge whether it is true.
        - Never name or describe individual users. Say "one widely shared post", not who wrote it.
        """;

    public static string UserPrompt(string figures, IEnumerable<NarrativeFacts> narratives, IEnumerable<EvidencePost> mostEngaged)
    {
        var sb = new StringBuilder("Figures:\n").AppendLine(figures).AppendLine().AppendLine("Narratives (biggest first):");
        foreach (var n in narratives)
        {
            sb.Append("- ").Append(n.Title).Append(": ").Append(n.Posts).Append(" posts");
            if (n.Share is { } s) sb.Append($", {s:P0} of posts in the latest round");
            if (n.PreviousShare is { } p) sb.Append($" (previous round {p:P0})");
            sb.Append(". ").AppendLine(n.Summary);
            foreach (var e in n.Examples) Post(sb, e, "    ");
        }
        sb.AppendLine().AppendLine("Most engaged posts overall:");
        foreach (var e in mostEngaged) Post(sb, e, "  ");
        return sb.ToString();
    }

    private static void Post(StringBuilder sb, EvidencePost e, string indent) =>
        sb.Append(indent).Append("[post ").Append(e.Id).Append("] (").Append(e.Stance).Append(", ").Append(e.Sentiment)
          .Append(", engagement ").Append(e.Engagement).Append(") ").AppendLine(Shorten(e.Text, 240));

    private static string Shorten(string text, int max)
    {
        text = text.ReplaceLineEndings(" ");
        return text.Length <= max ? text : text[..max] + "…";
    }

    public static readonly string Schema = JsonSerializer.Serialize(new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "sections" },
        properties = new
        {
            sections = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    additionalProperties = false,
                    required = new[] { "heading", "items" },
                    properties = new
                    {
                        heading = new { type = "string" },
                        items = new
                        {
                            type = "array",
                            items = new
                            {
                                type = "object",
                                additionalProperties = false,
                                required = new[] { "text", "cites" },
                                properties = new
                                {
                                    text = new { type = "string" },
                                    cites = new { type = "array", items = new { type = "integer" } },
                                },
                            },
                        },
                    },
                },
            },
        },
    });

    public static List<BriefSection> Parse(string json)
    {
        var answer = JsonSerializer.Deserialize<Answer>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new JsonException("Empty answer.");
        return answer.Sections;
    }

    private sealed record Answer(List<BriefSection> Sections);
}
