using Microsoft.EntityFrameworkCore;
using PakPulse.Core.Entities;
using PakPulse.Core.Enums;
using PakPulse.Infrastructure.Data;

namespace PakPulse.Infrastructure.Topics;

/// <summary>A key account as the dashboard sends it: platform, "@handle", category.</summary>
public sealed record AccountInput(string Platform, string Handle, string Category);

/// <summary>A whole topic as the dashboard's topic form sends it. Keywords are grouped by language: en, ur, roman_ur.</summary>
public sealed record TopicInput(string Name, string? Description, Dictionary<string, List<string>> Keywords, List<AccountInput> Accounts);

/// <summary>Saves the topic form: name, description, and the full lists of keywords and key accounts (replacing the old ones).</summary>
public class TopicEditor(PakPulseDbContext db)
{
    public async Task UpdateAsync(long topicId, TopicInput input, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) throw new ArgumentException("The topic needs a name.");

        var topic = await db.Topics.Include(t => t.Keywords).Include(t => t.Accounts)
            .SingleOrDefaultAsync(t => t.Id == topicId, cancellationToken)
            ?? throw new KeyNotFoundException($"Topic {topicId} not found.");

        topic.Name = input.Name.Trim();
        topic.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();

        // Keywords: only en, ur and roman_ur are allowed (the database's check)
        var keywords = new List<TopicKeyword>();
        foreach (var (code, words) in input.Keywords)
        {
            if (!Labels.TryParse(code, out Language language) || language is Language.Mixed or Language.Other)
                throw new ArgumentException($"Unknown keyword language \"{code}\".");
            keywords.AddRange(words.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(w => new TopicKeyword { TopicId = topicId, Keyword = w, Language = language }));
        }

        // Accounts: stored without the "@"; a collection list only, never used to profile anyone
        var accounts = new List<TopicAccount>();
        foreach (var a in input.Accounts)
        {
            // PakPulse collects from X and YouTube (Instagram and Threads were dropped on 2026-12-20; YouTube added, D-030).
            if (!Labels.TryParse(a.Platform, out Platform platform) || platform is not (Platform.X or Platform.Youtube))
                throw new ArgumentException($"Key accounts must be X accounts or YouTube channels, not \"{a.Platform}\".");
            if (!Labels.TryParse(a.Category, out AccountCategory category)) throw new ArgumentException($"Unknown account type \"{a.Category}\".");
            var handle = a.Handle.Trim().TrimStart('@');
            if (handle.Length == 0 || accounts.Any(x => x.Platform == platform && x.Handle.Equals(handle, StringComparison.OrdinalIgnoreCase))) continue;
            accounts.Add(new TopicAccount { TopicId = topicId, Platform = platform, Handle = handle, Category = category });
        }

        // The database allows each keyword once per topic, whatever its language: keep the first.
        keywords = keywords.DistinctBy(k => k.Keyword.ToLowerInvariant()).ToList();

        db.TopicKeywords.RemoveRange(topic.Keywords);
        db.TopicAccounts.RemoveRange(topic.Accounts);
        db.TopicKeywords.AddRange(keywords);
        db.TopicAccounts.AddRange(accounts);
        await db.SaveChangesAsync(cancellationToken);   // one transaction: all saved, or nothing
    }
}

/// <summary>Reads the database's snake_case label text ("roman_ur", "off_topic") into enums.</summary>
public static class Labels
{
    public static bool TryParse<T>(string? text, out T value) where T : struct, Enum =>
        Enum.TryParse(text?.Replace("_", ""), ignoreCase: true, out value) && Enum.IsDefined(value);
}
