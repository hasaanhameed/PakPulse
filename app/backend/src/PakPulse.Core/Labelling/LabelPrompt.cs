using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PakPulse.Core.Enums;

namespace PakPulse.Core.Labelling;

/// <summary>One post as sent to the model. Number is its position in the batch (1, 2, 3...), not its database id.</summary>
public sealed record PostToLabel(int Number, string Text, string? ParentText);

/// <summary>The model's labels for one post. Confidences and the sarcasm probability are 0 to 1.</summary>
public sealed record ModelLabel(
    int Number,
    Sentiment Sentiment, float SentimentConfidence,
    Emotion Emotion, float EmotionConfidence,
    Stance Stance, float StanceConfidence,
    float SarcasmProbability, float SarcasmConfidence,
    Language Language,
    string Rationale);

/// <summary>
/// The labelling prompt (D-012: ~20 posts per request, strict JSON) and the parser for the answer.
/// Change <see cref="Version"/> whenever the wording changes, so labels can be traced to the prompt that made them.
/// </summary>
public static class LabelPrompt
{
    public const string Version = "label-v4";

    public static string SystemPrompt(string topicName, string? topicDescription) => $"""
        You label social media posts from Pakistan for a public opinion study. Posts are in English, Urdu (Urdu script),
        Roman Urdu (Urdu written in English letters, e.g. "bohat acha hai") or a mix. Read Roman Urdu as Urdu, not as English.

        Topic: {topicName}
        {topicDescription}

        For every post give:
        - sentiment: the mood of the post's own tone: positive, negative, neutral or mixed. Judge the writer's tone only,
          not what the post means for the topic: a warm tribute or proud celebration is positive even when stance is
          critical or off_topic.
        - emotion: the main emotion: anger, worry, humour, disappointment, hope, or none.
        - stance: the post's position toward the topic: supportive, critical, neutral, or off_topic if the post is not about the topic.
          A post is about the topic only if the topic's own subject (the Pakistani institution, policy or issue named above)
          is part of it. Off-topic examples: "navy blue" clothes, cricket, or another country's military, government or
          economy with no link to the topic (for example a post only about the Indian Air Force when the topic is the
          Pakistan Air Force). Posts about other countries are on topic when they involve the topic's subject: a joint
          exercise, a clash, a deal or a comparison with it.
        - sarcasm_probability: how likely the post is sarcastic or ironic (says the opposite of what it means, mock praise).
          Common signs: praise followed by a complaint ("great drills, now fix the gas"), "wah", "historic" said mockingly,
          comparisons with everyday failures (load shedding, gas, petrol, NADRA), and emoji such as 🙃 or 😂.
          Sarcastic praise is critical, not supportive.
        - language: en, ur, roman_ur, mixed or other.
        - a confidence from 0 to 1 for each of sentiment, emotion, stance and sarcasm: how sure you are that YOUR ANSWER is right.
          Confidence is not the strength of the feeling. A clearly sincere post has sarcasm_probability near 0 and
          sarcasm_confidence near 1. Use low confidence (below 0.6) only when you are genuinely unsure: the post is ambiguous,
          very short, or you can't tell whether the Roman Urdu or the sarcasm means what it seems.
        - rationale: at most 15 English words saying why.

        If a post replies to or quotes another post, the other post is given as context. Label only the post itself.
        YouTube comments come with their video's title and channel as context (and, for a reply, the comment it answers).
        Judge the comment's stance toward the topic, not toward the video: a comment agreeing with a video that criticises
        the topic is critical, and one pushing back on it is supportive. A comment with no link to the topic is off_topic.
        Return one label for every post number.
        """;

    public static string UserPrompt(IEnumerable<PostToLabel> posts)
    {
        var sb = new StringBuilder("Posts:\n");
        foreach (var p in posts)
        {
            sb.Append('[').Append(p.Number).Append("] ").AppendLine(OneLine(p.Text));
            if (!string.IsNullOrWhiteSpace(p.ParentText))
                sb.Append("    (context: ").Append(OneLine(p.ParentText)).AppendLine(")");
        }
        return sb.ToString();
    }

    /// <summary>JSON schema for strict structured output: the model can only answer in this shape.</summary>
    public const string SchemaName = "post_labels";

    public static readonly string Schema = JsonSerializer.Serialize(new
    {
        type = "object",
        additionalProperties = false,
        required = new[] { "labels" },
        properties = new
        {
            labels = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    additionalProperties = false,
                    required = new[] { "number", "sentiment", "sentiment_confidence", "emotion", "emotion_confidence", "stance",
                                       "stance_confidence", "sarcasm_probability", "sarcasm_confidence", "language", "rationale" },
                    properties = new Dictionary<string, object>
                    {
                        ["number"] = new { type = "integer" },
                        ["sentiment"] = new { type = "string", @enum = new[] { "positive", "negative", "neutral", "mixed" } },
                        ["sentiment_confidence"] = new { type = "number" },
                        ["emotion"] = new { type = "string", @enum = new[] { "anger", "worry", "humour", "disappointment", "hope", "none" } },
                        ["emotion_confidence"] = new { type = "number" },
                        ["stance"] = new { type = "string", @enum = new[] { "supportive", "critical", "neutral", "off_topic" } },
                        ["stance_confidence"] = new { type = "number" },
                        ["sarcasm_probability"] = new { type = "number" },
                        ["sarcasm_confidence"] = new { type = "number" },
                        ["language"] = new { type = "string", @enum = new[] { "en", "ur", "roman_ur", "mixed", "other" } },
                        ["rationale"] = new { type = "string" },
                    },
                },
            },
        },
    });

    private static readonly JsonSerializerOptions ParseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    /// <summary>Reads the model's answer. Numbers outside 0..1 are clamped. Throws JsonException if the shape is wrong.</summary>
    public static List<ModelLabel> Parse(string json)
    {
        var answer = JsonSerializer.Deserialize<Answer>(json, ParseOptions) ?? throw new JsonException("Empty answer.");
        return answer.Labels.Select(l => l with
        {
            SentimentConfidence = Clamp(l.SentimentConfidence),
            EmotionConfidence = Clamp(l.EmotionConfidence),
            StanceConfidence = Clamp(l.StanceConfidence),
            SarcasmProbability = Clamp(l.SarcasmProbability),
            SarcasmConfidence = Clamp(l.SarcasmConfidence),
        }).ToList();
    }

    private sealed record Answer(List<ModelLabel> Labels);

    private static float Clamp(float x) => Math.Clamp(x, 0f, 1f);

    private static string OneLine(string text) => text.ReplaceLineEndings(" ");
}
