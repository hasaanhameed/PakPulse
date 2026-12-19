using System.Text.Json;
using PakPulse.Core.Collection;
using PakPulse.Core.Enums;

namespace PakPulse.Infrastructure.Collection;

/// <summary>
/// Stands in for the real X collector while the Apify actors are down. Reads 500 fictional tweets
/// from MockData/x-mock-tweets.json, which is in the xquik actor's output shape, so the same parser
/// handles mock and real data. Costs nothing. The request's keywords are ignored.
/// </summary>
public class MockXCollector : ISourceCollector
{
    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "Collection", "MockData", "x-mock-tweets.json");

    public Platform Platform => Platform.X;
    public RawSource Source => RawSource.FileImport;

    public async Task<CollectionResult> CollectAsync(CollectionRequest request, CancellationToken cancellationToken = default)
    {
        await using var file = File.OpenRead(FilePath);
        using var doc = await JsonDocument.ParseAsync(file, cancellationToken: cancellationToken);

        var posts = doc.RootElement.EnumerateArray()
            .Select(XquikTweetParser.Parse)
            .OfType<CollectedPost>()
            .Take(request.MaxPosts)
            .ToList();

        return new CollectionResult { Posts = posts, CostUsd = 0 };
    }
}
