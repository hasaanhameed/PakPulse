namespace PakPulse.Core.Algorithms;

/// <summary>
/// Knuth-Morris-Pratt. A prefix table built once per keyword says how far to fall back
/// after a mismatch, so the text is never re-read.
/// Time: O(m) to build the table, then O(n) per text. Space: O(m).
/// Build one matcher per keyword and reuse it for every post.
/// </summary>
public sealed class KmpMatcher : IStringMatcher
{
    private readonly int[] _prefix;

    public KmpMatcher(string pattern)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        Pattern = pattern;
        _prefix = BuildPrefixTable(pattern);
    }

    public string Pattern { get; }

    public List<int> FindAll(string text, OperationCounter? counter = null)
    {
        var matches = new List<int>();
        int m = Pattern.Length;
        int q = 0; // how many pattern characters currently match

        for (int i = 0; i < text.Length; i++)
        {
            while (true)
            {
                counter?.Add();
                if (Pattern[q] == text[i]) { q++; break; }
                if (q == 0) break;
                q = _prefix[q - 1];
            }

            if (q == m)
            {
                matches.Add(i - m + 1);
                q = _prefix[q - 1];
            }
        }

        return matches;
    }

    /// <summary>
    /// prefix[q] = length of the longest proper prefix of pattern[0..q] that is also a suffix of it.
    /// </summary>
    private static int[] BuildPrefixTable(string pattern)
    {
        var prefix = new int[pattern.Length];
        int k = 0;

        for (int q = 1; q < pattern.Length; q++)
        {
            while (k > 0 && pattern[k] != pattern[q]) k = prefix[k - 1];
            if (pattern[k] == pattern[q]) k++;
            prefix[q] = k;
        }

        return prefix;
    }
}
