namespace PakPulse.Core.Enums;

/// <summary>The social media platform a post or account is on.</summary>
public enum Platform
{
    X,
    Instagram,
    Threads,

    /// <summary>Comments on YouTube videos (stored as "youtube"; spelled Youtube so the snake_case name has no underscore).</summary>
    Youtube
}
