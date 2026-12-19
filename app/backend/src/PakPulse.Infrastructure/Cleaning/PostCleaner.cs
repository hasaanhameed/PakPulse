using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PakPulse.Core.Algorithms;
using PakPulse.Core.Cleaning;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;

namespace PakPulse.Infrastructure.Cleaning;

/// <summary>What one cleaning run did.</summary>
public sealed record CleaningSummary(int Processed, int Clean, int DroppedNoText, int DroppedNearCopy, Dictionary<Language, int> Languages);

/// <summary>
/// Cleans a topic's new posts (status "new") and tags their language:
/// - normalises the text and stores its hash;
/// - counts keyword mentions with KMP (a relevance signal; it does not drop posts, the LLM judges off-topic);
/// - drops posts with no text left, and near-copies found with Rabin-Karp fingerprints. The earliest copy
///   is kept and the others get drop_reason "near_copy:&lt;kept post id&gt;", so they are counted but never analysed twice.
/// Every other new post becomes "clean". Runs again only on posts that are still "new".
/// </summary>
public class PostCleaner(PakPulseDbContext db)
{
    public async Task<CleaningSummary> RunAsync(long topicId, CancellationToken cancellationToken = default)
    {
        if (!await db.Topics.AnyAsync(t => t.Id == topicId, cancellationToken))
            throw new KeyNotFoundException($"Topic {topicId} not found.");

        var keywords = await db.TopicKeywords.Where(k => k.TopicId == topicId).Select(k => k.Keyword).ToListAsync(cancellationToken);
        var matchers = keywords.Select(TextNormaliser.Normalise).Where(k => k.Length > 0).Distinct()
            .Select(k => new KmpMatcher(k)).ToList();

        var run = new PipelineRun { TopicId = topicId, Stage = PipelineStage.Clean, StartedAt = DateTime.UtcNow };
        db.PipelineRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var fresh = await db.Posts.Where(p => p.TopicId == topicId && p.Status == PostStatus.New).ToListAsync(cancellationToken);
            int noText = 0;

            foreach (var post in fresh)
            {
                var normalised = TextNormaliser.Normalise(post.Text);
                post.TextNormalised = normalised;
                post.TextHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalised)));
                post.Language = LanguageDetector.Detect(normalised);
                post.KeywordHits = matchers.Sum(m => m.FindAll(normalised).Count);

                if (normalised.Length == 0)
                {
                    post.Status = PostStatus.Dropped;
                    post.DropReason = "no_text";
                    noText++;
                }
            }

            int nearCopies = await DropNearCopiesAsync(topicId, fresh.Where(p => p.Status == PostStatus.New).ToList(), cancellationToken);

            foreach (var post in fresh.Where(p => p.Status == PostStatus.New))
                post.Status = PostStatus.Clean;

            int clean = fresh.Count(p => p.Status == PostStatus.Clean);
            run.Status = PipelineStatus.Succeeded;
            run.ItemsIn = fresh.Count;
            run.ItemsOut = clean;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            var languages = fresh.Where(p => p.Status == PostStatus.Clean)
                .GroupBy(p => p.Language ?? Language.Other).ToDictionary(g => g.Key, g => g.Count());
            return new CleaningSummary(fresh.Count, clean, noText, nearCopies, languages);
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();   // nothing from the failed run is saved
            db.Attach(run);
            run.Status = PipelineStatus.Failed;
            run.Error = ex.Message;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Compares the new posts with each other and with the topic's clean posts. Within each group of
    /// near-copies the earliest post is kept; new posts that are later copies are dropped.
    /// </summary>
    private async Task<int> DropNearCopiesAsync(long topicId, List<Post> fresh, CancellationToken cancellationToken)
    {
        var earlier = await db.Posts
            .Where(p => p.TopicId == topicId && p.Status == PostStatus.Clean && p.TextNormalised != null && p.TextNormalised != "")
            .Select(p => new { p.Id, p.PostedAt, Text = p.TextNormalised! })
            .ToListAsync(cancellationToken);

        // Everything to compare, earliest first, so a lower index always means an earlier post.
        var items = earlier.Select(p => (p.Id, p.PostedAt, p.Text, Post: (Post?)null))
            .Concat(fresh.Select(p => (p.Id, p.PostedAt, Text: p.TextNormalised!, Post: (Post?)p)))
            .OrderBy(x => x.PostedAt ?? DateTime.MaxValue).ThenBy(x => x.Id)
            .ToList();

        var pairs = CopyPasteDetector.FindNearCopies(items.Select(x => x.Text).ToList());

        // Group the pairs (A~B and B~C put A, B and C in one group); each group's root is its earliest post.
        var parent = Enumerable.Range(0, items.Count).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        foreach (var pair in pairs)
        {
            int a = Root(pair.First), b = Root(pair.Second);
            if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
        }

        int dropped = 0;
        for (int i = 0; i < items.Count; i++)
        {
            int root = Root(i);
            if (root == i || items[i].Post is not { } post) continue;
            post.Status = PostStatus.Dropped;
            post.DropReason = $"near_copy:{items[root].Id}";
            dropped++;
        }
        return dropped;
    }
}
