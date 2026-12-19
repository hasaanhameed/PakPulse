namespace PakPulse.Core.Algorithms;

/// <summary>
/// Finds every place one keyword (the pattern) appears in a text.
/// Naive, KMP and Rabin-Karp all implement it, so they can be swapped and compared.
/// The text and pattern should already be normalised (e.g. lower case).
/// </summary>
public interface IStringMatcher
{
    string Pattern { get; }

    /// <summary>Start index of every occurrence of <see cref="Pattern"/> in <paramref name="text"/>, overlaps included.</summary>
    List<int> FindAll(string text, OperationCounter? counter = null);
}
