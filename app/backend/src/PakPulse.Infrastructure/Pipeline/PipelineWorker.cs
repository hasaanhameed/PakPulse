using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PakPulse.Infrastructure.Briefs;
using PakPulse.Infrastructure.Cleaning;
using PakPulse.Infrastructure.Collection;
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
        await foreach (var topicId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                // A background service lives for the whole app, but the database context is per request ("scoped"),
                // so each run gets its own scope and its own services.
                using var scope = scopes.CreateScope();
                var s = scope.ServiceProvider;
                int maxPosts = int.TryParse(config["Collection:MaxPostsPerRound"], out var m) ? m : 1000;

                logger.LogInformation("Pipeline for topic {TopicId}: collecting", topicId);
                await s.GetRequiredService<CollectionRunner>().RunAsync(topicId, maxPosts, isTestRun: false, stoppingToken);
                await s.GetRequiredService<PostCleaner>().RunAsync(topicId, stoppingToken);
                await s.GetRequiredService<PostLabeller>().RunAsync(topicId, int.MaxValue, isTestRun: false, stoppingToken);
                await s.GetRequiredService<PostEmbedder>().RunAsync(topicId, stoppingToken);
                await s.GetRequiredService<NarrativeBuilder>().RunAsync(topicId, stoppingToken);
                await s.GetRequiredService<BriefWriter>().RunAsync(topicId, stoppingToken);
                logger.LogInformation("Pipeline for topic {TopicId}: done", topicId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Pipeline for topic {TopicId} stopped", topicId);
            }
            finally
            {
                queue.Done(topicId);
            }
        }
    }
}
