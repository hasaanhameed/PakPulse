namespace PakPulse.Core.Enums;

/// <summary>Where a raw post came from.</summary>
public enum RawSource
{
    FileImport,
    Apify,
    TwitterapiIo,
    ThreadsApi,
    Custom,

    /// <summary>The official YouTube Data API v3 (stored as "youtube_api").</summary>
    YoutubeApi
}
