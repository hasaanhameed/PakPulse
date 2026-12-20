using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using PakPulse.Core.Algorithms;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Core.Labelling;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Llm;

namespace PakPulse.Infrastructure.Labelling;

/// <summary>Settings from the "Labelling" section of configuration.</summary>
public class LabellingOptions
{
    /// <summary>Labels with a sentiment, stance or sarcasm confidence below this go to human review.
    /// Placeholder until the team agrees the value (open question 9).</summary>
    public float ReviewThreshold { get; set; } = 0.6f;

    /// <summary>Bin capacity: estimated tokens of post text per request.</summary>
    public int BatchTokenLimit { get; set; } = 1500;

    /// <summary>Most posts per request (D-012: about 20).</summary>
    public int MaxPostsPerBatch { get; set; } = 20;
}

/// <summary>What one labelling run did. FixedBatches and LowerBound show what the bin packing saved (DAA project).</summary>
public sealed record LabellingSummary(
    int Posts, int Batches, int FixedBatches, int LowerBound, int Labelled, int Missing, int SentToReview,
    int InputTokens, int OutputTokens, decimal EstimatedCostUsd, string Model);

/// <summary>
/// Labels a topic's clean posts that have no current label yet (D-016: never twice): mood, emotion, stance and sarcasm,
/// each with a confidence (D-013). Posts are packed into requests with First Fit Decreasing bin packing (DAA project),
/// so fewer requests are sent. Each batch is saved as soon as it is labelled, so a failure keeps the work done so far.
/// </summary>
public class PostLabeller(PakPulseDbContext db, ILlmClient llm, IOptions<LlmOptions> llmOptions, IOptions<LabellingOptions> options, IConfiguration config)
{
    public async Task<LabellingSummary> RunAsync(long topicId, int maxPosts, bool isTestRun, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        var topic = await db.Topics.SingleOrDefaultAsync(t => t.Id == topicId, cancellationToken)
            ?? throw new KeyNotFoundException($"Topic {topicId} not found.");

        var posts = await db.Posts
            .Where(p => p.TopicId == topicId && p.Status == PostStatus.Clean && !p.Labels.Any(l => l.IsCurrent))
            .OrderBy(p => p.Id)
            .Take(maxPosts)
            .ToListAsync(cancellationToken);

        var sizes = posts.Select(EstimateTokens).ToList();
        var batches = BinPacker.FirstFitDecreasing(sizes, o.BatchTokenLimit, o.MaxPostsPerBatch);
        int fixedBatches = (posts.Count + o.MaxPostsPerBatch - 1) / o.MaxPostsPerBatch;
        int lowerBound = posts.Count == 0 ? 0 : BinPacker.LowerBound(sizes, o.BatchTokenLimit, o.MaxPostsPerBatch);

        var run = new PipelineRun { TopicId = topicId, Stage = PipelineStage.Label, IsTestRun = isTestRun, StartedAt = DateTime.UtcNow, ItemsIn = posts.Count };
        db.PipelineRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        var systemPrompt = LabelPrompt.SystemPrompt(topic.Name, topic.Description);
        int labelled = 0, review = 0, inputTokens = 0, outputTokens = 0;
        string model = llmOptions.Value.Model;

        try
        {
            foreach (var batch in batches)
            {
                var byNumber = batch.Select((index, i) => (Number: i + 1, Post: posts[index])).ToDictionary(x => x.Number, x => x.Post);
                var request = new LlmRequest(systemPrompt,
                    LabelPrompt.UserPrompt(byNumber.Select(x => new PostToLabel(x.Key, x.Value.Text, x.Value.ParentText))),
                    LabelPrompt.SchemaName, LabelPrompt.Schema);

                var (labels, result) = await AskAsync(request, cancellationToken);
                inputTokens += result.InputTokens;
                outputTokens += result.OutputTokens;
                model = result.Model;

                foreach (var l in labels.Where(l => byNumber.ContainsKey(l.Number)).DistinctBy(l => l.Number))
                {
                    var post = byNumber[l.Number];
                    var label = new PostLabel
                    {
                        PostId = post.Id,
                        PipelineRunId = run.Id,
                        Sentiment = l.Sentiment, SentimentConfidence = l.SentimentConfidence,
                        Emotion = l.Emotion, EmotionConfidence = l.EmotionConfidence,
                        Stance = l.Stance, StanceConfidence = l.StanceConfidence,
                        SarcasmProbability = l.SarcasmProbability, SarcasmConfidence = l.SarcasmConfidence,
                        LanguageDetected = l.Language,
                        Rationale = l.Rationale,
                        Source = LabelSource.Llm,
                        Model = result.Model,
                        PromptVersion = LabelPrompt.Version,
                    };
                    db.PostLabels.Add(label);
                    labelled++;

                    var low = LowConfidence(l, o.ReviewThreshold);
                    if (low.Length > 0)
                    {
                        db.ReviewItems.Add(new ReviewItem { PostId = post.Id, Label = label, Reason = $"low confidence: {low}" });
                        review++;
                    }
                }

                run.ItemsOut = labelled;   // progress so far, shown on the dashboard while the run goes on
                await db.SaveChangesAsync(cancellationToken);   // keep each batch, even if a later one fails
            }

            var cost = EstimateCost(inputTokens, outputTokens);
            AddSpend(run, inputTokens, outputTokens, cost);
            run.Status = PipelineStatus.Succeeded;
            run.ItemsOut = labelled;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            return new LabellingSummary(posts.Count, batches.Count, fixedBatches, lowerBound, labelled, posts.Count - labelled, review,
                inputTokens, outputTokens, cost, model);
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();   // the failed batch is not saved; earlier batches are
            db.Attach(run);
            AddSpend(run, inputTokens, outputTokens, EstimateCost(inputTokens, outputTokens));
            run.Status = PipelineStatus.Failed;
            run.ItemsOut = labelled;
            run.Error = ex.Message;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>Asks the model; if the answer can't be read, asks once more (Flow → failure handling).</summary>
    private async Task<(List<ModelLabel>, LlmResult)> AskAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        var result = await llm.CompleteJsonAsync(request, cancellationToken);
        try
        {
            return (LabelPrompt.Parse(result.Json), result);
        }
        catch (JsonException)
        {
            var retry = await llm.CompleteJsonAsync(request, cancellationToken);
            return (LabelPrompt.Parse(retry.Json), retry with { InputTokens = retry.InputTokens + result.InputTokens, OutputTokens = retry.OutputTokens + result.OutputTokens });
        }
    }

    /// <summary>Rough token count: about 4 bytes of UTF-8 per token, so Urdu (2 bytes a letter) counts as longer than English.</summary>
    private static int EstimateTokens(Post p) =>
        Encoding.UTF8.GetByteCount(p.Text) / 4 + 10
        + (string.IsNullOrWhiteSpace(p.ParentText) ? 0 : Encoding.UTF8.GetByteCount(p.ParentText) / 4 + 10);

    private static string LowConfidence(ModelLabel l, float threshold) => string.Join(", ", new[]
    {
        l.SentimentConfidence < threshold ? $"sentiment {l.SentimentConfidence:0.00}" : null,
        l.StanceConfidence < threshold ? $"stance {l.StanceConfidence:0.00}" : null,
        l.SarcasmConfidence < threshold ? $"sarcasm {l.SarcasmConfidence:0.00}" : null,
    }.OfType<string>());

    private decimal EstimateCost(int input, int output) =>
        (input * llmOptions.Value.InputUsdPerMillion + output * llmOptions.Value.OutputUsdPerMillion) / 1_000_000m;

    private void AddSpend(PipelineRun run, int input, int output, decimal cost)
    {
        if (input + output == 0) return;
        db.SpendEntries.Add(new SpendEntry
        {
            PipelineRunId = run.Id,
            Service = SpendService.LlmLabel,
            Units = input + output,
            UnitType = "tokens",
            CostUsd = cost,
            UsdToPkrRate = decimal.TryParse(config["Budget:UsdToPkrRate"], CultureInfo.InvariantCulture, out var rate) ? rate : 278m,
        });
    }
}
