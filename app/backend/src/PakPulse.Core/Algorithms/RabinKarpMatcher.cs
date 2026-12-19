namespace PakPulse.Core.Algorithms;

/// <summary>
/// Rabin-Karp. Compares a rolling hash of each text window with the pattern's hash, and
/// checks characters only when the hashes are equal (a hash match can be a collision).
/// Time: O(n + m) expected, O(n · m) worst case when many hashes collide. Space: O(1).
/// </summary>
public sealed class RabinKarpMatcher : IStringMatcher
{
    private const long Base = 131;
    private const long Modulus = 1_000_000_007;

    private readonly long _patternHash;
    private readonly long _highPower; // Base^(m-1) mod Modulus: the weight of the character leaving the window

    public RabinKarpMatcher(string pattern)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        Pattern = pattern;
        _patternHash = Hash(pattern, pattern.Length);

        _highPower = 1;
        for (int i = 1; i < pattern.Length; i++) _highPower = _highPower * Base % Modulus;
    }

    public string Pattern { get; }

    public List<int> FindAll(string text, OperationCounter? counter = null)
    {
        var matches = new List<int>();
        int n = text.Length, m = Pattern.Length;
        if (n < m) return matches;

        long windowHash = Hash(text, m);

        for (int shift = 0; shift <= n - m; shift++)
        {
            counter?.Add(); // the hash comparison
            if (windowHash == _patternHash && SameAt(text, shift, counter))
                matches.Add(shift);

            if (shift < n - m)
            {
                // Roll the window one character right: drop text[shift], add text[shift + m].
                windowHash = (windowHash - text[shift] * _highPower % Modulus + Modulus) % Modulus;
                windowHash = (windowHash * Base + text[shift + m]) % Modulus;
            }
        }

        return matches;
    }

    private bool SameAt(string text, int shift, OperationCounter? counter)
    {
        for (int j = 0; j < Pattern.Length; j++)
        {
            counter?.Add();
            if (text[shift + j] != Pattern[j]) return false;
        }
        return true;
    }

    private static long Hash(string s, int length)
    {
        long hash = 0;
        for (int i = 0; i < length; i++) hash = (hash * Base + s[i]) % Modulus;
        return hash;
    }
}
