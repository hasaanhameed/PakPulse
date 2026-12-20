using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PakPulse.Core.Collection;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;

namespace PakPulse.Infrastructure.Collection;

/// <summary>What one collection round did.</summary>
public sealed record CollectionSummary(long RoundId, int RoundNumber, int Fetched, IngestionResult Saved, decimal CostUsd);

/// <summary>
/// Runs one collection round for a topic: opens the round, asks every source (X, then YouTube) for posts, saves them,
/// and logs the run and its cost (pipeline_runs, spend_entries). One source failing doesn't lose the other's posts:
/// the round fails only if every source failed. A source that failed is noted on the round.
/// </summary>
public class CollectionRunner(PakPulseDbContext db, IEnumerable<ISourceCollector> collectors, PostIngestion ingestion, IConfiguration config,
    ILogger<CollectionRunner> logger)
{
    public async Task<CollectionSummary> RunAsync(long topicId, int maxPosts, bool isTestRun, CancellationToken cancellationToken = default)
    {
        var topic = await db.Topics
            .Include(t => t.Keywords)
            .Include(t => t.Accounts)
            .SingleOrDefaultAsync(t => t.Id == topicId, cancellationToken)
            ?? throw new KeyNotFoundException($"Topic {topicId} not found.");

        var sources = collectors.ToList();
        var lastRound = await db.CollectionRounds.Where(r => r.TopicId == topicId).MaxAsync(r => (int?)r.RoundNumber, cancellationToken) ?? 0;
        var round = new CollectionRound
        {
            TopicId = topicId,
            RoundNumber = lastRound + 1,
            Label = $"Collection round {lastRound + 1}" + (isTestRun ? " (test)" : ""),
            Status = RoundStatus.Running,
            StartedAt = DateTime.UtcNow,
            Notes = string.Join(", ", sources.Select(c => $"{c.Source} {c.Platform}")),
        };
        var run = new PipelineRun { TopicId = topicId, CollectionRound = round, Stage = PipelineStage.Collect, IsTestRun = isTestRun, StartedAt = DateTime.UtcNow };
        db.AddRange(round, run);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            int fetched = 0, received = 0, skipped = 0, newPosts = 0, updatedPosts = 0;
            decimal cost = 0;
            var failures = new List<(ISourceCollector Source, Exception Error)>();

            foreach (var collector in sources)
            {
                CollectionResult result;
                try
                {
                    result = await collector.CollectAsync(new CollectionRequest
                    {
                        Keywords = topic.Keywords.Select(k => k.Keyword).ToList(),
                        AccountHandles = topic.Accounts.Where(a => a.Platform == collector.Platform).Select(a => a.Handle).ToList(),
                        MaxPosts = maxPosts,
                    }, cancellationToken);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Collecting from {Platform} failed for topic {TopicId}", collector.Platform, topicId);
                    failures.Add((collector, ex));
                    if (ex is CollectionFailedException failed) { AddSpend(run, 0, failed.CostUsd); cost += failed.CostUsd; }   // failed runs can still cost money
                    continue;
                }

                var saved = await ingestion.IngestAsync(round, collector.Platform, collector.Source, result.Posts, cancellationToken);
                AddSpend(run, result.Posts.Count, result.CostUsd);
                fetched += result.Posts.Count; cost += result.CostUsd;
                received += saved.Received; skipped += saved.Skipped; newPosts += saved.NewPosts; updatedPosts += saved.UpdatedPosts;
            }

            // Every source failed (or the only one that ran did): the round failed. Its message is the first failure's.
            if (failures.Count > 0 && fetched == 0)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0].Error).Throw();
            if (failures.Count > 0)
                round.Notes += " | " + string.Join("; ", failures.Select(f => $"{f.Source.Platform} failed: {f.Error.Message}"));

            round.Status = RoundStatus.Completed;
            round.FinishedAt = run.FinishedAt = DateTime.UtcNow;
            run.Status = PipelineStatus.Succeeded;
            run.ItemsIn = fetched;
            run.ItemsOut = newPosts + updatedPosts;
            await db.SaveChangesAsync(cancellationToken);

            return new CollectionSummary(round.Id, round.RoundNumber, fetched, new IngestionResult(received, skipped, newPosts, updatedPosts), cost);
        }
        catch (Exception ex)
        {
            // Drop whatever the failed batch left unsaved, then record the failure.
            db.ChangeTracker.Clear();
            db.Attach(round); db.Attach(run);
            round.Status = RoundStatus.Failed;
            run.Status = PipelineStatus.Failed;
            round.FinishedAt = run.FinishedAt = DateTime.UtcNow;
            run.Error = ex.Message;
            if (ex is CollectionFailedException failed) AddSpend(run, 0, failed.CostUsd);   // failed runs can still cost money
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    private void AddSpend(PipelineRun run, int posts, decimal costUsd)
    {
        if (costUsd <= 0) return;
        db.SpendEntries.Add(new SpendEntry
        {
            PipelineRunId = run.Id,
            Service = SpendService.Apify,
            Units = posts,
            UnitType = "posts",
            CostUsd = costUsd,
            UsdToPkrRate = decimal.TryParse(config["Budget:UsdToPkrRate"], CultureInfo.InvariantCulture, out var rate) ? rate : 278m,
        });
    }
}
