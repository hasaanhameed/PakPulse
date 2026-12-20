using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.ML;
using Microsoft.ML.Data;
using PakPulse.Core.Algorithms;
using PakPulse.Core.Embeddings;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Core.Labelling;
using PakPulse.Core.Narratives;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Llm;

namespace PakPulse.Infrastructure.Narratives;

/// <summary>Settings from the "Narratives" section of configuration.</summary>
public class NarrativeOptions
{
    /// <summary>The number of groups is chosen between these by the best silhouette score.</summary>
    public int MinClusters { get; set; } = 6;
    public int MaxClusters { get; set; } = 14;

    /// <summary>Groups smaller than this are not shown as narratives; their posts stay ungrouped.</summary>
    public int MinNarrativePosts { get; set; } = 8;

    /// <summary>How many most-engaged posts are marked as each narrative's examples (picked with the top-K heap).</summary>
    public int RepresentativePosts { get; set; } = 5;

    /// <summary>How many of the most typical posts are shown to the model to name a narrative.</summary>
    public int NamingExamples { get; set; } = 8;

    /// <summary>The silhouette score is measured on a random sample this big, to stay fast with thousands of posts.</summary>
    public int SilhouetteSample { get; set; } = 800;
}

/// <summary>What one narratives run did.</summary>
public sealed record NarrativeSummary(int Posts, int ClustersTried, int ChosenClusters, double Silhouette, int Narratives, int Ungrouped, List<string> Titles);

/// <summary>
/// Groups a topic's clean, embedded posts into narratives and replaces the topic's previous narratives:
/// 1. takes each language's average out of the embeddings (VectorMath.CentreByGroup), so posts group by meaning, not language;
/// 2. runs k-means (ML.NET) for MinClusters..MaxClusters groups and keeps the one with the best silhouette score;
/// 3. drops groups smaller than MinNarrativePosts;
/// 4. marks each narrative's most-engaged posts with the DAA top-K heap, and names it with the stronger LLM from its most typical posts;
/// 5. works out each narrative's share of posts in the latest and previous collection rounds, and its growth.
/// </summary>
public class NarrativeBuilder(PakPulseDbContext db, ILlmClient llm, IOptions<LlmOptions> llmOptions, IOptions<NarrativeOptions> options, IConfiguration config)
{
    private const float EmergingGrowth = 1.5f;   // a narrative whose share grows by half or more is flagged as emerging

    public async Task<NarrativeSummary> RunAsync(long topicId, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        var topic = await db.Topics.SingleOrDefaultAsync(t => t.Id == topicId, cancellationToken)
            ?? throw new KeyNotFoundException($"Topic {topicId} not found.");

        var posts = await db.Posts
            .Where(p => p.TopicId == topicId && p.Status == PostStatus.Clean && p.Embedding != null)
            .Where(p => !p.Labels.Any(l => l.IsCurrent && l.Stance == Stance.OffTopic))   // off-topic posts are noise, not a narrative
            .OrderBy(p => p.Id)   // fixed order, so the same posts always give the same narratives
            .Select(p => new Item(p.Id, p.Text, p.Language ?? Language.Other, p.Likes + p.Reposts + p.Replies + p.Quotes, p.Embedding!.Embedding))
            .ToListAsync(cancellationToken);
        // Small topics get fewer groups: each group needs MinNarrativePosts posts, and at least two groups are needed.
        int maxK = Math.Min(o.MaxClusters, posts.Count / o.MinNarrativePosts);
        int minK = Math.Min(o.MinClusters, maxK);
        var run = new PipelineRun { TopicId = topicId, Stage = PipelineStage.Narratives, StartedAt = DateTime.UtcNow, ItemsIn = posts.Count };
        db.PipelineRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            if (maxK < 2)
                throw new InvalidOperationException($"Only {posts.Count} posts: too few to find narratives (at least {2 * o.MinNarrativePosts} needed). Collect another round.");

            // 1-2. Group
            var vectors = VectorMath.CentreByGroup(posts.Select(p => p.Vector).ToList(), posts.Select(p => p.Language).ToList());
            var (labels, k, silhouette) = BestKMeans(vectors, minK, maxK, o.SilhouetteSample);

            // 3. Keep the groups that are big enough
            var groups = Enumerable.Range(0, posts.Count).GroupBy(i => labels[i])
                .Where(g => g.Count() >= o.MinNarrativePosts)
                .OrderByDescending(g => g.Count())
                .Select(g => g.ToList())
                .ToList();

            // 5. Shares per round, from which rounds each post was seen in (post_metrics)
            // Test rounds (~100 posts) are samples, so comparing with them would fake growth: only full rounds count.
            var rounds = await db.CollectionRounds
                .Where(r => r.TopicId == topicId && r.Status == RoundStatus.Completed
                            && !db.PipelineRuns.Any(p => p.CollectionRoundId == r.Id && p.IsTestRun))
                .OrderByDescending(r => r.RoundNumber).Select(r => r.Id).Take(2).ToListAsync(cancellationToken);
            var ids = posts.Select(p => p.Id).ToList();
            var seenIn = (await db.PostMetrics.Where(m => ids.Contains(m.PostId) && rounds.Contains(m.CollectionRoundId))
                    .Select(m => new { m.PostId, m.CollectionRoundId }).ToListAsync(cancellationToken))
                .ToLookup(m => m.CollectionRoundId, m => m.PostId);
            float? Share(int roundIndex, List<int> group)
            {
                if (roundIndex >= rounds.Count) return null;
                var inRound = seenIn[rounds[roundIndex]].ToHashSet();
                return inRound.Count == 0 ? null : (float)group.Count(i => inRound.Contains(posts[i].Id)) / inRound.Count;
            }

            // 4. Name each narrative and pick its example posts
            var narratives = new List<Narrative>();
            foreach (var group in groups)
            {
                var centroid = VectorMath.Centroid(group.Select(i => vectors[i]));
                var similarity = group.ToDictionary(i => i, i => VectorMath.Dot(vectors[i], centroid));
                var typical = TopK.Select(group, o.NamingExamples, i => similarity[i]);
                var mostEngaged = TopK.Select(group, o.RepresentativePosts, i => posts[i].Engagement).ToHashSet();

                var result = await llm.CompleteJsonAsync(new LlmRequest(
                    NarrativePrompt.SystemPrompt(topic.Name, topic.Description),
                    NarrativePrompt.UserPrompt(group.Count, typical.Select(i => posts[i].Text)),
                    NarrativePrompt.SchemaName, NarrativePrompt.Schema, Strong: true), cancellationToken);
                var name = NarrativePrompt.Parse(result.Json);
                AddSpend(run, result);

                float? latest = Share(0, group), previous = Share(1, group);
                float? growth = latest is { } l && previous is > 0 ? l / previous : null;
                narratives.Add(new Narrative
                {
                    TopicId = topicId,
                    PipelineRunId = run.Id,
                    Title = name.Title.Trim(),
                    Summary = name.Summary.Trim(),
                    PostCount = group.Count,
                    ShareLatestRound = latest,
                    SharePreviousRound = previous,
                    GrowthScore = growth,
                    IsEmerging = growth >= EmergingGrowth || (previous == 0 && latest > 0),
                    NarrativePosts = group.Select(i => new NarrativePost
                    {
                        PostId = posts[i].Id,
                        Similarity = similarity[i],
                        IsRepresentative = mostEngaged.Contains(i),
                    }).ToList(),
                });
            }

            // Replace the topic's old narratives with the new ones, all in one transaction.
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Narratives.Where(n => n.TopicId == topicId).ExecuteDeleteAsync(cancellationToken);
            db.Narratives.AddRange(narratives);
            run.Status = PipelineStatus.Succeeded;
            run.ItemsOut = groups.Sum(g => g.Count);
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new NarrativeSummary(posts.Count, maxK - minK + 1, k, Math.Round(silhouette, 3), narratives.Count,
                posts.Count - groups.Sum(g => g.Count), narratives.Select(n => $"{n.Title} ({n.PostCount})").ToList());
        }
        catch (Exception ex)
        {
            // Naming calls already paid for: only this step's unsaved ones. In a full pipeline the context also tracks
            // earlier steps' saved spend entries; re-adding those (and the runs they point to) broke the save with a
            // duplicate key and left this step "running" (seen 2026-12-20).
            var spend = db.ChangeTracker.Entries<SpendEntry>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
            db.ChangeTracker.Clear();
            db.Attach(run);
            db.SpendEntries.AddRange(spend.Select(e => { e.Id = 0; return e; }));
            run.Status = PipelineStatus.Failed;
            run.Error = ex.Message;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    private sealed record Item(long Id, string Text, Language Language, long Engagement, float[] Vector);

    private sealed class Row { public float[] Features { get; set; } = []; }
    private sealed class Prediction { public uint PredictedLabel { get; set; } }

    /// <summary>Runs k-means for each k and keeps the clustering with the best silhouette score.</summary>
    private static (int[] Labels, int K, double Silhouette) BestKMeans(float[][] vectors, int minK, int maxK, int silhouetteSample)
    {
        var ml = new MLContext(seed: 42);   // fixed seed: the same posts give the same narratives
        var schema = SchemaDefinition.Create(typeof(Row));
        schema[nameof(Row.Features)].ColumnType = new VectorDataViewType(NumberDataViewType.Single, vectors[0].Length);
        var data = ml.Data.LoadFromEnumerable(vectors.Select(v => new Row { Features = v }), schema);

        var random = new Random(42);   // fixed seed, like the k-means: same posts, same result
        var sample = Enumerable.Range(0, vectors.Length).OrderBy(_ => random.Next()).Take(silhouetteSample).ToArray();
        var distance = new float[sample.Length, sample.Length];
        for (int a = 0; a < sample.Length; a++)
            for (int b = 0; b < sample.Length; b++)
                distance[a, b] = 1 - VectorMath.Dot(vectors[sample[a]], vectors[sample[b]]);

        (int[] Labels, int K, double Silhouette) best = ([], 0, double.MinValue);
        for (int k = minK; k <= Math.Min(maxK, vectors.Length - 1); k++)
        {
            var model = ml.Clustering.Trainers.KMeans(nameof(Row.Features), numberOfClusters: k).Fit(data);
            var labels = ml.Data.CreateEnumerable<Prediction>(model.Transform(data), reuseRowObject: false)
                .Select(p => (int)p.PredictedLabel - 1).ToArray();
            double s = Silhouette(sample, labels, distance);
            if (s > best.Silhouette) best = (labels, k, s);
        }
        return best;
    }

    /// <summary>
    /// Silhouette: for each post, (b - a) / max(a, b), where a is its average distance to its own group and b to the nearest
    /// other group. Near 1 = well separated, near 0 = groups overlap. Averaged over the sample.
    /// </summary>
    private static double Silhouette(int[] sample, int[] labels, float[,] distance)
    {
        double total = 0;
        for (int a = 0; a < sample.Length; a++)
        {
            var byGroup = new Dictionary<int, (double Sum, int Count)>();
            for (int b = 0; b < sample.Length; b++)
            {
                if (a == b) continue;
                var g = labels[sample[b]];
                var (sum, count) = byGroup.GetValueOrDefault(g);
                byGroup[g] = (sum + distance[a, b], count + 1);
            }
            var own = labels[sample[a]];
            if (!byGroup.TryGetValue(own, out var mine) || byGroup.Count < 2) continue;
            double inside = mine.Sum / mine.Count;
            double nearest = byGroup.Where(x => x.Key != own).Min(x => x.Value.Sum / x.Value.Count);
            total += (nearest - inside) / Math.Max(inside, nearest);
        }
        return total / sample.Length;
    }

    private void AddSpend(PipelineRun run, LlmResult result) => db.SpendEntries.Add(new SpendEntry
    {
        PipelineRunId = run.Id,
        Service = SpendService.LlmBrief,   // the stronger model's spend: narratives and the brief
        Units = result.InputTokens + result.OutputTokens,
        UnitType = "tokens",
        CostUsd = llmOptions.Value.EstimateCostUsd(result),
        UsdToPkrRate = decimal.TryParse(config["Budget:UsdToPkrRate"], CultureInfo.InvariantCulture, out var rate) ? rate : 278m,
    });
}
