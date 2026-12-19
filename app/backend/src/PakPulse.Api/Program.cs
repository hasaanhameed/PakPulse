using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure;
using PakPulse.Infrastructure.Cleaning;
using PakPulse.Infrastructure.Collection;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Labelling;
using PakPulse.Infrastructure.Llm;

var builder = WebApplication.CreateBuilder(args);

// The connection string comes from user secrets on each laptop, never from committed files.
var connectionString = builder.Configuration.GetConnectionString("PakPulse")
    ?? throw new InvalidOperationException("Connection string 'PakPulse' is missing. Set it with dotnet user-secrets.");
builder.Services.AddInfrastructure(connectionString);   // register the database (DI)

// Options pattern: copy config sections into typed settings classes. Groq:ApiKey comes from user secrets.
builder.Services.Configure<GroqOptions>(builder.Configuration.GetSection("Groq"));
builder.Services.Configure<LabellingOptions>(builder.Configuration.GetSection("Labelling"));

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
    var topic = new Topic
    {
        Name = body.Name,
        Description = body.Description,
        Keywords = body.Keywords.Select(k => new TopicKeyword { Keyword = k.Keyword, Language = k.Language }).ToList(),
    };
    db.Topics.Add(topic);
    await db.SaveChangesAsync();
    return Results.Created($"/topics/{topic.Id}", new { topic.Id });
});

app.MapGet("/topics", async (PakPulseDbContext db) =>
    await db.Topics
        .OrderBy(t => t.Id)
        .Select(t => new { t.Id, t.Name, t.IsActive, Keywords = t.Keywords.Count, Posts = t.Posts.Count, Rounds = t.CollectionRounds.Count })
        .ToListAsync());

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

app.Run();

// Request bodies
record NewTopic(string Name, string? Description, List<NewKeyword> Keywords);
record NewKeyword(string Keyword, Language Language);
