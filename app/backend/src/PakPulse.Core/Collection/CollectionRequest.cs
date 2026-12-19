namespace PakPulse.Core.Collection;

/// <summary>What to collect: a topic's keywords and key accounts, and the most posts to fetch.</summary>
public sealed record CollectionRequest
{
    public IReadOnlyList<string> Keywords { get; init; } = [];

    /// <summary>Handles without the @.</summary>
    public IReadOnlyList<string> AccountHandles { get; init; } = [];

    /// <summary>The most posts to fetch in total. This is what keeps the cost capped.</summary>
    public required int MaxPosts { get; init; }
}
