using System.Text;
using System.Text.RegularExpressions;

namespace PakPulse.Core.Briefs;

/// <summary>One claim in the brief and the posts it rests on (post ids). Data notes may cite nothing.</summary>
public sealed record BriefItem(string Text, List<long> Cites);

/// <summary>A titled part of the brief, e.g. "Summary".</summary>
public sealed record BriefSection(string Heading, List<BriefItem> Items);

/// <summary>
/// The brief is stored as Markdown (briefs.content_markdown), one numbered claim per line with its sources at the end:
/// <code>
/// ## Summary
/// 1. Most posts back the navy's drills. [cites: 101, 205]
/// </code>
/// That keeps it readable as plain text, and the API turns it back into sections and claims for the dashboard,
/// which shows each claim with numbered links to its posts.
/// </summary>
public static partial class BriefFormat
{
    public static string ToMarkdown(IEnumerable<BriefSection> sections)
    {
        var sb = new StringBuilder();
        foreach (var section in sections)
        {
            sb.Append("## ").AppendLine(section.Heading.Trim());
            int n = 1;
            foreach (var item in section.Items)
            {
                sb.Append(n++).Append(". ").Append(item.Text.ReplaceLineEndings(" ").Trim());
                if (item.Cites.Count > 0) sb.Append(" [cites: ").Append(string.Join(", ", item.Cites)).Append(']');
                sb.AppendLine();
            }
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd() + "\n";
    }

    public static List<BriefSection> Parse(string markdown)
    {
        var sections = new List<BriefSection>();
        foreach (var line in markdown.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.StartsWith("## "))
                sections.Add(new BriefSection(line[3..].Trim(), []));
            else if (sections.Count > 0 && ClaimLine().Match(line) is { Success: true } m)
            {
                var cites = m.Groups["cites"].Success
                    ? m.Groups["cites"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(long.Parse).ToList()
                    : [];
                sections[^1].Items.Add(new BriefItem(m.Groups["text"].Value.Trim(), cites));
            }
        }
        return sections;
    }

    [GeneratedRegex(@"^\d+\.\s+(?<text>.*?)(\s*\[cites:\s*(?<cites>[\d,\s]+)\])?\s*$")]
    private static partial Regex ClaimLine();
}
