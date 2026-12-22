using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PakPulse.Core.Briefs;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure;
using PakPulse.Infrastructure.Briefs;
using PakPulse.Infrastructure.Cleaning;
using PakPulse.Infrastructure.Collection;
using PakPulse.Infrastructure.Dashboard;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Embeddings;
using PakPulse.Infrastructure.Logs;
using PakPulse.Infrastructure.Narratives;
using PakPulse.Infrastructure.Pipeline;
using PakPulse.Infrastructure.Topics;
using PakPulse.Infrastructure.Labelling;
using PakPulse.Infrastructure.Llm;

var builder = WebApplication.CreateBuilder(args);

// The connection string comes from user secrets on each laptop, never from committed files.
var connectionString = builder.Configuration.GetConnectionString("PakPulse")
    ?? throw new InvalidOperationException("Connection string 'PakPulse' is missing. Set it with dotnet user-secrets.");
builder.Services.AddInfrastructure(connectionString);   // register the database and services (DI)

// Options pattern: copy config sections into typed settings classes. The AI service's key comes from user secrets
// under its own name ("OpenRouter:ApiKey"); PostConfigure copies it in after the "Llm" section is read.
builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("Llm"));
builder.Services.PostConfigure<LlmOptions>(o =>
{
    if (string.IsNullOrWhiteSpace(o.ApiKey)) o.ApiKey = builder.Configuration[$"{o.Provider}:ApiKey"] ?? "";
});
builder.Services.Configure<ApifyOptions>(builder.Configuration.GetSection("Apify"));   // Apify:Token from user secrets
builder.Services.Configure<YouTubeOptions>(builder.Configuration.GetSection("YouTube"));   // YouTube:ApiKey from user secrets
builder.Services.Configure<LabellingOptions>(builder.Configuration.GetSection("Labelling"));
builder.Services.Configure<EmbeddingOptions>(builder.Configuration.GetSection("Embeddings"));
builder.Services.Configure<NarrativeOptions>(builder.Configuration.GetSection("Narratives"));

// Enums travel as snake_case text in JSON, the same as in the database: Language.RomanUr <-> "roman_ur".
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower)));

var app = builder.Build();

app.MapGet("/health/db", async (PakPulseDbContext db) =>   // db is supplied by DI
    await db.Database.CanConnectAsync()
        ? Results.Ok("Database connection OK")
        : Results.Problem("Cannot reach the database"));

// ----- Topics -----

app.MapPost("/topics", async (NewTopic body, PakPulseDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(body.Name)) return Results.BadRequest("The topic needs a name.");
    var keywords = (body.Keywords ?? []).Where(k => !string.IsNullOrWhiteSpace(k.Keyword)).ToList();
    if (keywords.Any(k => k.Language is not (Language.En or Language.Ur or Language.RomanUr)))
        return Results.BadRequest("Keywords must be English, Urdu or Roman Urdu.");
    var topic = new Topic
    {
        Name = body.Name.Trim(),
        Description = body.Description,
        Keywords = keywords.Select(k => new TopicKeyword { Keyword = k.Keyword.Trim(), Language = k.Language })
            .DistinctBy(k => k.Keyword.ToLowerInvariant()).ToList(),   // once per topic, whatever the language
    };
    db.Topics.Add(topic);
    await db.SaveChangesAsync();
    return Results.Created($"/topics/{topic.Id}", new { topic.Id });
});

// Kept in memory until the next database write (ReadCache): the dashboard asks for it on every page.
app.MapGet("/topics", async (PakPulseDbContext db, ReadCache cache) =>
    await cache.GetOrCreateAsync("topics", () => db.Topics
        .OrderBy(t => t.Id)
        .Select(t => new { t.Id, t.Name, t.IsActive, Keywords = t.Keywords.Count, Posts = t.Posts.Count, Rounds = t.CollectionRounds.Count })
        .ToListAsync()));

// ----- Collection -----

// Runs one collection round. test=true marks it as a trial run (D-007: test on ~100 posts first).
app.MapPost("/topics/{topicId:long}/collect", async (long topicId, CollectionRunner runner, int maxPosts = 100, bool test = true) =>
{
    try
    {
        return Results.Ok(await runner.RunAsync(topicId, maxPosts, test));
    }
    catch (KeyNotFoundException e)
    {
        return Results.NotFound(e.Message);
    }
    catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException)
    {
        // The source failed (e.g. the scraper was busy). The round is already marked failed in the database.
        return Results.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway);
    }
});

// Repairs posts collected without their text: looks them up by link and sets them back to "new" (costs a little).
app.MapPost("/topics/{topicId:long}/refill", async (long topicId, PostRefiller refiller) =>
{
    try { return Results.Ok(await refiller.RunAsync(topicId)); }
    catch (Exception e) when (e is InvalidOperationException or TimeoutException or HttpRequestException)
    {
        return Results.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway);
    }
});

// ----- Cleaning -----

// Cleans the topic's new posts and tags their language. Posts already cleaned are left alone.
app.MapPost("/topics/{topicId:long}/clean", async (long topicId, PostCleaner cleaner) =>
{
    try
    {
        return Results.Ok(await cleaner.RunAsync(topicId));
    }
    catch (KeyNotFoundException e)
    {
        return Results.NotFound(e.Message);
    }
});

// ----- Labelling -----

// Labels clean posts that have no label yet. test=true marks a trial run (start with ~100 posts).
app.MapPost("/topics/{topicId:long}/label", async (long topicId, PostLabeller labeller, int maxPosts = 100, bool test = true) =>
{
    try
    {
        return Results.Ok(await labeller.RunAsync(topicId, maxPosts, test));
    }
    catch (KeyNotFoundException e)
    {
        return Results.NotFound(e.Message);
    }
    catch (HttpRequestException e)
    {
        return Results.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway);
    }
});

// ----- Embeddings and narratives -----

// Stores an embedding for each clean post that has none yet (local open-source model, no cost).
app.MapPost("/topics/{topicId:long}/embed", async (long topicId, PostEmbedder embedder) =>
{
    try { return Results.Ok(await embedder.RunAsync(topicId)); }
    catch (KeyNotFoundException e) { return Results.NotFound(e.Message); }
});

// Groups the topic's embedded posts into narratives, replacing the previous ones.
app.MapPost("/topics/{topicId:long}/narratives", async (long topicId, NarrativeBuilder builder) =>
{
    try { return Results.Ok(await builder.RunAsync(topicId)); }
    catch (KeyNotFoundException e) { return Results.NotFound(e.Message); }
    catch (InvalidOperationException e) { return Results.BadRequest(e.Message); }
    catch (HttpRequestException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway); }
});

// The topic's narratives, biggest first, each with its example (most-engaged) posts.
app.MapGet("/topics/{topicId:long}/narratives", async (long topicId, PakPulseDbContext db) =>
    await db.Narratives
        .Where(n => n.TopicId == topicId)
        .OrderByDescending(n => n.PostCount)
        .Select(n => new
        {
            n.Id, n.Title, n.Summary, n.PostCount, n.ShareLatestRound, n.SharePreviousRound, n.GrowthScore, n.IsEmerging,
            Examples = n.NarrativePosts.Where(np => np.IsRepresentative)
                .OrderByDescending(np => np.Post.Likes + np.Post.Reposts + np.Post.Replies + np.Post.Quotes)
                .Select(np => new { np.Post.Id, np.Post.Text, np.Post.Url, np.Post.Likes, np.Post.Reposts }),
        })
        .ToListAsync());

// ----- Daily brief -----

// Writes today's brief for the topic (replacing today's earlier one, if any).
app.MapPost("/topics/{topicId:long}/brief", async (long topicId, BriefWriter writer) =>
{
    try { return Results.Ok(await writer.RunAsync(topicId)); }
    catch (KeyNotFoundException e) { return Results.NotFound(e.Message); }
    catch (InvalidOperationException e) { return Results.BadRequest(e.Message); }
    catch (HttpRequestException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway); }
});

// The topic's latest brief, as sections of claims, plus the posts it cites.
app.MapGet("/topics/{topicId:long}/brief", async (long topicId, PakPulseDbContext db) =>
{
    var brief = await db.Briefs.Where(b => b.TopicId == topicId).OrderByDescending(b => b.BriefDate).ThenByDescending(b => b.Id)
        .FirstOrDefaultAsync();
    if (brief is null) return Results.NotFound("No brief yet.");

    var posts = await db.BriefCitations.Where(c => c.BriefId == brief.Id)
        .Select(c => new
        {
            c.Post.Id, c.Post.Text, c.Post.Url, c.Post.Language, c.Post.Likes,
            Stance = c.Post.Labels.Where(l => l.IsCurrent).Select(l => l.Stance).FirstOrDefault(),
            Sentiment = c.Post.Labels.Where(l => l.IsCurrent).Select(l => l.Sentiment).FirstOrDefault(),
        })
        .ToListAsync();
    return Results.Ok(new { brief.Id, brief.BriefDate, brief.Model, brief.CreatedAt, Sections = BriefFormat.Parse(brief.ContentMarkdown), Posts = posts });
});

// ----- Saving from the dashboard -----

// The topic form: name, description, and the full keyword and account lists (they replace the old ones).
app.MapPut("/topics/{topicId:long}", async (long topicId, TopicInput body, TopicEditor editor) =>
{
    try { await editor.UpdateAsync(topicId, body); return Results.NoContent(); }
    catch (KeyNotFoundException e) { return Results.NotFound(e.Message); }
    catch (ArgumentException e) { return Results.BadRequest(e.Message); }
});

// The review queue: an analyst confirms or corrects a post's labels.
app.MapPost("/posts/{postId:long}/review", async (long postId, ReviewInput body, HumanReview review) =>
{
    try { await review.SaveAsync(postId, body); return Results.NoContent(); }
    catch (KeyNotFoundException e) { return Results.NotFound(e.Message); }
    catch (ArgumentException e) { return Results.BadRequest(e.Message); }
});

// "Collect now": queue the whole pipeline (collect, clean, label, embed, narratives, brief) to run in the background.
// 202 Accepted = started; it finishes later. The dashboard shows progress from pipeline_runs.
// collect=false: don't collect new posts; fill in posts that came without text, then process what is there.
// maxPosts (100 to 1000, from the dashboard's slider): most posts to collect; without it, Collection:MaxPostsPerRound.
app.MapPost("/topics/{topicId:long}/pipeline", async (long topicId, PipelineQueue queue, PakPulseDbContext db, bool collect = true, int? maxPosts = null) =>
{
    if (maxPosts is < 100 or > 1000) return Results.BadRequest("Posts to fetch must be between 100 and 1,000.");
    if (!await db.Topics.AnyAsync(t => t.Id == topicId)) return Results.NotFound($"Topic {topicId} not found.");
    return queue.TryEnqueue(topicId, collect, maxPosts)
        ? Results.Accepted()
        : Results.Conflict("A run for this topic is already queued or running.");
});

// "Resume" on the dashboard's timeline: runs the pipeline again from a step that failed or didn't start, without
// collecting. from: clean, label, embed, narratives or brief. Each step works on what is already saved.
app.MapPost("/topics/{topicId:long}/pipeline/resume", async (long topicId, string from, PipelineQueue queue, PakPulseDbContext db) =>
{
    // TryParse also accepts numbers ("3"), so those are refused too.
    if (char.IsDigit(from[0]) || !Enum.TryParse<PipelineStage>(from, ignoreCase: true, out var stage)
        || stage is not (PipelineStage.Clean or PipelineStage.Label or PipelineStage.Embed or PipelineStage.Narratives or PipelineStage.Brief))
        return Results.BadRequest("That step can't be resumed.");
    if (!await db.Topics.AnyAsync(t => t.Id == topicId)) return Results.NotFound($"Topic {topicId} not found.");
    return queue.TryEnqueue(topicId, collectNew: false, from: stage)
        ? Results.Accepted()
        : Results.Conflict("A run for this topic is already queued or running.");
});

// "Cancel" on the dashboard: drops a queued run, or stops a running one after its current call (202 either way).
app.MapPost("/topics/{topicId:long}/pipeline/cancel", (long topicId, PipelineQueue queue) =>
    queue.Cancel(topicId) == CancelOutcome.NothingToCancel
        ? Results.Conflict("Nothing is queued or running for this topic.")
        : Results.Accepted());

// ----- Dashboard -----

// Everything the dashboard shows, in its own shapes (app/frontend/src/lib/types.ts). Default: the newest active topic.
app.MapGet("/dashboard", async (DashboardReader reader, long? topicId) =>
    await reader.ReadAsync(topicId) is { } view ? Results.Ok(view) : Results.NotFound("No topic yet."));

// The Logs page: every pipeline run for a topic, newest first, with its steps, cost, what the round brought in
// and the stance of its posts. Read only, from what the pipeline already saves.
app.MapGet("/topics/{topicId:long}/logs", async (long topicId, RunLogReader reader) =>
    await reader.ReadAsync(topicId) is { } logs
        ? Results.Ok(logs)
        : Results.NotFound($"Topic {topicId} not found."));

app.Run();

// Request bodies
record NewTopic(string Name, string? Description, List<NewKeyword> Keywords);
record NewKeyword(string Keyword, Language Language);
