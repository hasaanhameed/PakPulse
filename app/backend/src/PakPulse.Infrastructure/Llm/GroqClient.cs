using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PakPulse.Core.Labelling;

namespace PakPulse.Infrastructure.Llm;

/// <summary>Settings from the "Groq" section of configuration. ApiKey comes from user secrets ("Groq:ApiKey").</summary>
public class GroqOptions
{
    public string ApiKey { get; set; } = "";

    /// <summary>The cheap labelling model (D-012).</summary>
    public string Model { get; set; } = "openai/gpt-oss-20b";

    /// <summary>gpt-oss models think before answering; "low" keeps that short, which saves tokens.</summary>
    public string ReasoningEffort { get; set; } = "low";

    /// <summary>List prices in USD per million tokens, used to estimate spend. The free plan is not charged.</summary>
    public decimal InputUsdPerMillion { get; set; }
    public decimal OutputUsdPerMillion { get; set; }

    /// <summary>The stronger model, for naming narratives and writing the brief (D-012).</summary>
    public string StrongModel { get; set; } = "openai/gpt-oss-120b";
    public decimal StrongInputUsdPerMillion { get; set; }
    public decimal StrongOutputUsdPerMillion { get; set; }

    /// <summary>Estimated cost of a call, at the list price of the model used.</summary>
    public decimal EstimateCostUsd(LlmResult r) => r.Model == StrongModel
        ? (r.InputTokens * StrongInputUsdPerMillion + r.OutputTokens * StrongOutputUsdPerMillion) / 1_000_000m
        : (r.InputTokens * InputUsdPerMillion + r.OutputTokens * OutputUsdPerMillion) / 1_000_000m;
}

/// <summary>
/// Calls Groq's OpenAI-compatible chat API with a strict JSON schema, so the answer always has the right shape.
/// Waits and retries when Groq says the rate limit is reached (HTTP 429) or it is briefly unavailable.
/// </summary>
public class GroqClient(HttpClient http, IOptions<GroqOptions> options, ILogger<GroqClient> logger) : ILlmClient
{
    private const int MaxAttempts = 6;
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(90);

    public async Task<LlmResult> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ApiKey))
            throw new InvalidOperationException("Groq:ApiKey is missing. Set it with dotnet user-secrets.");

        var body = new JsonObject
        {
            ["model"] = request.Strong ? o.StrongModel : o.Model,
            ["reasoning_effort"] = o.ReasoningEffort,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = request.SystemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = request.UserPrompt }),
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject
                {
                    ["name"] = request.SchemaName,
                    ["strict"] = true,
                    ["schema"] = JsonNode.Parse(request.JsonSchema),
                },
            },
        };

        for (int attempt = 1; ; attempt++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "chat/completions") { Content = JsonContent.Create(body) };
            message.Headers.Authorization = new("Bearer", o.ApiKey);
            using var response = await http.SendAsync(message, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                var root = doc.RootElement;
                var usage = root.GetProperty("usage");
                return new LlmResult(
                    root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "",
                    root.GetProperty("model").GetString() ?? (request.Strong ? o.StrongModel : o.Model),
                    usage.GetProperty("prompt_tokens").GetInt32(),
                    usage.GetProperty("completion_tokens").GetInt32());
            }

            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            // json_validate_failed: the model's answer broke the schema (e.g. "angry" instead of "anger"). Asking again usually works.
            bool retryable = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError
                || error.Contains("json_validate_failed");
            if (!retryable || attempt == MaxAttempts)
                throw new HttpRequestException($"Groq returned {(int)response.StatusCode}: {error}", null, response.StatusCode);

            // Groq says how long to wait. A very long wait means the daily limit is used up: stop instead.
            var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * attempt);
            if (wait > LongestWait)
                throw new HttpRequestException($"Groq rate limit: try again in {wait:hh\\:mm\\:ss}. {error}", null, response.StatusCode);

            logger.LogInformation("Groq returned {Status}; waiting {Seconds}s (attempt {Attempt})", (int)response.StatusCode, wait.TotalSeconds, attempt);
            await Task.Delay(wait + TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }
}
