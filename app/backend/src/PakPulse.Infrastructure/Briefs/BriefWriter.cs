using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using PakPulse.Core.Algorithms;
using PakPulse.Core.Briefs;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Core.Labelling;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Llm;

namespace PakPulse.Infrastructure.Briefs;

/// <summary>What one brief run did.</summary>
public sealed record BriefSummary(long BriefId, DateOnly Date, int Claims, int DroppedClaims, int CitedPosts, string Model);

/// <summary>
/// Writes the topic's daily brief with the stronger model (D-012) and saves it with its citations.
/// The code works out every figure; the model only writes the sentences, and each claim must cite posts it was given.
/// A claim citing nothing valid is dropped. Posts are sent without authors (aggregate analysis only).
/// One brief per topic per day: running it again replaces that day's brief.
/// </summary>
public partial class BriefWriter(PakPulseDbContext db, ILlmClient llm, IOptions<LlmOptions> llmOptions, IConfiguration config)
{
    private const int ExamplesPerNarrative = 3;
    private const int MostEngagedPosts = 6;
    private const int MaxNarratives = 8;

    public async Task<BriefSummary> RunAsync(long topicId, CancellationToken cancellationToken = default)
    {
        var topic = await db.Topics.SingleOrDefaultAsync(t => t.Id == topicId, cancellationToken)
            ?? throw new KeyNotFoundException($"Topic {topicId} not found.");

        // Every clean post with its current label
        var posts = await db.Posts
            .Where(p => p.TopicId == topicId && p.Status == PostStatus.Clean)
            .OrderBy(p => p.Id)
            .Select(p => new
            {
                p.Id, p.Text, p.Language,
                Engagement = p.Likes + p.Reposts + p.Replies + p.Quotes,
                Label = p.Labels.Where(l => l.IsCurrent).Select(l => new { l.Stance, l.Sentiment, l.SarcasmProbability }).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        // Off-topic posts are noise: left out of the figures and the evidence, as on the dashboard.
        var labelled = posts.Where(p => p.Label != null && p.Label.Stance != Stance.OffTopic).ToList();
        var narratives = await db.Narratives.Where(n => n.TopicId == topicId).OrderByDescending(n => n.PostCount).Take(MaxNarratives)
            .Select(n => new { n.Title, n.Summary, n.PostCount, n.ShareLatestRound, n.SharePreviousRound,
                               Examples = n.NarrativePosts.Where(np => np.IsRepresentative).Select(np => np.PostId).ToList() })
            .ToListAsync(cancellationToken);
        var run = new PipelineRun { TopicId = topicId, Stage = PipelineStage.Brief, StartedAt = DateTime.UtcNow, ItemsIn = labelled.Count };
        db.PipelineRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            if (labelled.Count == 0 || narratives.Count == 0)
                throw new InvalidOperationException("No narratives yet, so there is nothing to brief on. Collect more posts first.");

            // Evidence the model may cite
            var byId = labelled.ToDictionary(p => p.Id);
            EvidencePost Evidence(long id)
            {
                var p = byId[id];
                return new EvidencePost(id, Mentions().Replace(p.Text, "").Trim(), Snake(p.Label?.Stance), Snake(p.Label?.Sentiment), p.Engagement);
            }
            var narrativeFacts = narratives.Select(n => new NarrativeFacts(n.Title, n.Summary ?? "", n.PostCount, n.ShareLatestRound, n.SharePreviousRound,
                TopK.Select(n.Examples.Where(byId.ContainsKey), ExamplesPerNarrative, id => byId[id].Engagement).Select(Evidence).ToList())).ToList();
            var mostEngaged = TopK.Select(labelled, MostEngagedPosts, p => p.Engagement).Select(p => Evidence(p.Id)).ToList();
            var allowed = narrativeFacts.SelectMany(n => n.Examples).Concat(mostEngaged).Select(e => e.Id).ToHashSet();

            // Figures, worked out here so the model can't invent them
            string Pct(int part) => labelled.Count == 0 ? "0%" : ((double)part / labelled.Count).ToString("P0", CultureInfo.InvariantCulture);
            var figures = new StringBuilder();
            figures.AppendLine($"- Posts analysed: {labelled.Count}.");
            figures.AppendLine("- Stance: " + string.Join(", ", labelled.GroupBy(p => p.Label!.Stance).OrderByDescending(g => g.Count())
                .Select(g => $"{Snake(g.Key)} {Pct(g.Count())}")) + ".");
            figures.AppendLine("- Mood: " + string.Join(", ", labelled.GroupBy(p => p.Label!.Sentiment).OrderByDescending(g => g.Count())
                .Select(g => $"{Snake(g.Key)} {Pct(g.Count())}")) + ".");
            int sarcastic = labelled.Count(p => p.Label!.SarcasmProbability >= 0.5f);
            figures.AppendLine($"- Likely sarcastic: {sarcastic} posts ({Pct(sarcastic)}).");
            figures.AppendLine("- Languages: " + string.Join(", ", labelled.GroupBy(p => p.Language).OrderByDescending(g => g.Count())
                .Select(g => $"{Snake(g.Key)} {Pct(g.Count())}")) + ".");

            var result = await llm.CompleteJsonAsync(new LlmRequest(
                BriefPrompt.SystemPrompt(topic.Name, topic.Description),
                BriefPrompt.UserPrompt(figures.ToString(), narrativeFacts, mostEngaged),
                BriefPrompt.SchemaName, BriefPrompt.Schema, Strong: true), cancellationToken);
            var written = BriefPrompt.Parse(result.Json);

            // Keep only citations of posts the model was given; drop claims left with none.
            int dropped = 0;
            var sections = written.Select(s => new BriefSection(s.Heading, s.Items
                .Select(i => i with { Cites = i.Cites.Where(allowed.Contains).Distinct().Take(3).ToList() })
                .Where(i => { bool keep = i.Cites.Count > 0 && i.Text.Trim().Length > 0; if (!keep) dropped++; return keep; })
                .ToList())).Where(s => s.Items.Count > 0).ToList();

            sections.Add(await DataNotesAsync(topicId, labelled.Count, narratives.Count, result.Model, cancellationToken));

            var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));   // the brief's date in Pakistan time
            var cited = sections.SelectMany(s => s.Items).SelectMany(i => i.Cites).Distinct().ToList();
            var brief = new Brief
            {
                TopicId = topicId,
                PipelineRunId = run.Id,
                BriefDate = today,
                Model = result.Model,
                ContentMarkdown = BriefFormat.ToMarkdown(sections),
                Citations = cited.Select(id => new BriefCitation { PostId = id }).ToList(),
            };

            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Briefs.Where(b => b.TopicId == topicId && b.BriefDate == today).ExecuteDeleteAsync(cancellationToken);
            db.Briefs.Add(brief);
            db.SpendEntries.Add(new SpendEntry
            {
                PipelineRunId = run.Id,
                Service = SpendService.LlmBrief,
                Units = result.InputTokens + result.OutputTokens,
                UnitType = "tokens",
                CostUsd = llmOptions.Value.EstimateCostUsd(result),
                UsdToPkrRate = decimal.TryParse(config["Budget:UsdToPkrRate"], CultureInfo.InvariantCulture, out var rate) ? rate : 278m,
            });
            run.Status = PipelineStatus.Succeeded;
            run.ItemsOut = sections.Sum(s => s.Items.Count);
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            return new BriefSummary(brief.Id, today, sections.Sum(s => s.Items.Count), dropped, cited.Count, result.Model);
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            db.Attach(run);
            run.Status = PipelineStatus.Failed;
            run.Error = ex.Message;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>Facts about the data itself, written by the code, not the model.</summary>
    private async Task<BriefSection> DataNotesAsync(long topicId, int analysed, int shownNarratives, string model, CancellationToken cancellationToken)
    {
        var rounds = await db.CollectionRounds.Where(r => r.TopicId == topicId && r.Status == RoundStatus.Completed)
            .Select(r => db.PipelineRuns.Any(p => p.CollectionRoundId == r.Id && p.IsTestRun)).ToListAsync(cancellationToken);
        int fullRounds = rounds.Count(isTest => !isTest), testRounds = rounds.Count(isTest => isTest);
        int narratives = await db.Narratives.CountAsync(n => n.TopicId == topicId, cancellationToken);
        int copies = await db.Posts.CountAsync(p => p.TopicId == topicId && p.Status == PostStatus.Dropped && p.DropReason!.StartsWith("near_copy"), cancellationToken);
        int review = await db.ReviewItems.CountAsync(r => r.Post.TopicId == topicId && r.Status == ReviewStatus.Pending, cancellationToken);
        return new BriefSection("Data notes",
        [
            new($"Based on {analysed} posts from {Plural(fullRounds, "full collection round")}"
                + (testRounds > 0 ? $" and {Plural(testRounds, "test round")}" : "") + $"; {Plural(copies, "near-copy", "near-copies")} left out.", []),
            new($"Labels by AI with a confidence score; {Plural(review, "post")} waiting for human review. "
                + $"{Plural(narratives, "narrative")} found; the brief covers the {Math.Min(shownNarratives, narratives)} biggest. Written by {model}.", []),
        ]);
    }

    private static string Plural(int n, string one, string? many = null) => $"{n} {(n == 1 ? one : many ?? one + "s")}";

    private static string Snake(Enum? value) => value is null ? "unknown" : JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    [GeneratedRegex(@"@\w+")]
    private static partial Regex Mentions();
}
