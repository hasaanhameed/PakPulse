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
/// </summary>
public sealed class PipelineWorker(PipelineQueue queue, IServiceScopeFactory scopes, IConfiguration config, ILogger<PipelineWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await CloseInterruptedRunsAsync(stoppingToken);

        await foreach (var (topicId, collectNew, requestedMax) in queue.ReadAllAsync(stoppingToken))
        {
            queue.Started(topicId);
            try
            {
                // A background service lives for the whole app, but the database context is per request ("scoped"),
                // so each run gets its own scope and its own services.
                using var scope = scopes.CreateScope();
                var s = scope.ServiceProvider;
                int maxPosts = requestedMax ?? (int.TryParse(config["Collection:MaxPostsPerRound"], out var m) ? m : 1000);

                logger.LogInformation("Pipeline for topic {TopicId}: {Mode}", topicId, collectNew ? $"collecting up to {maxPosts} posts" : "filling in");
                if (collectNew)
                    await s.GetRequiredService<CollectionRunner>().RunAsync(topicId, maxPosts, isTestRun: false, stoppingToken);
                else
                    await s.GetRequiredService<PostRefiller>().RunAsync(topicId, stoppingToken);   // shown as the collecting step
                await s.GetRequiredService<PostCleaner>().RunAsync(topicId, stoppingToken);
                await s.GetRequiredService<PostLabeller>().RunAsync(topicId, int.MaxValue, isTestRun: false, stoppingToken);
                await s.GetRequiredService<PostEmbedder>().RunAsync(topicId, stoppingToken);
                await s.GetRequiredService<NarrativeBuilder>().RunAsync(topicId, stoppingToken);
                await s.GetRequiredService<BriefWriter>().RunAsync(topicId, stoppingToken);
                logger.LogInformation("Pipeline for topic {TopicId}: done", topicId);
            }
            // TaskCanceledException from an HTTP timeout is also an OperationCanceledException; only a real
            // shutdown (stoppingToken) may escape, or the background service would stop the whole app.
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Pipeline for topic {TopicId} stopped", topicId);
            }
            finally
            {
                queue.Done(topicId);
            }
        }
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
