namespace PakPulse.Core.Collection;

/// <summary>What a collector brought back, and what the source charged for it.</summary>
public sealed record CollectionResult
{
    public IReadOnlyList<CollectedPost> Posts { get; init; } = [];

    /// <summary>The cost the source reported, in US dollars. Saved as a spend entry.</summary>
    public decimal CostUsd { get; init; }
}
