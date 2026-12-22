using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using PakPulse.Core.Briefs;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Collection;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Labelling;
using PakPulse.Infrastructure.Pipeline;

namespace PakPulse.Infrastructure.Dashboard;

// Shapes sent to the dashboard. They match app/frontend/src/lib/types.ts, so the dashboard can use them as they are.
// Label values are the database's snake_case text ("roman_ur", "supportive"); record keys are the dashboard's camelCase.

public sealed record Scored<T>(T Value, float Confidence);
public sealed record PostLabelsView(Scored<string> Stance, Scored<string> Sentiment, Scored<string> Emotion, Scored<bool> Sarcasm);
public sealed record EngagementView(long Likes, long Reposts, long Replies);
public sealed record PostView(string Id, string Platform, string Language, string Text, DateTime? PostedAt, string? SnapshotId,
    string? NarrativeId, EngagementView Engagement, string? SourceUrl, bool UsedContext, PostLabelsView Labels);
public sealed record SnapshotView(string Id, string Label, DateTime? CollectedAt, DateTime? WindowStart, int Posts,
    Dictionary<string, int> ByStance);
public sealed record AccountView(string Platform, string Handle, string Category);
public sealed record PipelineRunView(string Stage, string Status, DateTime StartedAt, DateTime? FinishedAt, int? ItemsIn, int? ItemsOut, string? Error);
/// <summary>
/// State: "running", "cancelling", "queued" (waiting behind another topic) or "idle". Since: when the running pipeline
/// started. From: the stage a running or queued run starts at ("collect", or a later one when resumed).
/// </summary>
public sealed record PipelineView(bool Running, string State, DateTime? Since, string From, List<PipelineRunView> Runs);
public sealed record TopicView(string Id, string Name, string Description, Dictionary<string, List<string>> Keywords,
    List<AccountView> Accounts, List<SnapshotView> Snapshots, PipelineView Pipeline, CollectionLimitsView Collection);
/// <summary>For the dashboard's post slider: the default round size, and the most posts one search (a keyword or an account) returns.</summary>
public sealed record CollectionLimitsView(int DefaultPosts, int PostsPerSearch);
public sealed record KeyTermView(string Text, string Language);
public sealed record NarrativeView(string Id, string Title, string Summary, List<KeyTermView> KeyTerms, List<int> BySnapshot,
    Dictionary<string, int> Stance, double SarcasmShare, List<string> MainLanguages);
public sealed record TotalsView(int Posts, Dictionary<string, int> Stance, Dictionary<string, int> Sentiment,
    Dictionary<string, int> Emotion, int SarcasmLikely, int ReviewQueue);
public sealed record VolumeBinView(DateTime Start, int Supportive, int Neutral, int Critical);
public sealed record OverviewView(TotalsView Totals, Dictionary<string, Dictionary<string, int>> StanceByLanguage,
    List<VolumeBinView> Volume);
public sealed record BriefItemView(string Text, List<string> Cites);
public sealed record BriefSectionView(string Heading, List<BriefItemView> Items);
public sealed record BriefView(string Id, string Date, string? SnapshotId, DateTime GeneratedAt, List<BriefSectionView> Sections);
public sealed record DashboardView(TopicView Topic, OverviewView Overview, List<NarrativeView> Narratives, int UnclusteredCount,
    List<PostView> Posts, List<BriefView> Briefs);

/// <summary>
/// Builds everything the dashboard shows for one topic in a single read. Fine for the prototype's few thousand posts.
/// - Off-topic posts are left out: they are noise, not reaction to the topic.
/// - "mixed" mood is shown as neutral (the dashboard has three moods; about 2% of posts).
/// - Only full collection rounds are shown; test rounds are samples and would distort the round-by-round view.
/// - Posts from a file import get no source link, because the file may not hold real links.
/// </summary>
public class DashboardReader(IDbContextFactory<PakPulseDbContext> contexts, ReadCache cache, IOptions<LabellingOptions> labelling, IOptions<ApifyOptions> apify, IConfiguration config, PipelineQueue pipeline)
{
    private static readonly string[] Stances = ["supportive", "neutral", "critical"];
    private static readonly string[] Sentiments = ["positive", "neutral", "negative"];
    private static readonly string[] Emotions = ["anger", "worry", "disappointment", "humour", "hope", "none"];
    private static readonly string[] Languages = ["en", "ur", "roman_ur", "mixed", "other"];
    private static readonly TimeSpan Pakistan = TimeSpan.FromHours(5);   // volume bins start at 00:00, 06:00... Pakistan time

    /// <summary>
    /// The topic to show: the given one, or else the newest active topic. Null if there is none.
    /// Read from the database once and kept until the next write (<see cref="ReadCache"/>). The pipeline's state lives
    /// in memory and changes without a database write (queued, running, cancelling), so it is filled in fresh every time.
    /// </summary>
    public async Task<DashboardView?> ReadAsync(long? topicId, CancellationToken cancellationToken = default)
    {
        var view = await cache.GetOrCreateAsync($"dashboard:{topicId}", () => BuildAsync(topicId, cancellationToken));
        if (view is null) return null;

        long id = long.Parse(view.Topic.Id);
        var state = pipeline.StateOf(id);
        var live = view.Topic.Pipeline with
        {
            Running = pipeline.IsBusy(id), State = state.State, Since = state.Since,
            From = JsonNamingPolicy.SnakeCaseLower.ConvertName(state.From.ToString()),
        };
        return view with { Topic = view.Topic with { Pipeline = live } };
    }

    private async Task<DashboardView?> BuildAsync(long? topicId, CancellationToken cancellationToken)
    {
        var topic = await QueryAsync(db => db.Topics.AsNoTracking().Include(t => t.Keywords).Include(t => t.Accounts)
            .Where(t => topicId == null ? t.IsActive : t.Id == topicId)
            .OrderByDescending(t => t.Id).FirstOrDefaultAsync(cancellationToken), cancellationToken);
        if (topic is null) return null;

        // The queries below don't depend on each other, so they run at the same time (one round trip instead of five).
        // Full rounds only, oldest first
        var roundsTask = QueryAsync(db => db.CollectionRounds.AsNoTracking()
            .Where(r => r.TopicId == topic.Id && r.Status == RoundStatus.Completed
                        && !db.PipelineRuns.Any(p => p.CollectionRoundId == r.Id && p.IsTestRun))
            .OrderBy(r => r.RoundNumber).ToListAsync(cancellationToken), cancellationToken);
        var runsTask = QueryAsync(db => db.PipelineRuns.AsNoTracking().Where(r => r.TopicId == topic.Id)
            .OrderByDescending(r => r.Id).Take(20).ToListAsync(cancellationToken), cancellationToken);
        // Every round a post was seen in; narrowed to the full rounds below, once those are known.
        var rowsTask = QueryAsync(db => db.Posts
            .Where(p => p.TopicId == topic.Id && p.Status == PostStatus.Clean)
            .Select(p => new
            {
                p.Id, p.Platform, p.Language, p.Text, p.PostedAt, p.Url, p.ParentText, p.Likes, p.Reposts, p.Replies, p.Hashtags,
                FromFile = p.LatestRawPost != null && p.LatestRawPost.Source == RawSource.FileImport,
                Label = p.Labels.Where(l => l.IsCurrent).Select(l => new
                {
                    l.Stance, l.StanceConfidence, l.Sentiment, l.SentimentConfidence, l.Emotion, l.EmotionConfidence,
                    l.SarcasmProbability, l.SarcasmConfidence,
                }).FirstOrDefault(),
                NarrativeId = db.NarrativePosts.Where(np => np.PostId == p.Id).Select(np => (long?)np.NarrativeId).FirstOrDefault(),
                Rounds = db.PostMetrics.Where(m => m.PostId == p.Id).Select(m => m.CollectionRoundId).ToList(),
            })
            .ToListAsync(cancellationToken), cancellationToken);
        var narrativesTask = QueryAsync(db => db.Narratives.Where(n => n.TopicId == topic.Id).OrderByDescending(n => n.PostCount)
            .Select(n => new { n.Id, n.Title, n.Summary }).ToListAsync(cancellationToken), cancellationToken);
        var briefsTask = QueryAsync(db => db.Briefs.Where(b => b.TopicId == topic.Id).OrderByDescending(b => b.BriefDate).ThenByDescending(b => b.Id)
            .Select(b => new { b.Id, b.BriefDate, b.CreatedAt, b.ContentMarkdown }).ToListAsync(cancellationToken), cancellationToken);
        await Task.WhenAll(roundsTask, runsTask, rowsTask, narrativesTask, briefsTask);

        var rounds = roundsTask.Result;
        var roundIds = rounds.Select(r => r.Id).ToHashSet();
        var runs = runsTask.Result;
        var state = pipeline.StateOf(topic.Id);
        var posts = rowsTask.Result
            .Where(r => r.Label is { Stance: not null } && r.Label.Stance != Stance.OffTopic)
            .Select(r => r with { Rounds = r.Rounds.Where(roundIds.Contains).ToList() })
            .ToList();

        string Snake(Enum? e) => e is null ? "other" : JsonNamingPolicy.SnakeCaseLower.ConvertName(e.ToString());
        string StanceOf(int i) => Snake(posts[i].Label!.Stance);
        string MoodOf(int i) => posts[i].Label!.Sentiment is Sentiment.Mixed or null ? "neutral" : Snake(posts[i].Label!.Sentiment);
        string LanguageOf(int i) => Snake(posts[i].Language);
        var all = Enumerable.Range(0, posts.Count).ToList();
        Dictionary<string, int> Count(IEnumerable<int> items, string[] keys, Func<int, string> key)
        {
            var d = keys.ToDictionary(k => k, _ => 0);
            foreach (var i in items) { var k = key(i); if (d.ContainsKey(k)) d[k]++; }
            return d;
        }

        var postViews = all.Select(i =>
        {
            var p = posts[i]; var l = p.Label!;
            return new PostView(p.Id.ToString(), Snake(p.Platform), LanguageOf(i), p.Text, p.PostedAt,
                p.Rounds.Count > 0 ? $"r{p.Rounds.Max()}" : null, p.NarrativeId?.ToString(),
                new EngagementView(p.Likes, p.Reposts, p.Replies), p.FromFile ? null : p.Url, p.ParentText != null,
                new PostLabelsView(
                    new(StanceOf(i), l.StanceConfidence ?? 0),
                    new(MoodOf(i), l.SentimentConfidence ?? 0),
                    new(Snake(l.Emotion ?? Emotion.None), l.EmotionConfidence ?? 0),
                    new((l.SarcasmProbability ?? 0) >= 0.5f, l.SarcasmConfidence ?? 0)));
        }).ToList();

        // Collection rounds ("snapshots" in the dashboard's code)
        var snapshots = rounds.Select(r =>
        {
            var inRound = all.Where(i => posts[i].Rounds.Contains(r.Id)).ToList();
            return new SnapshotView($"r{r.Id}", $"Round {rounds.IndexOf(r) + 1}", r.FinishedAt,
                inRound.Select(i => posts[i].PostedAt).Min(), inRound.Count,
                Count(inRound, Stances, StanceOf));
        }).ToList();

        var topicView = new TopicView(topic.Id.ToString(), topic.Name, topic.Description ?? "",
            new[] { Language.En, Language.Ur, Language.RomanUr }.ToDictionary(lang => Snake(lang),
                lang => topic.Keywords.Where(k => k.Language == lang).Select(k => k.Keyword).ToList()),
            topic.Accounts.Select(a => new AccountView(Snake(a.Platform), "@" + a.Handle, Snake(a.Category ?? AccountCategory.Commentator))).ToList(),
            snapshots,
            new PipelineView(pipeline.IsBusy(topic.Id), state.State, state.Since, Snake(state.From), runs.Select(r => new PipelineRunView(Snake(r.Stage), Snake(r.Status), r.StartedAt, r.FinishedAt, r.ItemsIn, r.ItemsOut, r.Error)).ToList()),
            new CollectionLimitsView(int.TryParse(config["Collection:MaxPostsPerRound"], out var d) ? d : 150, apify.Value.MaxResultsPerQuery));

        // Overview figures
        float threshold = labelling.Value.ReviewThreshold;
        var totals = new TotalsView(posts.Count, Count(all, Stances, StanceOf), Count(all, Sentiments, MoodOf),
            Count(all, Emotions, i => Snake(posts[i].Label!.Emotion ?? Emotion.None)),
            postViews.Count(p => p.Labels.Sarcasm.Value),
            postViews.Count(p => new[] { p.Labels.Stance.Confidence, p.Labels.Sentiment.Confidence, p.Labels.Emotion.Confidence, p.Labels.Sarcasm.Confidence }.Min() < threshold));
        var volume = all.Where(i => posts[i].PostedAt != null)
            .GroupBy(i => SixHourBin(posts[i].PostedAt!.Value))
            .OrderBy(g => g.Key)
            .Select(g => { var c = Count(g, Stances, StanceOf); return new VolumeBinView(g.Key, c["supportive"], c["neutral"], c["critical"]); })
            .ToList();
        var overview = new OverviewView(totals,
            Languages.ToDictionary(l => l, l => Count(all.Where(i => LanguageOf(i) == l), Stances, StanceOf)),
            volume);

        // Narratives
        var narratives = narrativesTask.Result;
        var byNarrative = all.Where(i => posts[i].NarrativeId != null).ToLookup(i => posts[i].NarrativeId!.Value);
        var narrativeViews = narratives.Select(n =>
        {
            var members = byNarrative[n.Id].ToList();
            return new NarrativeView(n.Id.ToString(), n.Title, n.Summary ?? "",
                KeyTerms(members.SelectMany(i => posts[i].Hashtags)),
                rounds.Select(r => members.Count(i => posts[i].Rounds.Contains(r.Id))).ToList(),
                Count(members, Stances, StanceOf),
                members.Count == 0 ? 0 : (double)members.Count(i => postViews[i].Labels.Sarcasm.Value) / members.Count,
                members.GroupBy(LanguageOf).OrderByDescending(g => g.Count()).Where(g => g.Count() >= members.Count * 0.15)
                    .Select(g => g.Key).Take(3).ToList());
        }).Where(n => n.BySnapshot.Sum() > 0 || rounds.Count == 0).ToList();

        // Briefs, newest first; citations only of posts the dashboard has
        var shown = postViews.Select(p => p.Id).ToHashSet();
        var briefs = briefsTask.Result
            .Select(b => new BriefView(b.Id.ToString(), $"{b.BriefDate:yyyy-MM-dd}T12:00:00+05:00", snapshots.LastOrDefault()?.Id, b.CreatedAt,
                BriefFormat.Parse(b.ContentMarkdown).Select(s => new BriefSectionView(s.Heading,
                    s.Items.Select(i => new BriefItemView(i.Text, i.Cites.Select(c => c.ToString()).Where(shown.Contains).ToList())).ToList())).ToList()))
            .ToList();

        return new DashboardView(topicView, overview, narrativeViews, postViews.Count(p => p.NarrativeId == null), postViews, briefs);
    }

    /// <summary>Runs one query on its own short-lived context, so several can run at the same time.</summary>
    private async Task<T> QueryAsync<T>(Func<PakPulseDbContext, Task<T>> query, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await query(db);
    }

    /// <summary>The start of the 6-hour Pakistan-time window a moment falls in, as UTC.</summary>
    private static DateTime SixHourBin(DateTime utc)
    {
        var local = utc + Pakistan;
        var start = new DateTime(local.Year, local.Month, local.Day, local.Hour / 6 * 6, 0, 0, DateTimeKind.Utc);
        return start - Pakistan;
    }

    /// <summary>A narrative's most used hashtags, tagged Urdu if written in Urdu script.</summary>
    private static List<KeyTermView> KeyTerms(IEnumerable<string> hashtags) =>
        hashtags.GroupBy(h => h, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).Take(4)
            .Select(g => new KeyTermView("#" + g.Key, g.Key.Any(c => c is >= '\u0600' and <= '\u06FF') ? "ur" : "en"))
            .ToList();
}
