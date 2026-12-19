namespace PakPulse.Core.Algorithms;

/// <summary>Two posts whose text is a near-copy. Indexes point into the list given to the detector.</summary>
public sealed record NearCopyPair(int First, int Second, double Similarity);

/// <summary>
/// Finds near-copy posts (the same text posted again with small changes) using Rabin-Karp fingerprints.
/// Each post is split into words; a rolling hash of every run of <c>windowWords</c> words gives the
/// post a set of fingerprints. Posts that share most fingerprints (Jaccard similarity) are near-copies.
/// Pairs that pass on hashes are re-checked on the real text, because different text can share a hash.
/// Time: O(total words) to fingerprint, plus the pairs that share a fingerprint.
/// </summary>
public static class CopyPasteDetector
{
    private const long Base = 1_000_003;
    private const long Modulus = 1_000_000_007;

    /// <param name="texts">Normalised post texts (e.g. lower case).</param>
    /// <param name="windowWords">How many words each fingerprint covers.</param>
    /// <param name="minSimilarity">Share of fingerprints two posts must have in common (0 to 1).</param>
    public static List<NearCopyPair> FindNearCopies(
        IReadOnlyList<string> texts, int windowWords = 5, double minSimilarity = 0.8)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(windowWords, 1);

        var words = texts.Select(SplitWords).ToList();
        var fingerprints = words.Select(w => Fingerprints(w, windowWords)).ToList();

        // Inverted index: fingerprint -> posts that contain it.
        var postsByFingerprint = new Dictionary<long, List<int>>();
        for (int post = 0; post < fingerprints.Count; post++)
        {
            foreach (long fp in fingerprints[post])
            {
                if (!postsByFingerprint.TryGetValue(fp, out var posts))
                    postsByFingerprint[fp] = posts = [];
                posts.Add(post);
            }
        }

        // Count shared fingerprints for every pair of posts that share at least one.
        var shared = new Dictionary<(int, int), int>();
        foreach (var posts in postsByFingerprint.Values)
            for (int a = 0; a < posts.Count; a++)
                for (int b = a + 1; b < posts.Count; b++)
                    shared[(posts[a], posts[b])] = shared.GetValueOrDefault((posts[a], posts[b])) + 1;

        var pairs = new List<NearCopyPair>();
        foreach (var ((first, second), common) in shared)
        {
            if (Jaccard(common, fingerprints[first].Count, fingerprints[second].Count) < minSimilarity)
                continue;

            // Verify on the real words, in case of hash collisions.
            var exactFirst = Shingles(words[first], windowWords);
            var exactSecond = Shingles(words[second], windowWords);
            int exactCommon = exactFirst.Count(exactSecond.Contains);
            double similarity = Jaccard(exactCommon, exactFirst.Count, exactSecond.Count);

            if (similarity >= minSimilarity)
                pairs.Add(new NearCopyPair(first, second, similarity));
        }

        return [.. pairs.OrderByDescending(p => p.Similarity)];
    }

    private static string[] SplitWords(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries); // null = split on any whitespace

    /// <summary>Rolling hash over the word sequence: one fingerprint per window of k words.</summary>
    private static HashSet<long> Fingerprints(string[] words, int k)
    {
        var result = new HashSet<long>();
        if (words.Length == 0) return result;

        k = Math.Min(k, words.Length); // a short post becomes a single window
        long highPower = 1;
        for (int i = 1; i < k; i++) highPower = highPower * Base % Modulus;

        long hash = 0;
        for (int i = 0; i < k; i++) hash = (hash * Base + WordHash(words[i])) % Modulus;
        result.Add(hash);

        for (int i = k; i < words.Length; i++)
        {
            hash = (hash - WordHash(words[i - k]) * highPower % Modulus + Modulus) % Modulus;
            hash = (hash * Base + WordHash(words[i])) % Modulus;
            result.Add(hash);
        }

        return result;
    }

    /// <summary>The exact word windows, used only to verify candidate pairs.</summary>
    private static HashSet<string> Shingles(string[] words, int k)
    {
        var result = new HashSet<string>();
        if (words.Length == 0) return result;

        k = Math.Min(k, words.Length);
        for (int i = 0; i + k <= words.Length; i++) result.Add(string.Join(' ', words, i, k));
        return result;
    }

    // Our own hash, not string.GetHashCode(), which changes every time the app runs.
    private static long WordHash(string word)
    {
        long hash = 0;
        foreach (char c in word) hash = (hash * 131 + c) % Modulus;
        return hash;
    }

    private static double Jaccard(int common, int sizeA, int sizeB) =>
        sizeA + sizeB - common == 0 ? 0 : (double)common / (sizeA + sizeB - common);
}
