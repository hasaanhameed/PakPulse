using Microsoft.EntityFrameworkCore;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Topics;

namespace PakPulse.Infrastructure.Labelling;

/// <summary>An analyst's verdict on a post, as the review queue sends it. Corrected = the analyst changed a label.</summary>
public sealed record ReviewInput(string Stance, string Sentiment, string Emotion, bool Sarcasm, bool Corrected);

/// <summary>
/// Saves an analyst's review (Flow → human review loop). The analyst's labels become a new human label, which is now the
/// post's current one; the AI's label is kept, so each pair goes into the labelled test set (D-013, D-014).
/// The post's pending review items are marked resolved.
/// </summary>
public class HumanReview(PakPulseDbContext db)
{
    public async Task SaveAsync(long postId, ReviewInput input, CancellationToken cancellationToken = default)
    {
        if (!Labels.TryParse(input.Stance, out Stance stance)) throw new ArgumentException($"Unknown stance \"{input.Stance}\".");
        if (!Labels.TryParse(input.Sentiment, out Sentiment sentiment)) throw new ArgumentException($"Unknown mood \"{input.Sentiment}\".");
        if (!Labels.TryParse(input.Emotion, out Emotion emotion)) throw new ArgumentException($"Unknown emotion \"{input.Emotion}\".");

        var current = await db.PostLabels.SingleOrDefaultAsync(l => l.PostId == postId && l.IsCurrent, cancellationToken)
            ?? throw new KeyNotFoundException($"Post {postId} has no label to review.");

        // The database allows one current label per post, so retire the old one first, then add the new one.
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        current.IsCurrent = false;
        await db.SaveChangesAsync(cancellationToken);

        // Confirming keeps the AI's exact values: the dashboard simplifies some (mixed mood shows as neutral,
        // sarcasm as yes/no), and the test set should pair the AI's label with what the analyst actually agreed to.
        bool confirm = !input.Corrected;
        var label = new PostLabel
        {
            PostId = postId,
            Sentiment = confirm ? current.Sentiment : sentiment, SentimentConfidence = 1,
            Emotion = confirm ? current.Emotion : emotion, EmotionConfidence = 1,
            Stance = confirm ? current.Stance : stance, StanceConfidence = 1,
            SarcasmProbability = confirm ? current.SarcasmProbability : input.Sarcasm ? 1 : 0, SarcasmConfidence = 1,
            LanguageDetected = current.LanguageDetected,
            Rationale = input.Corrected ? "Corrected by an analyst" : "Confirmed by an analyst",
            Source = LabelSource.Human,
        };
        db.PostLabels.Add(label);

        var now = DateTime.UtcNow;
        await db.ReviewItems.Where(r => r.PostId == postId && r.Status == ReviewStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReviewStatus.Resolved).SetProperty(r => r.ResolvedAt, now), cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }
}
