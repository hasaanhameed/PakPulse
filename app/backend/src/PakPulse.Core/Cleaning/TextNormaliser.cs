using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PakPulse.Core.Cleaning;

/// <summary>
/// Turns post text (and keywords) into one comparable form, so keyword matching and copy detection
/// aren't fooled by case, punctuation, emoji or the different ways Urdu letters get typed.
/// Example: "@user Pak Navy zindabad!! 🇵🇰 https://t.co/x" -> "pak navy zindabad".
/// </summary>
public static partial class TextNormaliser
{
    // Arabic letters often typed in place of their Urdu forms (different keyboards), mapped to the Urdu form.
    private static readonly Dictionary<char, char> UrduForms = new()
    {
        ['\u064A'] = '\u06CC', // Arabic yeh -> Farsi/Urdu yeh
        ['\u0649'] = '\u06CC', // alef maksura -> Urdu yeh
        ['\u0643'] = '\u06A9', // Arabic kaf -> keheh
        ['\u0647'] = '\u06C1', // Arabic heh -> heh goal
    };

    private const char Tatweel = '\u0640'; // the stretching line in Arabic script; decoration only

    public static string Normalise(string text)
    {
        // NFKC turns look-alike characters (full-width letters, ligatures) into their plain form.
        text = UrlsAndMentions().Replace(text.Normalize(NormalizationForm.FormKC), " ").ToLowerInvariant();

        var sb = new StringBuilder(text.Length);
        foreach (char raw in text)
        {
            char c = UrduForms.GetValueOrDefault(raw, raw);
            var category = char.GetUnicodeCategory(c);

            if (c == Tatweel || category is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format)
                continue;                       // Urdu vowel marks and zero-width joiners: drop
            if (char.IsLetterOrDigit(c) || c is '#' or '_')
                sb.Append(c);                   // keep words, numbers and hashtags
            else if (sb.Length > 0 && sb[^1] != ' ')
                sb.Append(' ');                 // punctuation, emoji, spaces: one space
        }

        return sb.ToString().TrimEnd();
    }

    [GeneratedRegex(@"https?://\S+|www\.\S+|@\w+")]
    private static partial Regex UrlsAndMentions();
}
