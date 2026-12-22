using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PakPulse.Core.Collection;
using PakPulse.Core.Embeddings;
using PakPulse.Core.Labelling;
using PakPulse.Infrastructure.Embeddings;
using PakPulse.Infrastructure.Narratives;
using PakPulse.Infrastructure.Briefs;
using PakPulse.Infrastructure.Cleaning;
using PakPulse.Infrastructure.Collection;
using PakPulse.Infrastructure.Dashboard;
using PakPulse.Infrastructure.Logs;
using PakPulse.Infrastructure.Data;
using PakPulse.Infrastructure.Labelling;
using PakPulse.Infrastructure.Llm;
using PakPulse.Infrastructure.Pipeline;
using PakPulse.Infrastructure.Topics;

namespace PakPulse.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the database so other classes can ask for a PakPulseDbContext.
    /// The Api calls this once at startup: builder.Services.AddInfrastructure(connectionString).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        // A factory also registers PakPulseDbContext itself (scoped), so classes that ask for one still get one.
        // The readers use the factory to open several short-lived contexts and run their queries at the same time:
        // one context can run only one query at a time, and each query waits ~0.1 s for the database (NOTES).
        services.AddDbContextFactory<PakPulseDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql.UseVector())
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(provider.GetRequiredService<CacheInvalidationInterceptor>()));   // clears ReadCache on every write

        // The dashboard's reads, kept in memory until the next database write (D-031).
        services.AddMemoryCache();
        services.AddSingleton<ReadCache>();
        services.AddSingleton<CacheInvalidationInterceptor>();

        // Scoped, like the DbContext they use: one instance per request.
        services.AddScoped<PostIngestion>();
        services.AddScoped<CollectionRunner>();
        services.AddScoped<PostRefiller>();
        services.AddScoped<PostCleaner>();
        services.AddScoped<PostLabeller>();
        services.AddScoped<PostEmbedder>();
        services.AddScoped<NarrativeBuilder>();
        services.AddScoped<BriefWriter>();
        services.AddScoped<DashboardReader>();
        services.AddScoped<RunLogReader>();
        services.AddScoped<TopicEditor>();
        services.AddScoped<HumanReview>();

        // "Collect now": a shared queue, and a background worker that runs the whole pipeline for each queued topic.
        services.AddSingleton<PipelineQueue>();
        services.AddHostedService<PipelineWorker>();

        // Singleton: one copy of the 470 MB embedding model for the whole app, loaded on first use.
        services.AddSingleton<IEmbedder, E5Embedder>();

        // The LLM provider (D-012, D-029): an OpenAI-compatible API, OpenRouter by default (Llm:BaseUrl).
        // AddHttpClient gives LlmClient a managed HttpClient (IHttpClientFactory).
        services.AddHttpClient<ILlmClient, LlmClient>((provider, http) =>
        {
            http.BaseAddress = new Uri(provider.GetRequiredService<IOptions<LlmOptions>>().Value.BaseUrl);
            http.Timeout = TimeSpan.FromMinutes(3);
        });

        // The sources (D-015: one class per source). Each is registered as itself (PostRefiller needs the X one) and as an
        // ISourceCollector; CollectionRunner asks for IEnumerable<ISourceCollector> and gets them all, in this order.
        services.AddHttpClient<ApifyXCollector>(http =>
        {
            http.BaseAddress = new Uri("https://api.apify.com/v2/");
            http.Timeout = TimeSpan.FromMinutes(2);   // per call; a run is waited for in 60-second checks
        });
        services.AddTransient<ISourceCollector>(s => s.GetRequiredService<ApifyXCollector>());

        // YouTube comments (D-030): the official YouTube Data API v3. Skipped while YouTube:ApiKey is not set.
        services.AddHttpClient<YouTubeCommentCollector>(http =>
        {
            http.BaseAddress = new Uri("https://www.googleapis.com/youtube/v3/");
            http.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddTransient<ISourceCollector>(s => s.GetRequiredService<YouTubeCommentCollector>());

        return services;
    }
}
