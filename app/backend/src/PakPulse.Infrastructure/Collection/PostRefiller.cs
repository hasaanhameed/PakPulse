using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PakPulse.Core.Collection;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;

namespace PakPulse.Infrastructure.Collection;

/// <summary>What one refill did.</summary>
public sealed record RefillSummary(int Empty, int Filled, decimal CostUsd);

/// <summary>
/// Repairs posts that were collected without their text (lance_api's empty search results, seen 2026-12-19) and so were
/// dropped as "no_text": looks them up by link, fills in text, date, author and engagement, and sets them back to "new"
/// so cleaning, labelling and the rest pick them up. The raw copy in raw_posts is left as it was received.
/// </summary>
public class PostRefiller(PakPulseDbContext db, ApifyXCollector apify, IConfiguration config)
{
    public async Task<RefillSummary> RunAsync(long topicId, CancellationToken cancellationToken = default)
    {
        // X only: the empty search results are a lance_api quirk; YouTube comments always come with their text.
        var empty = await db.Posts
            .Where(p => p.TopicId == topicId && p.Platform == Platform.X && p.Status == PostStatus.Dropped && p.DropReason == "no_text" && p.Url != null)
            .ToListAsync(cancellationToken);
        // Recorded as a collecting step even when there is nothing to fill in, so the dashboard's timeline sees the run start.
        var run = new PipelineRun { TopicId = topicId, Stage = PipelineStage.Collect, StartedAt = DateTime.UtcNow, ItemsIn = empty.Count };
        db.PipelineRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        if (empty.Count == 0)
        {
            run.Status = PipelineStatus.Succeeded;
            run.ItemsOut = 0;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return new RefillSummary(0, 0, 0);
        }

        List<CollectedPost> found;
        decimal cost;
        try
        {
            (found, cost) = await apify.LookupAsync(empty.Select(p => p.Url!).ToList(), cancellationToken);
        }
        catch (Exception ex)
        {
            run.Status = PipelineStatus.Failed;
            run.Error = ex.Message;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        var byId = found.Where(p => p.Text.Length > 0).GroupBy(p => p.PlatformPostId).ToDictionary(g => g.Key, g => g.First());

        int filled = 0;
        foreach (var post in empty)
        {
            if (!byId.TryGetValue(post.PlatformPostId, out var c)) continue;
            post.Text = c.Text;
            post.PostedAt = c.PostedAt;
            post.AuthorPlatformId = c.AuthorPlatformId;
            post.AuthorHandle = c.AuthorHandle;
            post.AuthorDisplayName = c.AuthorDisplayName;
            post.AuthorFollowers = c.AuthorFollowers;
            post.IsReply = c.IsReply;
            post.IsQuote = c.IsQuote;
            post.ParentPlatformPostId = c.ParentPlatformPostId;
            post.ParentText = c.ParentText;
            post.Hashtags = [.. c.Hashtags];
            post.Mentions = [.. c.Mentions];
            post.MediaUrls = [.. c.MediaUrls];
            post.Likes = c.Likes; post.Reposts = c.Reposts; post.Replies = c.Replies; post.Quotes = c.Quotes; post.Views = c.Views;
            post.Status = PostStatus.New;   // cleaning, labelling and the rest take it from here
            post.DropReason = null;
            post.TextNormalised = null;
            post.TextHash = null;
            post.Language = null;
            post.KeywordHits = null;
            filled++;
        }

        if (cost > 0)
            db.SpendEntries.Add(new SpendEntry
            {
                PipelineRunId = run.Id,
                Service = SpendService.Apify,
                Units = found.Count,
                UnitType = "posts",
                CostUsd = cost,
                UsdToPkrRate = decimal.TryParse(config["Budget:UsdToPkrRate"], CultureInfo.InvariantCulture, out var rate) ? rate : 278m,
            });
        run.Status = PipelineStatus.Succeeded;
        run.ItemsOut = filled;
        run.FinishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new RefillSummary(empty.Count, filled, cost);
    }
}
