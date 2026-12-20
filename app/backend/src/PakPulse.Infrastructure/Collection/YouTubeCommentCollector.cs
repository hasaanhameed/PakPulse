using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PakPulse.Core.Algorithms;
using PakPulse.Core.Collection;
using PakPulse.Core.Enums;

namespace PakPulse.Infrastructure.Collection;

/// <summary>Settings from the "YouTube" section of configuration. ApiKey comes from user secrets ("YouTube:ApiKey").</summary>
public class YouTubeOptions
{
    /// <summary>A YouTube Data API v3 key from Google Cloud. Empty: YouTube is skipped and only X is collected.</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>Keyword searches per round. Each costs 100 of the free 10,000 daily quota units, so keywords are grouped.</summary>
    public int MaxSearches { get; set; } = 3;

    /// <summary>Videos whose comments are fetched per round: the ones with the most comments.</summary>
    public int MaxVideos { get; set; } = 10;

    /// <summary>Most comments per video, replies included (one page, 1 quota unit).</summary>
    public int MaxCommentsPerVideo { get; set; } = 30;

    /// <summary>Only videos published in the last this many days.</summary>
    public int DaysBack { get; set; } = 7;

    /// <summary>Search results are biased towards this country (ISO code).</summary>
    public string RegionCode { get; set; } = "PK";
}

/// <summary>
/// Collects YouTube comments through the official YouTube Data API v3 (D-030; free, no scraping, D-001).
/// 1. Finds recent videos: a keyword search (keywords grouped with YouTube's "|" OR operator) and the uploads of the
///    topic's YouTube channels, keeping only channel videos whose title or description mentions a keyword (KMP).
/// 2. Picks the videos with the most comments with the min-heap top-K (DAA).
/// 3. Fetches each video's most relevant comments with their replies.
/// Each comment becomes one post. The video's title and channel go in ParentText, so the AI labels the comment in context.
/// </summary>
public class YouTubeCommentCollector(HttpClient http, IOptions<YouTubeOptions> options, ILogger<YouTubeCommentCollector> logger)
    : ISourceCollector
{
    public Platform Platform => Platform.Youtube;
    public RawSource Source => RawSource.YoutubeApi;

    private sealed record Video(string Id, string Title, string Channel, DateTime? PublishedAt, long CommentCount);

    public async Task<CollectionResult> CollectAsync(CollectionRequest request, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ApiKey))
        {
            logger.LogInformation("No YouTube:ApiKey set: YouTube skipped");
            return new CollectionResult();
        }
        var keywords = request.Keywords.Select(k => k.Trim()).Where(k => k.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var channels = request.AccountHandles.Select(h => h.Trim()).Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (keywords.Count + channels.Count == 0) return new CollectionResult();

        var since = DateTime.UtcNow.AddDays(-o.DaysBack);
        var candidates = new HashSet<string>();

        foreach (var query in GroupKeywords(keywords, o.MaxSearches))
            candidates.UnionWith(await SearchAsync(query, since, o, cancellationToken));

        var matchers = keywords.Select(k => k.TrimStart('#').ToLowerInvariant()).Where(k => k.Length > 0)
            .Distinct().Select(k => new KmpMatcher(k)).ToList();
        foreach (var channel in channels)
            candidates.UnionWith(await ChannelVideosAsync(channel, since, matchers, cancellationToken));

        var videos = await VideoDetailsAsync(candidates.ToList(), cancellationToken);
        var chosen = TopK.Select(videos.Where(v => v.CommentCount > 0 && (v.PublishedAt ?? DateTime.MinValue) >= since),
            o.MaxVideos, v => v.CommentCount);
        logger.LogInformation("YouTube: {Candidates} videos found, comments from {Chosen}", candidates.Count, chosen.Count);

        var posts = new List<CollectedPost>();
        foreach (var video in chosen)
            posts.AddRange(await CommentsAsync(video, o.MaxCommentsPerVideo, cancellationToken));
        return new CollectionResult { Posts = posts, CostUsd = 0m };   // the API is free within its daily quota
    }

    /// <summary>
    /// Spreads the keywords over at most maxSearches queries, joined with " | " (OR). Each keyword is quoted: unquoted,
    /// YouTube reads "Pakistan Air Force | PAF pilots" as Pakistan AND Air AND (Force OR PAF) AND pilots, and a group
    /// of ten keywords then matched nothing (seen 2026-12-20).
    /// </summary>
    private static IEnumerable<string> GroupKeywords(List<string> keywords, int maxSearches)
    {
        int groups = Math.Clamp(maxSearches, 1, Math.Max(1, keywords.Count));
        return Enumerable.Range(0, groups)
            .Select(g => keywords.Where((_, i) => i % groups == g).Select(k => $"\"{k.TrimStart('#').Replace("\"", "")}\""))
            .Select(g => string.Join(" | ", g))
            .Where(q => q.Length > 0);
    }

    private async Task<List<string>> SearchAsync(string query, DateTime since, YouTubeOptions o, CancellationToken ct)
    {
        var doc = await GetAsync("search", new()
        {
            ["part"] = "id", ["type"] = "video", ["q"] = query, ["order"] = "relevance", ["maxResults"] = "50",
            ["publishedAfter"] = since.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), ["regionCode"] = o.RegionCode,
        }, ct);
        return doc == null ? [] : Items(doc).Select(i => Str(i, "id", "videoId")).OfType<string>().ToList();
    }

    /// <summary>
    /// A channel's recent uploads that mention a keyword. The channel is a handle ("@GeoNews" or "GeoNews") or a channel id ("UC...").
    /// News channels upload on every subject, so videos that mention none of the topic's keywords are left out.
    /// </summary>
    private async Task<List<string>> ChannelVideosAsync(string channel, DateTime since, List<KmpMatcher> matchers, CancellationToken ct)
    {
        bool isId = channel.StartsWith("UC", StringComparison.Ordinal) && channel.Length == 24;
        var ch = await GetAsync("channels", new()
        {
            ["part"] = "contentDetails", [isId ? "id" : "forHandle"] = isId ? channel : "@" + channel.TrimStart('@'),
        }, ct);
        var uploads = ch == null ? null : Items(ch).Select(i => Str(i, "contentDetails", "relatedPlaylists", "uploads")).FirstOrDefault(u => u != null);
        if (uploads == null)
        {
            logger.LogWarning("YouTube channel {Channel} not found", channel);
            return [];
        }

        var list = await GetAsync("playlistItems", new() { ["part"] = "snippet,contentDetails", ["playlistId"] = uploads, ["maxResults"] = "50" }, ct);
        if (list == null) return [];
        return Items(list)
            .Where(i => Date(Str(i, "contentDetails", "videoPublishedAt")) is { } d && d >= since)
            .Where(i => matchers.Count == 0 || Mentions(matchers, $"{Str(i, "snippet", "title")} {Str(i, "snippet", "description")}"))
            .Select(i => Str(i, "contentDetails", "videoId")).OfType<string>().ToList();
    }

    private static bool Mentions(List<KmpMatcher> matchers, string text)
    {
        var lower = text.ToLowerInvariant();
        return matchers.Any(m => m.FindAll(lower).Count > 0);
    }

    /// <summary>Title, channel, date and comment count for each video, 50 ids per call (1 quota unit each).</summary>
    private async Task<List<Video>> VideoDetailsAsync(List<string> ids, CancellationToken ct)
    {
        var videos = new List<Video>();
        foreach (var batch in ids.Chunk(50))
        {
            var doc = await GetAsync("videos", new() { ["part"] = "snippet,statistics", ["id"] = string.Join(",", batch) }, ct);
            if (doc == null) continue;
            videos.AddRange(Items(doc).Select(i => new Video(
                Str(i, "id") ?? "",
                Str(i, "snippet", "title") ?? "",
                Str(i, "snippet", "channelTitle") ?? "",
                Date(Str(i, "snippet", "publishedAt")),
                long.TryParse(Str(i, "statistics", "commentCount"), out var c) ? c : 0)));   // missing when comments are off
        }
        return videos.Where(v => v.Id.Length > 0).ToList();
    }

    /// <summary>The video's most relevant comment threads, each top-level comment followed by its replies, up to max in all.</summary>
    private async Task<List<CollectedPost>> CommentsAsync(Video video, int max, CancellationToken ct)
    {
        var doc = await GetAsync("commentThreads", new()
        {
            ["part"] = "snippet,replies", ["videoId"] = video.Id, ["order"] = "relevance", ["textFormat"] = "plainText",
            ["maxResults"] = Math.Clamp(max, 1, 100).ToString(CultureInfo.InvariantCulture),
        }, ct);
        if (doc == null) return [];

        var context = $"YouTube video \"{video.Title}\" from the channel {video.Channel}";
        var posts = new List<CollectedPost>();
        foreach (var thread in Items(doc))
        {
            if (posts.Count >= max) break;
            if (!thread.TryGetProperty("snippet", out var ts) || !ts.TryGetProperty("topLevelComment", out var top)) continue;
            var parent = ToPost(top, thread.GetRawText(), video, video.Id, context, isReply: false,
                replies: Long(ts, "totalReplyCount"));
            if (parent == null) continue;
            posts.Add(parent);

            if (!thread.TryGetProperty("replies", out var r) || !r.TryGetProperty("comments", out var replies)) continue;
            foreach (var reply in replies.EnumerateArray())
            {
                if (posts.Count >= max) break;
                var post = ToPost(reply, reply.GetRawText(), video, parent.PlatformPostId,
                    $"{context}. Replying to the comment: \"{Shorten(parent.Text, 300)}\"", isReply: true, replies: 0);
                if (post != null) posts.Add(post);
            }
        }
        return posts;
    }

    private static CollectedPost? ToPost(JsonElement comment, string rawJson, Video video, string parentId, string context, bool isReply, long replies)
    {
        var id = Str(comment, "id");
        if (id == null || !comment.TryGetProperty("snippet", out var s)) return null;
        var text = Str(s, "textOriginal") ?? Str(s, "textDisplay") ?? "";
        var author = Str(s, "authorDisplayName")?.TrimStart('@');
        return new CollectedPost
        {
            PlatformPostId = id,
            RawJson = rawJson,
            Url = $"https://www.youtube.com/watch?v={video.Id}&lc={id}",
            PostedAt = Date(Str(s, "publishedAt")),
            Text = text,
            AuthorPlatformId = Str(s, "authorChannelId", "value"),
            AuthorHandle = author,
            AuthorDisplayName = author,
            ParentPlatformPostId = parentId,
            ParentText = context,
            IsReply = isReply,
            Hashtags = Hashtag.Matches(text).Select(m => m.Groups[1].Value).Distinct().ToList(),
            Likes = Long(s, "likeCount"),
            Replies = replies,
        };
    }

    private static readonly Regex Hashtag = new(@"#(\w+)", RegexOptions.Compiled);

    /// <summary>
    /// Calls the API. Returns null for errors that only affect one item (comments turned off, a video or channel gone),
    /// and throws for errors that affect the whole round (bad key, daily quota used up).
    /// </summary>
    private async Task<JsonDocument?> GetAsync(string resource, Dictionary<string, string> query, CancellationToken ct)
    {
        query["key"] = options.Value.ApiKey;
        var url = resource + "?" + string.Join("&", query.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}"));
        using var response = await http.GetAsync(url, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (response.IsSuccessStatusCode) return JsonDocument.Parse(body);

        var reason = ErrorReason(body);
        if (reason is "quotaExceeded" or "dailyLimitExceeded" or "rateLimitExceeded")
            throw new CollectionFailedException("YouTube's free daily quota is used up. It resets at midnight Pacific time.", 0m);
        // A bad key comes back as 400 "API_KEY_INVALID"; a key whose project hasn't enabled the API as 403 "accessNotConfigured".
        if (reason is "keyInvalid" or "accessNotConfigured" or "ipRefererBlocked"
            || body.Contains("API_KEY_INVALID", StringComparison.Ordinal) || body.Contains("SERVICE_DISABLED", StringComparison.Ordinal))
            throw new CollectionFailedException(
                $"The YouTube API refused the key ({reason ?? response.StatusCode.ToString()}). Check YouTube:ApiKey and that the YouTube Data API v3 is enabled for it.", 0m);

        logger.LogWarning("YouTube {Resource} skipped: {Status} {Reason}", resource, (int)response.StatusCode, reason);
        return null;
    }

    private static string? ErrorReason(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var errors = doc.RootElement.GetProperty("error").GetProperty("errors");
            return errors.GetArrayLength() > 0 ? Str(errors[0], "reason") : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    private static IEnumerable<JsonElement> Items(JsonDocument doc) =>
        doc.RootElement.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : [];

    private static string? Str(JsonElement e, params string[] path)
    {
        foreach (var p in path)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        return e.ValueKind == JsonValueKind.String ? e.GetString() : e.ValueKind == JsonValueKind.Number ? e.GetRawText() : null;
    }

    private static long Long(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;

    private static DateTime? Date(string? s) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max] + "…";
}
