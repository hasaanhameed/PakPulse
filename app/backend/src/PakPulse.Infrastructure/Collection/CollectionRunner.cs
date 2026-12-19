using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PakPulse.Core.Collection;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;

namespace PakPulse.Infrastructure.Collection;

/// <summary>What one collection round did.</summary>
public sealed record CollectionSummary(long RoundId, int RoundNumber, int Fetched, IngestionResult Saved, decimal CostUsd);

/// <summary>
/// Runs one collection round for a topic: opens the round, asks the collector for posts, saves them,
/// and logs the run and its cost (pipeline_runs, spend_entries). A failure is logged on the round and the run.
/// </summary>
public class CollectionRunner(PakPulseDbContext db, ISourceCollector collector, PostIngestion ingestion, IConfiguration config)
{
    public async Task<CollectionSummary> RunAsync(long topicId, int maxPosts, bool isTestRun, CancellationToken cancellationToken = default)
    {
        var topic = await db.Topics
            .Include(t => t.Keywords)
            .Include(t => t.Accounts)
            .SingleOrDefaultAsync(t => t.Id == topicId, cancellationToken)
            ?? throw new KeyNotFoundException($"Topic {topicId} not found.");

        var lastRound = await db.CollectionRounds.Where(r => r.TopicId == topicId).MaxAsync(r => (int?)r.RoundNumber, cancellationToken) ?? 0;
        var round = new CollectionRound
        {
            TopicId = topicId,
            RoundNumber = lastRound + 1,
            Label = $"Collection round {lastRound + 1}" + (isTestRun ? " (test)" : ""),
            Status = RoundStatus.Running,
            StartedAt = DateTime.UtcNow,
            Notes = $"{collector.Source} {collector.Platform}",
        };
        var run = new PipelineRun { TopicId = topicId, CollectionRound = round, Stage = PipelineStage.Collect, IsTestRun = isTestRun, StartedAt = DateTime.UtcNow };
        db.AddRange(round, run);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var result = await collector.CollectAsync(new CollectionRequest
            {
                Keywords = topic.Keywords.Select(k => k.Keyword).ToList(),
                AccountHandles = topic.Accounts.Where(a => a.Platform == collector.Platform).Select(a => a.Handle).ToList(),
                MaxPosts = maxPosts,
            }, cancellationToken);

            var saved = await ingestion.IngestAsync(round, collector.Platform, collector.Source, result.Posts, cancellationToken);

            AddSpend(run, result.Posts.Count, result.CostUsd);

            round.Status = RoundStatus.Completed;
            round.FinishedAt = run.FinishedAt = DateTime.UtcNow;
            run.Status = PipelineStatus.Succeeded;
            run.ItemsIn = result.Posts.Count;
            run.ItemsOut = saved.NewPosts + saved.UpdatedPosts;
            await db.SaveChangesAsync(cancellationToken);

            return new CollectionSummary(round.Id, round.RoundNumber, result.Posts.Count, saved, result.CostUsd);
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
