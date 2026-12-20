using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PakPulse.Core.Labelling;

namespace PakPulse.Infrastructure.Llm;

/// <summary>
/// Settings from the "Llm" section of configuration: which OpenAI-compatible service to call, and with which models.
/// The key comes from user secrets as "{Provider}:ApiKey" (e.g. "OpenRouter:ApiKey"), filled in at startup.
/// </summary>
public class LlmOptions
{
    /// <summary>The service's name: picks the key ("{Provider}:ApiKey") and names it in errors. OpenRouter or Groq.</summary>
    public string Provider { get; set; } = "OpenRouter";

    /// <summary>The service's OpenAI-compatible API, ending in a slash.</summary>
    public string BaseUrl { get; set; } = "https://openrouter.ai/api/v1/";

    public string ApiKey { get; set; } = "";

    /// <summary>The labelling model (D-012, D-029).</summary>
    public string Model { get; set; } = "openai/gpt-6-luna";

    /// <summary>Reasoning models think before answering; "low" keeps that short, which saves tokens.</summary>
    public string ReasoningEffort { get; set; } = "low";

    /// <summary>List prices in USD per million tokens, used to record spend.</summary>
    public decimal InputUsdPerMillion { get; set; }
    public decimal OutputUsdPerMillion { get; set; }

    /// <summary>The model for naming narratives and writing the brief (D-012). Can be the same as Model.</summary>
    public string StrongModel { get; set; } = "openai/gpt-6-luna";
    public decimal StrongInputUsdPerMillion { get; set; }
    public decimal StrongOutputUsdPerMillion { get; set; }

    /// <summary>Estimated cost of a call, at the list price of the model used.</summary>
    public decimal EstimateCostUsd(LlmResult r) => r.Model == StrongModel && r.Model != Model
        ? (r.InputTokens * StrongInputUsdPerMillion + r.OutputTokens * StrongOutputUsdPerMillion) / 1_000_000m
        : (r.InputTokens * InputUsdPerMillion + r.OutputTokens * OutputUsdPerMillion) / 1_000_000m;
}

/// <summary>
/// Calls an OpenAI-compatible chat API (OpenRouter now, Groq before: D-029) with a strict JSON schema, so the answer
/// always has the right shape. Waits and retries when the service is rate limited (HTTP 429), briefly unavailable,
/// or answers with an error instead of a reply.
/// </summary>
public class LlmClient(HttpClient http, IOptions<LlmOptions> options, ILogger<LlmClient> logger) : ILlmClient
{
    private const int MaxAttempts = 6;
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(90);

    public async Task<LlmResult> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ApiKey))
            throw new InvalidOperationException($"{o.Provider}:ApiKey is missing. Set it with dotnet user-secrets.");

        var model = request.Strong ? o.StrongModel : o.Model;
        var body = new JsonObject
        {
            ["model"] = model,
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
            var text = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                // OpenRouter can answer 200 with an error from the model's provider instead of a reply: try again.
                if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0 && root.TryGetProperty("usage", out var usage))
                {
                    return new LlmResult(
                        choices[0].GetProperty("message").GetProperty("content").GetString() ?? "",
                        root.TryGetProperty("model", out var m) ? m.GetString() ?? model : model,
                        usage.GetProperty("prompt_tokens").GetInt32(),
                        usage.GetProperty("completion_tokens").GetInt32());
                }
                if (attempt == MaxAttempts)
                    throw new HttpRequestException($"{o.Provider} returned no answer: {Shorten(text)}");
                logger.LogInformation("{Provider} returned no answer; trying again (attempt {Attempt})", o.Provider, attempt);
                await Task.Delay(TimeSpan.FromSeconds(3 * attempt), cancellationToken);
                continue;
            }

            // 402: the prepaid credit (or the key's spending limit) is used up. Waiting won't help.
            if (response.StatusCode == HttpStatusCode.PaymentRequired)
                throw new HttpRequestException($"{o.Provider} credit is used up: {Shorten(text)}", null, response.StatusCode);

            // json_validate_failed: the model's answer broke the schema (e.g. "angry" instead of "anger"). Asking again usually works.
            bool retryable = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError
                || text.Contains("json_validate_failed");
            if (!retryable || attempt == MaxAttempts)
                throw new HttpRequestException($"{o.Provider} returned {(int)response.StatusCode}: {Shorten(text)}", null, response.StatusCode);

            // The service may say how long to wait. A very long wait means a daily limit is used up: stop instead.
            var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * attempt);
            if (wait > LongestWait)
                throw new HttpRequestException($"{o.Provider} rate limit: try again in {wait:hh\\:mm\\:ss}. {Shorten(text)}", null, response.StatusCode);

            logger.LogInformation("{Provider} returned {Status}; waiting {Seconds}s (attempt {Attempt})", o.Provider, (int)response.StatusCode, wait.TotalSeconds, attempt);
            await Task.Delay(wait + TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }

    private static string Shorten(string text) => text.Length > 500 ? text[..500] + "…" : text;
}
