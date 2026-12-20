using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PakPulse.Infrastructure.Briefs;
using PakPulse.Infrastructure.Cleaning;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Collection;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Embeddings;
using PakPulse.Infrastructure.Labelling;
using PakPulse.Infrastructure.Narratives;

namespace PakPulse.Infrastructure.Pipeline;

/// <summary>
/// Runs the whole pipeline for each queued topic, one topic at a time: collect, clean, label, embed, narratives, brief.
/// A BackgroundService is ASP.NET Core's standard way to run work outside a web request: it starts with the app and
/// keeps running, so a run that takes several minutes doesn't hold a browser request open.
/// Each step logs itself in pipeline_runs (the dashboard shows them). The run stops at the first step that fails.
/// A resumed run starts at a later step (job.From): every step works on what is in the database, so it picks up there.
/// </summary>
public sealed class PipelineWorker(PipelineQueue queue, IServiceScopeFactory scopes, IConfiguration config, ILogger<PipelineWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await CloseInterruptedRunsAsync(stoppingToken);

        await foreach (var job in queue.ReadAllAsync(stoppingToken))
        {
            // null: cancelled from the dashboard while it waited in the queue.
            if (queue.Start(job, stoppingToken) is not { } token) continue;
            var (topicId, collectNew, requestedMax, from) = job;
            var startedAt = DateTime.UtcNow;
            try
            {
                // A background service lives for the whole app, but the database context is per request ("scoped"),
                // so each run gets its own scope and its own services.
                using var scope = scopes.CreateScope();
                var s = scope.ServiceProvider;
                int maxPosts = requestedMax ?? (int.TryParse(config["Collection:MaxPostsPerRound"], out var m) ? m : 1000);

                logger.LogInformation("Pipeline for topic {TopicId}: {Mode}", topicId,
                    from != PipelineStage.Collect ? $"resuming from {from}" : collectNew ? $"collecting up to {maxPosts} posts" : "filling in");
                if (from <= PipelineStage.Collect)
                {
                    if (collectNew)
                        await s.GetRequiredService<CollectionRunner>().RunAsync(topicId, maxPosts, isTestRun: false, token);
                    else
                        await s.GetRequiredService<PostRefiller>().RunAsync(topicId, token);   // shown as the collecting step
                }
                if (from <= PipelineStage.Clean) await s.GetRequiredService<PostCleaner>().RunAsync(topicId, token);
                if (from <= PipelineStage.Label) await s.GetRequiredService<PostLabeller>().RunAsync(topicId, int.MaxValue, isTestRun: false, token);
                if (from <= PipelineStage.Embed) await s.GetRequiredService<PostEmbedder>().RunAsync(topicId, token);
                if (from <= PipelineStage.Narratives) await s.GetRequiredService<NarrativeBuilder>().RunAsync(topicId, token);
                await s.GetRequiredService<BriefWriter>().RunAsync(topicId, token);
                logger.LogInformation("Pipeline for topic {TopicId}: done", topicId);
            }
            // TaskCanceledException from an HTTP timeout is also an OperationCanceledException; only a real
            // shutdown (stoppingToken) may escape, or the background service would stop the whole app.
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                if (token.IsCancellationRequested)
                {
                    logger.LogInformation("Pipeline for topic {TopicId}: cancelled from the dashboard", topicId);
                    await MarkCancelledAsync(topicId, startedAt);
                }
                else
                    logger.LogError(ex, "Pipeline for topic {TopicId} stopped", topicId);
            }
            finally
            {
                queue.Done(job);
            }
        }
    }

    /// <summary>
    /// A cancelled step records itself as failed with .NET's "operation was canceled" message (or stays "running" if
    /// it was cut off mid-save). Give this run's unfinished step a clear reason instead, so the timeline shows it.
    /// </summary>
    private async Task MarkCancelledAsync(long topicId, DateTime startedAt)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PakPulseDbContext>();
        var now = DateTime.UtcNow;
        await db.PipelineRuns.Where(r => r.TopicId == topicId && r.StartedAt >= startedAt && r.Status != PipelineStatus.Succeeded)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, PipelineStatus.Failed)
                .SetProperty(r => r.Error, "Cancelled from the dashboard.")
                .SetProperty(r => r.FinishedAt, r => r.FinishedAt ?? now));
        await db.CollectionRounds.Where(r => r.TopicId == topicId && r.StartedAt >= startedAt && r.Status == RoundStatus.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RoundStatus.Failed).SetProperty(r => r.FinishedAt, now));
    }

    /// <summary>
    /// The queue lives in memory, so a restart loses any run that was going. Its steps would stay "running" in the
    /// database for ever; mark them failed instead, so the dashboard shows what happened.
    /// </summary>
    private async Task CloseInterruptedRunsAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PakPulseDbContext>();
        var now = DateTime.UtcNow;
        int runs = await db.PipelineRuns.Where(r => r.Status == PipelineStatus.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, PipelineStatus.Failed)
                .SetProperty(r => r.Error, "Stopped: the backend restarted during this step.")
                .SetProperty(r => r.FinishedAt, now), cancellationToken);
        int rounds = await db.CollectionRounds.Where(r => r.Status == RoundStatus.Running)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RoundStatus.Failed).SetProperty(r => r.FinishedAt, now), cancellationToken);
        if (runs + rounds > 0) logger.LogWarning("Marked {Runs} interrupted steps and {Rounds} rounds as failed", runs, rounds);
    }
}
