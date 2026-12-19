namespace PakPulse.Core.Embeddings;

/// <summary>
/// Turns texts into embeddings: lists of numbers where texts with similar meaning get similar numbers.
/// Used to group posts into narratives. Behind an interface so the model can be swapped (like D-015).
/// </summary>
public interface IEmbedder
{
    /// <summary>The model's name, saved with each embedding.</summary>
    string Model { get; }

    /// <summary>One vector per text, in the same order. Vectors have length 1, so cosine similarity is a dot product.</summary>
    Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default);
}
