using System.Globalization;
using System.Text.Json;
using PakPulse.Core.Collection;

namespace PakPulse.Infrastructure.Collection;

/// <summary>
/// Turns one row of the lance_api/x-tweet-scraper-api Apify actor's output into the common post format.
/// Field names checked against a real run on 2026-12-19 (39 tweets for three Navy keywords).
/// </summary>
public static class LanceTweetParser
{
    /// <summary>
    /// Returns null for rows that are not posts we keep: placeholder rows for a search with no results
    /// (status "unavailable"), and retweets (D-007, counted in the original's retweet count instead).
    /// </summary>
    public static CollectedPost? Parse(JsonElement row)
    {
        if (Str(row, "status") is { } status && status != "success") return null;
        // A search that found nothing still writes one blank row (empty tweetId, seen 2026-12-19): not a post.
        if (Bool(row, "isRetweet") || Str(row, "tweetId") is not { Length: > 0 } id) return null;

        var author = Obj(row, "author");
        var quoted = Obj(row, "quotedTweet");
        bool isQuote = Bool(row, "isQuote");

        return new CollectedPost
        {
            PlatformPostId = id,
            RawJson = row.GetRawText(),
            Url = Str(row, "url"),
            PostedAt = DateTimeOffset.TryParse(Str(row, "createdAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
                ? at.UtcDateTime : TweetIds.TimeOf(id),   // the id holds the time when the date is missing
            Text = Str(row, "text") ?? "",
            AuthorPlatformId = Str(row, "authorId") ?? Str(author, "id"),
            AuthorHandle = Str(row, "authorUsername") ?? Str(author, "username"),
            AuthorDisplayName = Str(row, "authorName") ?? Str(author, "name"),
            AuthorFollowers = Long(author, "followersCount"),
            IsReply = Bool(row, "isReply"),
            IsQuote = isQuote,
            ParentPlatformPostId = Str(row, "inReplyToTweetId") ?? (isQuote ? Str(quoted, "tweetId") ?? Str(quoted, "id") : null),
            ParentText = isQuote ? Str(quoted, "text") : null,   // replies don't carry the parent's text
            Hashtags = Strings(row, "hashtags", "text", "tag"),
            Mentions = Strings(row, "mentions", "username", "screenName"),
            MediaUrls = MediaUrls(row),
            Likes = Long(row, "likesCount") ?? 0,
            Reposts = Long(row, "retweetsCount") ?? 0,
            Replies = Long(row, "repliesCount") ?? 0,
            Quotes = Long(row, "quotesCount") ?? 0,
            Views = Long(row, "viewsCount"),
        };
    }

    private static JsonElement Obj(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : default;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;

    private static long? Long(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)
            ? n : null;

    private static bool Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>A list of plain strings, or of objects holding the string in one of the given fields.</summary>
    private static List<string> Strings(JsonElement row, string list, params string[] fields) =>
        row.TryGetProperty(list, out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray()
                .Select(i => i.ValueKind == JsonValueKind.String ? i.GetString() : fields.Select(f => Str(i, f)).FirstOrDefault(s => s != null))
                .OfType<string>().Select(s => s.TrimStart('#', '@')).ToList()
            : [];

    /// <summary>Photo links, and a thumbnail for each video (videos are never downloaded).</summary>
    private static List<string> MediaUrls(JsonElement row)
    {
        var media = Obj(row, "media");
        var urls = new List<string>();
        if (media.ValueKind != JsonValueKind.Object) return urls;
        if (media.TryGetProperty("photos", out var photos) && photos.ValueKind == JsonValueKind.Array)
            urls.AddRange(photos.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.String ? p.GetString() : Str(p, "url") ?? Str(p, "mediaUrl")).OfType<string>());
        if (media.TryGetProperty("videos", out var videos) && videos.ValueKind == JsonValueKind.Array)
            urls.AddRange(videos.EnumerateArray().Select(v => Str(v, "thumbnailUrl")).OfType<string>());
        return urls;
    }
}
