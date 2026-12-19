using PakPulse.Core.Enums;

namespace PakPulse.Core.Collection;

/// <summary>
/// One data source, e.g. X through an Apify actor. Every source sits behind this interface,
/// so switching provider means writing one new class (D-015).
/// </summary>
public interface ISourceCollector
{
    /// <summary>The platform the posts come from.</summary>
    Platform Platform { get; }

    /// <summary>The service that supplies them, saved on each raw post.</summary>
    RawSource Source { get; }

    /// <summary>Fetches the latest posts for the request. Reposts are left out (D-007).</summary>
    Task<CollectionResult> CollectAsync(CollectionRequest request, CancellationToken cancellationToken = default);
}
