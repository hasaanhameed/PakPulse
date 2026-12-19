using PakPulse.Core.Enums;

namespace PakPulse.Core.Cleaning;

/// <summary>
/// Tags a post as English, Urdu, Roman Urdu, mixed or other. Off-the-shelf detectors don't know
/// Roman Urdu (Urdu written in English letters), so this is a simple rule-based check:
/// 1. Urdu script vs Latin letters decides Urdu, mixed, or "Latin".
/// 2. For Latin text, common Roman Urdu words vs common English words decide Roman Urdu, English or mixed.
/// Hashtags are ignored, because English hashtags are common in Urdu posts.
/// It is a heuristic: the labelling step's results can show where it goes wrong.
/// </summary>
public static class LanguageDetector
{
    /// <param name="normalised">Text from <see cref="TextNormaliser.Normalise"/>.</param>
    public static Language Detect(string normalised)
    {
        var words = normalised.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w[0] != '#').ToList();

        int urdu = 0, latin = 0;
        foreach (char c in words.SelectMany(w => w))
        {
            if (IsArabicScript(c)) urdu++;
            else if (c is >= 'a' and <= 'z') latin++;
        }

        if (urdu + latin < 3) return Language.Other;

        double urduShare = (double)urdu / (urdu + latin);
        if (urduShare >= 0.8) return Language.Ur;
        if (urduShare > 0.2) return Language.Mixed;

        int roman = words.Count(RomanUrduWords.Contains);
        int english = words.Count(EnglishWords.Contains);
        if (roman == 0) return english > 0 || latin > 0 ? Language.En : Language.Other;

        double romanShare = (double)roman / (roman + english);
        return romanShare >= 0.7 ? Language.RomanUr
             : romanShare <= 0.3 ? Language.En
             : Language.Mixed;
    }

    private static bool IsArabicScript(char c) =>
        c is >= '\u0600' and <= '\u06FF' or >= '\u0750' and <= '\u077F' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF';

    // Words that are common in one language and not spelt the same way in the other.
    // Left out on purpose because both languages use them: to, is, us, in, me, main, hi, the, or, a, no, so.
    private static readonly HashSet<string> RomanUrduWords =
    [
        "hai", "hain", "ho", "hoon", "tha", "thi", "thay", "thy", "ka", "ki", "ke", "ko", "se", "ne", "mein", "mai", "par", "pe",
        "aur", "bhi", "nahi", "nahin", "nai", "na", "kya", "kyun", "kyon", "kaise", "kaisa", "ye", "yeh", "woh", "wo", "wahan",
        "yahan", "jo", "jab", "tab", "ab", "abhi", "kal", "aaj", "sab", "kuch", "koi", "kisi", "bohat", "bahut", "bohot", "zara",
        "bas", "lekin", "magar", "phir", "sirf", "hamara", "hamari", "hamare", "mera", "meri", "mere", "tera", "teri", "apna",
        "apni", "apne", "unka", "unki", "iska", "iski", "uska", "uski", "raha", "rahi", "rahe", "gaya", "gayi", "gaye", "kar",
        "karo", "karna", "kiya", "kiye", "diya", "liye", "liya", "wala", "wali", "wale", "yaar", "bhai", "ji", "jee", "acha",
        "accha", "theek", "thik", "dekho", "dekh", "dil", "log", "logon", "sath", "saath", "baat", "kaam", "kamaal", "zabardast",
        "zindabad", "shukriya", "inshallah", "mashallah", "wah", "waah", "hum", "tum", "aap", "mujhe", "hamein", "kehte", "kehta",
        "aya", "ayi", "dafa", "pehli", "pehle", "baad", "tak", "hota", "hoti", "hote", "chahiye", "sakta", "sakte", "sakti",
        "wapas", "awaam", "mulk", "samandar", "haan", "matlab", "bilkul", "itna", "itni", "zaroori", "hissa",
    ];

    private static readonly HashSet<string> EnglishWords =
    [
        "and", "of", "for", "this", "that", "with", "are", "was", "were", "it", "be", "can", "what", "but", "not", "have", "has",
        "had", "will", "would", "should", "could", "you", "they", "we", "my", "your", "our", "their", "at", "from", "about", "if",
        "just", "all", "been", "being", "there", "here", "who", "why", "how", "when", "where", "which", "more", "most", "very",
        "really", "today", "tomorrow", "someone", "people", "every", "only", "also", "than", "then", "these", "those", "its",
        "do", "does", "did", "get", "got", "see", "saw", "i", "he", "she", "him", "her", "them", "an", "by", "as", "into", "over",
        "after", "before", "while", "because", "good", "great", "still", "never", "always", "again", "like", "love", "watching",
        "proud", "honestly", "any", "best", "next", "year", "week", "need", "know", "think", "want", "show", "shows", "looks",
    ];
}
