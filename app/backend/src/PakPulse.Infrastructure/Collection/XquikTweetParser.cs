using System.Globalization;
using System.Text.Json;
using PakPulse.Core.Collection;

namespace PakPulse.Infrastructure.Collection;

/// <summary>
/// Turns one row of the xquik/x-tweet-scraper Apify actor's output (its default "legacy" shape)
/// into the common post format. The mock data uses the same shape, so this code runs on both.
/// The field names were checked against a real run on 2026-12-19 (20 tweets, all parsed).
/// </summary>
public static class XquikTweetParser
{
    /// <summary>
    /// Returns null for rows that are not posts we keep: retweets (D-007, counted in the original's
    /// retweetCount instead) and the actor's diagnostic rows.
    /// </summary>
    public static CollectedPost? Parse(JsonElement row)
    {
        if (Bool(row, "isRetweet") || row.TryGetProperty("resultType", out _) || Str(row, "id") is not { } id)
            return null;

        var author = row.TryGetProperty("author", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
        var quoted = row.TryGetProperty("quoted_tweet", out var q) && q.ValueKind == JsonValueKind.Object ? q : default;
        var isQuote = Bool(row, "isQuoteStatus");

        return new CollectedPost
        {
            PlatformPostId = id,
            RawJson = row.GetRawText(),
            Url = Str(row, "url"),
            PostedAt = ParseDate(Str(row, "createdAt")),
            Text = Str(row, "text") ?? "",
            AuthorPlatformId = Str(author, "id"),
            AuthorHandle = Str(author, "username"),
            AuthorDisplayName = Str(author, "name"),
            AuthorFollowers = Long(author, "followers"),
            IsReply = Bool(row, "isReply"),
            IsQuote = isQuote,
            ParentPlatformPostId = Str(row, "inReplyToId") ?? (isQuote ? Str(quoted, "id") : null),
            ParentText = isQuote ? Str(quoted, "text") : null,   // replies don't carry the parent's text
            Hashtags = EntityList(row, "hashtags", "text"),
            Mentions = EntityList(row, "user_mentions", "screen_name"),
            MediaUrls = MediaUrls(row),
            Likes = Long(row, "likeCount") ?? 0,
            Reposts = Long(row, "retweetCount") ?? 0,
            Replies = Long(row, "replyCount") ?? 0,
            Quotes = Long(row, "quoteCount") ?? 0,
            Views = Long(row, "viewCount"),
        };
    }

    /// <summary>X's date format, e.g. "Tue Mar 21 20:50:14 +0000 2006". Returned as UTC.</summary>
    internal static DateTime? ParseDate(string? value)
    {
        if (value is null) return null;
        string[] formats = ["ddd MMM dd HH:mm:ss zzz yyyy", "ddd MMM d HH:mm:ss zzz yyyy"];
        if (DateTimeOffset.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var x)
            || DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out x))
            return x.UtcDateTime;
        return null;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null,
            }
            : null;

    private static long? Long(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)
            ? n
            : null;

    private static bool Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    // entities.hashtags[].text, entities.user_mentions[].screen_name
    private static List<string> EntityList(JsonElement row, string list, string field) =>
        row.TryGetProperty("entities", out var ent) && ent.ValueKind == JsonValueKind.Object
            && ent.TryGetProperty(list, out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Select(i => Str(i, field)).OfType<string>().ToList()
            : [];

    private static List<string> MediaUrls(JsonElement row) =>
        row.TryGetProperty("media", out var media) && media.ValueKind == JsonValueKind.Array
            // Real rows (checked 2026-12-19) have the image in "mediaUrl"; "url" is only a t.co short link.
            ? media.EnumerateArray().Select(m => Str(m, "mediaUrl") ?? Str(m, "media_url_https") ?? Str(m, "url")).OfType<string>().ToList()
            : [];
}
