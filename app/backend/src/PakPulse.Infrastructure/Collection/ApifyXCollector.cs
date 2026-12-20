using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PakPulse.Core.Collection;
using PakPulse.Core.Enums;

namespace PakPulse.Infrastructure.Collection;

/// <summary>Settings from the "Apify" section of configuration. Token comes from user secrets ("Apify:Token").</summary>
public class ApifyOptions
{
    public string Token { get; set; } = "";

    /// <summary>
    /// The X scraper (D-002, D-027). lance_api/x-tweet-scraper-api ($0.30 per 1,000; up to 19 tweets per keyword on the
    /// free plan) since 2026-12-19, when xquik/x-tweet-scraper ($0.15 per 1,000) kept failing with its service busy.
    /// Both are supported: each has its own input shape and parser below.
    /// </summary>
    public string Actor { get; set; } = "lance_api~x-tweet-scraper-api";

    /// <summary>lance_api: most tweets per keyword (19 on Apify's free plan, up to 800 on paid plans).</summary>
    public int MaxResultsPerQuery { get; set; } = 19;

    /// <summary>"Latest" (newest first) or "Top".</summary>
    public string QueryType { get; set; } = "Latest";

    /// <summary>Hard spending cap per run: Apify stops charging at this amount. Never raise without approval (root rule 4).</summary>
    public decimal MaxChargeUsdPerRun { get; set; } = 1.0m;

    /// <summary>How long to wait for a run before giving up.</summary>
    public int TimeoutMinutes { get; set; } = 20;
}

/// <summary>
/// Collects X posts through the xquik Apify actor (D-001: no scraping of our own; D-002: a pay-per-result service).
/// Starts a run with the topic's keywords (and "from:handle" for key accounts), waits for it, reads the results and
/// turns each row into the common post format with <see cref="XquikTweetParser"/>.
/// Retweets are left out by the actor and the parser (D-007). The run's cost is returned and saved as a spend entry.
/// </summary>
public class ApifyXCollector(HttpClient http, IOptions<ApifyOptions> options, ILogger<ApifyXCollector> logger) : ISourceCollector
{
    private const int PageSize = 1000;

    public Platform Platform => Platform.X;
    public RawSource Source => RawSource.Apify;

    public async Task<CollectionResult> CollectAsync(CollectionRequest request, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        var keywords = request.Keywords.Select(k => k.Trim()).Where(k => k.Length > 0).Distinct().ToList();
        var handles = request.AccountHandles.Select(h => h.Trim().TrimStart('@')).Where(h => h.Length > 0).Distinct().ToList();
        if (keywords.Count + handles.Count == 0) throw new InvalidOperationException("The topic has no keywords or key accounts to collect.");
        bool lance = o.Actor.StartsWith("lance_api", StringComparison.OrdinalIgnoreCase);

        object input = lance
            // One search per keyword (and one per key account), sharing the round's post limit, newest first.
            ? LanceInput(keywords, handles, o.QueryType, Math.Clamp((int)Math.Ceiling(request.MaxPosts / (double)(keywords.Count + handles.Count)), 1, o.MaxResultsPerQuery))
            // xquik: search terms (accounts as from:handle) with one limit for the whole run
            : new { searchTerms = keywords.Concat(handles.Select(h => $"from:{h}")).ToList(), queryType = o.QueryType, maxItems = request.MaxPosts };
        var (posts, cost, runId) = await RunAsync(input, lance, $"{keywords.Count + handles.Count} searches, up to {request.MaxPosts} posts", cancellationToken);

        if (posts.Count == 0)
            throw new CollectionFailedException($"Apify run {runId} returned no tweets (cost ${cost:0.0000}). The actor may be busy: try again later.", cost);

        // lance_api's searches return about half their English results as empty shells: an id and a link but no text
        // or date (seen 2026-12-19). Looking those tweets up by link fills them in.
        if (lance)
        {
            var empty = posts.Where(p => p.Text.Length == 0 && p.Url != null).ToList();
            if (empty.Count > 0)
            {
                // The search is already paid for: if filling in fails, keep its results as they are.
                List<CollectedPost> filled;
                try
                {
                    (filled, var lookupCost) = await LookupAsync(empty.Select(p => p.Url!).ToList(), cancellationToken);
                    cost += lookupCost;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    if (ex is CollectionFailedException f) cost += f.CostUsd;
                    logger.LogWarning(ex, "Filling in {Empty} empty tweets failed; keeping the search results unfilled", empty.Count);
                    filled = [];
                }
                var byId = filled.Where(p => p.Text.Length > 0).GroupBy(p => p.PlatformPostId).ToDictionary(g => g.Key, g => g.First());
                posts = posts.Select(p => byId.GetValueOrDefault(p.PlatformPostId) ?? p).ToList();
                logger.LogInformation("Filled in {Filled} of {Empty} empty tweets by link", empty.Count(p => byId.ContainsKey(p.PlatformPostId)), empty.Count);
            }
        }

        return new CollectionResult { Posts = posts, CostUsd = cost };
    }

    /// <summary>
    /// Fetches tweets by their links (lance_api). Used to fill in tweets a search returned without text.
    /// The free plan limits lookups per minute (FREE_USER_MINUTE_LIMIT, seen 2026-12-19), so links go in batches of 20
    /// and the ones that come back empty are tried again after a minute, up to three rounds. Refused lookups cost nothing.
    /// </summary>
    public async Task<(List<CollectedPost> Posts, decimal CostUsd)> LookupAsync(IReadOnlyList<string> urls, CancellationToken cancellationToken = default)
    {
        var found = new Dictionary<string, CollectedPost>();   // by link
        var remaining = urls.Distinct().ToList();
        decimal cost = 0;
        for (int round = 1; round <= 3 && remaining.Count > 0; round++)
        {
            if (round > 1)
            {
                logger.LogInformation("Waiting a minute before retrying {Count} lookups (free-plan limit)", remaining.Count);
                await Task.Delay(TimeSpan.FromSeconds(65), cancellationToken);
            }
            foreach (var chunk in remaining.Chunk(20))
            {
                var (posts, chunkCost, _) = await RunAsync(new { tweetUrls = chunk }, lance: true, $"{chunk.Length} lookups", cancellationToken);
                cost += chunkCost;
                foreach (var p in posts.Where(p => p.Text.Length > 0 && p.Url != null)) found[p.Url!] = p;
            }
            remaining = remaining.Where(u => !found.ContainsKey(u) && !found.Values.Any(p => SameTweet(p.Url!, u))).ToList();
        }
        return (found.Values.ToList(), cost);
    }

    /// <summary>Links can differ in the handle part (x.com/a/status/1 vs x.com/b/status/1): compare the tweet id.</summary>
    private static bool SameTweet(string a, string b) => a.Split('/').Last() == b.Split('/').Last();

    /// <summary>Starts one actor run, waits for it, and returns its parsed posts and cost.</summary>
    private async Task<(List<CollectedPost> Posts, decimal Cost, string RunId)> RunAsync(object input, bool lance, string what, CancellationToken cancellationToken)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.Token))
            throw new InvalidOperationException("Apify:Token is missing. Set it with dotnet user-secrets.");
        var actor = lance ? "lance_api~x-tweet-scraper-api" : o.Actor;

        // Start the run. maxTotalChargeUsd is Apify's own hard cap: it cannot spend more than this.
        var cap = o.MaxChargeUsdPerRun.ToString(CultureInfo.InvariantCulture);
        var started = await SendAsync(HttpMethod.Post, $"acts/{actor}/runs?maxTotalChargeUsd={cap}", input, cancellationToken);
        var runId = started.GetProperty("id").GetString()!;
        logger.LogInformation("Apify run {RunId} ({Actor}) started: {What}, cap ${Cap}", runId, actor, what, cap);

        // Wait for it to finish. waitForFinish makes Apify hold each check open for up to 60 seconds.
        var deadline = DateTime.UtcNow.AddMinutes(o.TimeoutMinutes);
        var run = started;
        try
        {
            while (run.GetProperty("status").GetString() is "READY" or "RUNNING")
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException($"Apify run {runId} took longer than {o.TimeoutMinutes} minutes.");
                run = await SendAsync(HttpMethod.Get, $"actor-runs/{runId}?waitForFinish=60", null, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelled from the dashboard: an Apify run keeps going (and charging) on its own, so stop it too.
            decimal spent = 0;
            try
            {
                using var abortTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var aborted = await SendAsync(HttpMethod.Post, $"actor-runs/{runId}/abort", null, abortTimeout.Token);
                spent = aborted.TryGetProperty("usageTotalUsd", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetDecimal() : 0;
                logger.LogInformation("Apify run {RunId} aborted (cancelled), ${Cost}", runId, spent);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not abort Apify run {RunId}: stop it in the Apify console", runId);
            }
            throw new CollectionFailedException($"Cancelled; Apify run {runId} was stopped (cost ${spent:0.0000}).", spent);
        }

        var status = run.GetProperty("status").GetString();
        decimal cost = run.TryGetProperty("usageTotalUsd", out var usd) && usd.ValueKind == JsonValueKind.Number ? usd.GetDecimal() : 0;
        if (status != "SUCCEEDED")
            throw new CollectionFailedException($"Apify run {runId} ended with status {status} (cost ${cost:0.0000}).", cost);

        // Read every result, a page at a time
        var datasetId = run.GetProperty("defaultDatasetId").GetString()!;
        var posts = new List<CollectedPost>();
        for (int offset = 0; ; offset += PageSize)
        {
            using var page = JsonDocument.Parse(await GetStringAsync($"datasets/{datasetId}/items?format=json&offset={offset}&limit={PageSize}", cancellationToken));
            int rows = page.RootElement.GetArrayLength();
            posts.AddRange(page.RootElement.EnumerateArray().Select(row => lance ? LanceTweetParser.Parse(row) : XquikTweetParser.Parse(row)).OfType<CollectedPost>());
            if (rows < PageSize) break;
        }
        logger.LogInformation("Apify run {RunId}: {Posts} posts, ${Cost}", runId, posts.Count, cost);
        return (posts, cost, runId);
    }

    /// <summary>lance_api rejects empty lists, so a list is sent only when it has something in it.</summary>
    private static Dictionary<string, object> LanceInput(List<string> keywords, List<string> handles, string sort, int maxResults)
    {
        var input = new Dictionary<string, object> { ["sort"] = sort.ToLowerInvariant(), ["maxResults"] = maxResults };
        if (keywords.Count > 0) input["searchQueries"] = keywords;
        if (handles.Count > 0) input["profiles"] = handles;
        return input;
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        message.Headers.Authorization = new("Bearer", options.Value.Token);
        using var response = await http.SendAsync(message, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Apify returned {(int)response.StatusCode}: {text}", null, response.StatusCode);
        return JsonDocument.Parse(text).RootElement.GetProperty("data").Clone();
    }

    private async Task<string> GetStringAsync(string path, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, path);
        message.Headers.Authorization = new("Bearer", options.Value.Token);
        using var response = await http.SendAsync(message, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }
}
