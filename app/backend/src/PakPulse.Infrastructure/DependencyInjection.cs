using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PakPulse.Core.Collection;
using PakPulse.Core.Embeddings;
using PakPulse.Core.Labelling;
using PakPulse.Infrastructure.Embeddings;
using PakPulse.Infrastructure.Narratives;
using PakPulse.Infrastructure.Briefs;
using PakPulse.Infrastructure.Cleaning;
using PakPulse.Infrastructure.Collection;
using PakPulse.Infrastructure.Dashboard;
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
    /// <param name="xSource">"apify" for real X posts (ApifyXCollector), "mock" for the 500 fictional tweets (MockXCollector).</param>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString, string xSource = "mock")
    {
        services.AddDbContext<PakPulseDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.UseVector())
            .UseSnakeCaseNamingConvention());

        // Scoped, like the DbContext they use: one instance per request.
        services.AddScoped<PostIngestion>();
        services.AddScoped<CollectionRunner>();
        services.AddScoped<PostCleaner>();
        services.AddScoped<PostLabeller>();
        services.AddScoped<PostEmbedder>();
        services.AddScoped<NarrativeBuilder>();
        services.AddScoped<BriefWriter>();
        services.AddScoped<DashboardReader>();
        services.AddScoped<TopicEditor>();
        services.AddScoped<HumanReview>();

        // "Collect now": a shared queue, and a background worker that runs the whole pipeline for each queued topic.
        services.AddSingleton<PipelineQueue>();
        services.AddHostedService<PipelineWorker>();

        // Singleton: one copy of the 470 MB embedding model for the whole app, loaded on first use.
        services.AddSingleton<IEmbedder, E5Embedder>();

        // The LLM provider (D-012). AddHttpClient gives GroqClient a managed HttpClient (IHttpClientFactory).
        services.AddHttpClient<ILlmClient, GroqClient>(http =>
        {
            http.BaseAddress = new Uri("https://api.groq.com/openai/v1/");
            http.Timeout = TimeSpan.FromMinutes(3);
        });

        // The X source (D-015: one class per source, chosen here). Setting: Collection:XSource.
        if (xSource.Equals("apify", StringComparison.OrdinalIgnoreCase))
            services.AddHttpClient<ISourceCollector, ApifyXCollector>(http =>
            {
                http.BaseAddress = new Uri("https://api.apify.com/v2/");
                http.Timeout = TimeSpan.FromMinutes(2);   // per call; a run is waited for in 60-second checks
            });
        else
            services.AddScoped<ISourceCollector, MockXCollector>();

        return services;
    }
}
