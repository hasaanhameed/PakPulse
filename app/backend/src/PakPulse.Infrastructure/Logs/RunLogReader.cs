using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;

namespace PakPulse.Infrastructure.Logs;

// Shapes sent to the dashboard's Logs page. They match RunLog in app/frontend/src/lib/types.ts.

public sealed record RunStepView(string Stage, string Status, DateTime StartedAt, DateTime? FinishedAt, int? ItemsIn, int? ItemsOut,
    string? Error, decimal CostUsd, decimal CostPkr);
/// <summary>
/// What one collection round brought in. Collected: raw posts fetched, BySource split by platform ("x", "youtube").
/// SourceFailures: a source that failed while the others worked, e.g. "Youtube failed: ...". Posts, Stance, Sentiment:
/// the cleaned, labelled posts seen in this round (off-topic included, as "off_topic"). PostList: each of those posts'
/// id, platform and stance, so the Logs page can list them and count them per platform.
/// </summary>
public sealed record RunRoundView(int Number, int Collected, Dictionary<string, int> BySource, List<string> SourceFailures,
    int Posts, Dictionary<string, int> Stance, Dictionary<string, int> Sentiment, List<RoundPostView> PostList);
public sealed record RoundPostView(string Id, string Platform, string Stance);
/// <summary>
/// One pipeline run: the steps from one "Collect now" (or a resume) in order. Kind: "collect" (new posts), "refill"
/// (filled in posts without text) or "resume" (started at a later step). Status: "running", "failed" or "succeeded".
/// </summary>
public sealed record RunLogView(string Id, string Kind, string Status, bool IsTest, DateTime StartedAt, DateTime? FinishedAt,
    List<RunStepView> Steps, decimal CostUsd, decimal CostPkr, RunRoundView? Round, string? BriefId, string? BriefDate,
    string? LabelPrompt, string? Model);

/// <summary>
/// The history of a topic's pipeline runs, newest first, for the Logs page. Everything is read from what the pipeline
/// already saves: pipeline_runs, spend_entries, collection_rounds, raw_posts, post_metrics, post_labels and briefs.
/// pipeline_runs has a row per step but no run id, so steps are grouped by order: the pipeline runs its stages in
/// a fixed order (collect, clean, label...), so a step at or before the previous step's stage starts a new run.
/// </summary>
public class RunLogReader(IDbContextFactory<PakPulseDbContext> contexts, ReadCache cache)
{
    private static readonly string[] Stances = ["supportive", "neutral", "critical", "off_topic"];
    private static readonly string[] Sentiments = ["positive", "neutral", "negative", "mixed"];

    /// <summary>The topic's runs, newest first; null if the topic doesn't exist. Kept until the next write (<see cref="ReadCache"/>).</summary>
    public Task<List<RunLogView>?> ReadAsync(long topicId, CancellationToken cancellationToken = default) =>
        cache.GetOrCreateAsync($"logs:{topicId}", () => BuildAsync(topicId, cancellationToken));

    private async Task<List<RunLogView>?> BuildAsync(long topicId, CancellationToken cancellationToken)
    {
        // The queries don't depend on each other, so they run at the same time, each on its own short-lived context.
        var existsTask = QueryAsync(db => db.Topics.AnyAsync(t => t.Id == topicId, cancellationToken), cancellationToken);
        var stepsTask = QueryAsync(db => db.PipelineRuns.Where(r => r.TopicId == topicId)
            .OrderBy(r => r.StartedAt).ThenBy(r => r.Id)
            .Select(r => new
            {
                r.Id, r.Stage, r.Status, r.IsTestRun, r.CollectionRoundId, r.ItemsIn, r.ItemsOut, r.Error, r.StartedAt, r.FinishedAt,
                CostUsd = r.SpendEntries.Sum(e => e.CostUsd),
                CostPkr = r.SpendEntries.Sum(e => e.CostUsd * e.UsdToPkrRate),
            })
            .ToListAsync(cancellationToken), cancellationToken);
        var roundsTask = QueryAsync(db => db.CollectionRounds.Where(r => r.TopicId == topicId)
            .Select(r => new { r.Id, r.RoundNumber, r.Notes }).ToDictionaryAsync(r => r.Id, cancellationToken), cancellationToken);
        var bySourceTask = QueryAsync(db => db.RawPosts.Where(p => p.CollectionRound.TopicId == topicId)
            .GroupBy(p => new { p.CollectionRoundId, p.Platform })
            .Select(g => new { g.Key.CollectionRoundId, g.Key.Platform, Count = g.Count() })
            .ToListAsync(cancellationToken), cancellationToken);
        // A post seen in a round has a metrics row for it; its current label gives the stance and mood.
        var labelsTask = QueryAsync(db => db.PostMetrics
            .Where(m => m.CollectionRound.TopicId == topicId && m.Post.Status == PostStatus.Clean)
            .Select(m => new
            {
                m.CollectionRoundId,
                m.PostId,
                m.Post.Platform,
                Label = m.Post.Labels.Where(l => l.IsCurrent).Select(l => new { l.Stance, l.Sentiment }).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken), cancellationToken);
        var briefsTask = QueryAsync(db => db.Briefs.Where(b => b.TopicId == topicId && b.PipelineRunId != null)
            .Select(b => new { RunId = b.PipelineRunId!.Value, b.Id, b.BriefDate })
            .ToListAsync(cancellationToken), cancellationToken);
        // The labels written by this topic's labelling steps: the prompt version and model each step used.
        var promptsTask = QueryAsync(db => db.PostLabels
            .Where(l => l.PipelineRun != null && l.PipelineRun.TopicId == topicId && l.PipelineRun.Stage == PipelineStage.Label)
            .Select(l => new { l.PipelineRunId, l.PromptVersion, l.Model }).Distinct()
            .ToListAsync(cancellationToken), cancellationToken);
        await Task.WhenAll(existsTask, stepsTask, roundsTask, bySourceTask, labelsTask, briefsTask, promptsTask);
        if (!existsTask.Result) return null;

        var steps = stepsTask.Result;
        var rounds = roundsTask.Result;
        var bySource = bySourceTask.Result.ToLookup(g => g.CollectionRoundId);
        var labels = labelsTask.Result.Where(m => m.Label?.Stance != null).ToLookup(m => m.CollectionRoundId);
        var briefs = briefsTask.Result;
        var prompts = promptsTask.Result.ToLookup(l => l.PipelineRunId!.Value);

        // Group the steps into runs.
        var groups = new List<List<int>>();
        for (int i = 0; i < steps.Count; i++)
        {
            if (groups.Count == 0 || steps[i].Stage <= steps[groups[^1][^1]].Stage) groups.Add([]);
            groups[^1].Add(i);
        }

        string Snake(Enum e) => JsonNamingPolicy.SnakeCaseLower.ConvertName(e.ToString());
        var result = new List<RunLogView>();
        foreach (var group in groups)
        {
            var run = group.Select(i => steps[i]).ToList();
            var first = run[0];
            string status = run.Any(s => s.Status == PipelineStatus.Running) ? "running"
                : run.Any(s => s.Status is PipelineStatus.Failed or PipelineStatus.StoppedBudget) ? "failed"
                : "succeeded";
            long? roundId = run.FirstOrDefault(s => s.CollectionRoundId != null)?.CollectionRoundId;
            string kind = first.Stage == PipelineStage.Collect ? (roundId != null ? "collect" : "refill") : "resume";

            RunRoundView? round = null;
            if (roundId is { } rid && rounds.TryGetValue(rid, out var r))
            {
                var sources = bySource[rid].ToDictionary(g => Snake(g.Platform), g => g.Count);
                var seen = labels[rid].ToList();
                var failures = (r.Notes ?? "").Split(" | ").Skip(1)
                    .SelectMany(n => n.Split("; ")).Where(n => n.Contains(" failed: ")).ToList();
                round = new RunRoundView(r.RoundNumber, sources.Values.Sum(), sources, failures, seen.Count,
                    Stances.ToDictionary(k => k, k => seen.Count(m => Snake(m.Label!.Stance!) == k)),
                    Sentiments.ToDictionary(k => k, k => seen.Count(m => m.Label!.Sentiment is { } s && Snake(s) == k)),
                    seen.Select(m => new RoundPostView(m.PostId.ToString(), Snake(m.Platform), Snake(m.Label!.Stance!))).ToList());
            }

            var ids = run.Select(s => s.Id).ToHashSet();
            var brief = briefs.Where(b => ids.Contains(b.RunId)).OrderByDescending(b => b.Id).FirstOrDefault();
            var prompt = run.Where(s => s.Stage == PipelineStage.Label).SelectMany(s => prompts[s.Id]).FirstOrDefault();

            result.Add(new RunLogView(first.Id.ToString(), kind, status, run.Any(s => s.IsTestRun), first.StartedAt,
                status == "running" ? null : run.Max(s => s.FinishedAt),
                run.Select(s => new RunStepView(Snake(s.Stage), Snake(s.Status), s.StartedAt, s.FinishedAt, s.ItemsIn, s.ItemsOut, s.Error, s.CostUsd, s.CostPkr)).ToList(),
                run.Sum(s => s.CostUsd), run.Sum(s => s.CostPkr), round,
                brief?.Id.ToString(), brief?.BriefDate.ToString("yyyy-MM-dd"), prompt?.PromptVersion, prompt?.Model));
        }
        result.Reverse();
        return result;
    }

    /// <summary>Runs one query on its own short-lived context, so several can run at the same time.</summary>
    private async Task<T> QueryAsync<T>(Func<PakPulseDbContext, Task<T>> query, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await query(db);
    }
}
