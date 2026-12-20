namespace PakPulse.Core.Collection;

/// <summary>
/// X post ids are "snowflake" ids: the top bits are the time the post was made, in milliseconds since X's epoch
/// (2010-11-04). So a post's time can be read from its id when a scraper leaves the date out (lance_api sometimes does).
/// </summary>
public static class TweetIds
{
    private const long TwitterEpochMs = 1288834974657;

    /// <summary>The UTC time encoded in an X post id, or null if the id isn't a snowflake id.</summary>
    public static DateTime? TimeOf(string? id)
    {
        if (!long.TryParse(id, out long n) || n < (1L << 22)) return null;
        var ms = (n >> 22) + TwitterEpochMs;
        var time = DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
        return time.Year is >= 2010 and <= 2100 ? time : null;
    }
}
