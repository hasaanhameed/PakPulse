namespace PakPulse.Core.Collection;

/// <summary>
/// One post as a collector hands it over: the common post format, plus the untouched JSON it came from.
/// The collector fills it in; PostIngestion saves it to raw_posts, posts and post_metrics.
/// </summary>
public sealed record CollectedPost
{
    /// <summary>The post's ID on its platform.</summary>
    public required string PlatformPostId { get; init; }

    /// <summary>The source's JSON for this one post, saved as-is in raw_posts.</summary>
    public required string RawJson { get; init; }

    public string? Url { get; init; }

    /// <summary>Must be UTC.</summary>
    public DateTime? PostedAt { get; init; }

    public string Text { get; init; } = "";

    public string? AuthorPlatformId { get; init; }
    public string? AuthorHandle { get; init; }
    public string? AuthorDisplayName { get; init; }
    public long? AuthorFollowers { get; init; }

    public string? ParentPlatformPostId { get; init; }
    public string? ParentText { get; init; }
    public bool IsReply { get; init; }
    public bool IsQuote { get; init; }

    public IReadOnlyList<string> Hashtags { get; init; } = [];
    public IReadOnlyList<string> Mentions { get; init; } = [];
    public IReadOnlyList<string> MediaUrls { get; init; } = [];

    public long Likes { get; init; }
    public long Reposts { get; init; }
    public long Replies { get; init; }
    public long Quotes { get; init; }
    public long? Views { get; init; }
}
