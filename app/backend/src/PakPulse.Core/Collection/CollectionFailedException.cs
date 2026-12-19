namespace PakPulse.Core.Collection;

/// <summary>
/// A collection that failed but still cost money (e.g. a scraper run that returned nothing).
/// CollectionRunner records the cost as a spend entry, so the budget stays accurate.
/// </summary>
public class CollectionFailedException(string message, decimal costUsd) : InvalidOperationException(message)
{
    public decimal CostUsd { get; } = costUsd;
}
