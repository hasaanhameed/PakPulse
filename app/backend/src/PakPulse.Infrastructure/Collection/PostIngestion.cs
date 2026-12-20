using Microsoft.EntityFrameworkCore;
using PakPulse.Core.Collection;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;

namespace PakPulse.Infrastructure.Collection;

/// <summary>How one batch went: what came in, and what was saved.</summary>
public sealed record IngestionResult(int Received, int Skipped, int NewPosts, int UpdatedPosts);

/// <summary>
/// Saves a batch of collected posts for one collection round:
/// - raw_posts: the untouched JSON, one row per post per round;
/// - posts: one row per real post. A post seen again is updated, never stored twice (D-016);
/// - post_metrics: the post's engagement numbers in this round.
/// </summary>
public class PostIngestion(PakPulseDbContext db)
{
    public async Task<IngestionResult> IngestAsync(
        CollectionRound round, Platform platform, RawSource source,
        IReadOnlyList<CollectedPost> collected, CancellationToken cancellationToken = default)
    {
        // The same post can come back twice in one batch (e.g. it matched two keywords). Keep the first.
        var batch = collected.DistinctBy(p => p.PlatformPostId).ToList();
        var ids = batch.Select(p => p.PlatformPostId).ToList();

        // Posts already saved in this round (from an earlier batch) are skipped,
        // so a round holds each post once and running a batch again changes nothing.
        var alreadyInRound = await db.RawPosts
            .Where(r => r.CollectionRoundId == round.Id && r.Platform == platform && ids.Contains(r.PlatformPostId))
            .Select(r => r.PlatformPostId)
            .ToHashSetAsync(cancellationToken);

        // Posts saved in an earlier round: these get their numbers updated.
        var existing = await db.Posts
            .Where(p => p.TopicId == round.TopicId && p.Platform == platform && ids.Contains(p.PlatformPostId))
            .ToDictionaryAsync(p => p.PlatformPostId, cancellationToken);

        int newPosts = 0, updatedPosts = 0;

        foreach (var item in batch.Where(p => !alreadyInRound.Contains(p.PlatformPostId)))
        {
            existing.TryGetValue(item.PlatformPostId, out var known);
            // An empty shell (no text: the scraper failed to fetch it) says nothing about a post we already have.
            // Saving it would zero the post's likes and write a round of zero metrics, so it is skipped.
            if (known != null && item.Text.Length == 0) continue;

            var raw = new RawPost
            {
                CollectionRoundId = round.Id,
                Source = source,
                Platform = platform,
                PlatformPostId = item.PlatformPostId,
                Payload = item.RawJson,
            };
            db.RawPosts.Add(raw);

            Post post;
            if (known != null)
            {
                post = known;
                if (post.Text.Length == 0)
                {
                    // First saved without text (dropped as no_text): this round brought it, so fill it in and process it.
                    FillIn(post, item);
                }
                // Otherwise text is not touched: the post may already be cleaned and labelled.
                post.AuthorFollowers = item.AuthorFollowers ?? post.AuthorFollowers;
                SetEngagement(post, item);
                updatedPosts++;
            }
            else
            {
                post = NewPost(round, platform, item);
                db.Posts.Add(post);
                newPosts++;
            }

            post.LastSeenRoundId = round.Id;
            post.LatestRawPost = raw;   // EF saves the raw post first, then fills in its id here.

            db.PostMetrics.Add(new PostMetric
            {
                Post = post,
                CollectionRoundId = round.Id,
                Likes = item.Likes,
                Reposts = item.Reposts,
                Replies = item.Replies,
                Quotes = item.Quotes,
                Views = item.Views,
            });
        }

        // One SaveChanges is one database transaction: the whole batch is saved, or none of it.
        await db.SaveChangesAsync(cancellationToken);

        return new IngestionResult(collected.Count, collected.Count - newPosts - updatedPosts, newPosts, updatedPosts);
    }

    private static Post NewPost(CollectionRound round, Platform platform, CollectedPost item)
    {
        var post = new Post
        {
            TopicId = round.TopicId,
            Platform = platform,
            PlatformPostId = item.PlatformPostId,
            Url = item.Url,
            PostedAt = item.PostedAt,
            Text = item.Text,
            AuthorPlatformId = item.AuthorPlatformId,
            AuthorHandle = item.AuthorHandle,
            AuthorDisplayName = item.AuthorDisplayName,
            AuthorFollowers = item.AuthorFollowers,
            ParentPlatformPostId = item.ParentPlatformPostId,
            ParentText = item.ParentText,
            IsReply = item.IsReply,
            IsQuote = item.IsQuote,
            Hashtags = [.. item.Hashtags],
            Mentions = [.. item.Mentions],
            MediaUrls = [.. item.MediaUrls],
            FirstSeenRoundId = round.Id,
        };
        SetEngagement(post, item);
        return post;
    }

    private static void FillIn(Post post, CollectedPost item)
    {
        post.Text = item.Text;
        post.Url ??= item.Url;
        post.PostedAt ??= item.PostedAt;
        post.AuthorPlatformId ??= item.AuthorPlatformId;
        post.AuthorHandle ??= item.AuthorHandle;
        post.AuthorDisplayName ??= item.AuthorDisplayName;
        post.IsReply = item.IsReply;
        post.IsQuote = item.IsQuote;
        post.ParentPlatformPostId = item.ParentPlatformPostId;
        post.ParentText = item.ParentText;
        post.Hashtags = [.. item.Hashtags];
        post.Mentions = [.. item.Mentions];
        post.MediaUrls = [.. item.MediaUrls];
        post.Status = PostStatus.New;
        post.DropReason = null;
        post.TextNormalised = null;
        post.TextHash = null;
        post.Language = null;
        post.KeywordHits = null;
    }

    private static void SetEngagement(Post post, CollectedPost item)
    {
        post.Likes = item.Likes;
        post.Reposts = item.Reposts;
        post.Replies = item.Replies;
        post.Quotes = item.Quotes;
        post.Views = item.Views;
    }
}
