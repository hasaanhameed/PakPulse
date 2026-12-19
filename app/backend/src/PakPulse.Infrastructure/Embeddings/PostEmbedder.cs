using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PakPulse.Core.Embeddings;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;

namespace PakPulse.Infrastructure.Embeddings;

/// <summary>What one embedding run did.</summary>
public sealed record EmbeddingSummary(int Embedded, string Model, long Milliseconds);

/// <summary>
/// Stores an embedding for every clean post of a topic that has none yet (post_embeddings).
/// Runs on this computer with the open-source model, so it costs nothing.
/// </summary>
public partial class PostEmbedder(PakPulseDbContext db, IEmbedder embedder)
{
    public async Task<EmbeddingSummary> RunAsync(long topicId, CancellationToken cancellationToken = default)
    {
        if (!await db.Topics.AnyAsync(t => t.Id == topicId, cancellationToken))
            throw new KeyNotFoundException($"Topic {topicId} not found.");

        var posts = await db.Posts
            .Where(p => p.TopicId == topicId && p.Status == PostStatus.Clean && p.Embedding == null)
            .Select(p => new { p.Id, p.Text })
            .ToListAsync(cancellationToken);

        var run = new PipelineRun { TopicId = topicId, Stage = PipelineStage.Embed, StartedAt = DateTime.UtcNow, ItemsIn = posts.Count };
        db.PipelineRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            // Links and @mentions carry no meaning for grouping; the original text keeps everything else.
            var vectors = await embedder.EmbedAsync(posts.Select(p => LinksAndMentions().Replace(p.Text, " ").Trim()).ToList(), cancellationToken);
            for (int i = 0; i < posts.Count; i++)
                db.PostEmbeddings.Add(new PostEmbedding { PostId = posts[i].Id, Model = embedder.Model, Embedding = vectors[i] });

            run.Status = PipelineStatus.Succeeded;
            run.ItemsOut = posts.Count;
            run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return new EmbeddingSummary(posts.Count, embedder.Model, watch.ElapsedMilliseconds);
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

    [GeneratedRegex(@"https?://\S+|www\.\S+|@\w+")]
    private static partial Regex LinksAndMentions();
}
