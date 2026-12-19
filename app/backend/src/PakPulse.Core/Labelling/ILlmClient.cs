namespace PakPulse.Core.Labelling;

/// <summary>A request for a JSON answer that must match a schema. Strong = use the stronger model (D-012), e.g. for naming narratives and the brief.</summary>
public sealed record LlmRequest(string SystemPrompt, string UserPrompt, string SchemaName, string JsonSchema, bool Strong = false);

/// <summary>The model's JSON answer and the tokens it used (for spend tracking).</summary>
public sealed record LlmResult(string Json, string Model, int InputTokens, int OutputTokens);

/// <summary>
/// An LLM provider. The labelling code only knows this interface, so changing provider
/// is one new class, like ISourceCollector for data sources (D-015).
/// </summary>
public interface ILlmClient
{
    Task<LlmResult> CompleteJsonAsync(LlmRequest request, CancellationToken cancellationToken = default);
}
