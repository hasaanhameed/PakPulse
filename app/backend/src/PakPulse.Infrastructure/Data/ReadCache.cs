using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace PakPulse.Infrastructure.Data;

/// <summary>
/// Keeps the answers of the dashboard's read endpoints (/dashboard, /topics/{id}/logs, /topics) in memory until the
/// next database write (D-031). Each database query costs ~0.1 s of round trip to Supabase, and the dashboard reads the
/// same data again on every click and every few seconds during a run, while the data only changes when something writes.
/// Writers need do nothing: <see cref="CacheInvalidationInterceptor"/> clears the cache after every write.
/// Singleton: one cache for the whole app.
/// </summary>
public sealed class ReadCache(IMemoryCache cache)
{
    /// <summary>A safety net for changes made outside the app, e.g. in Supabase's SQL editor.</summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

    // Cancelled by Clear(). Every entry is tied to the token that was current when its read started.
    private CancellationTokenSource _writes = new();

    /// <summary>The cached answer for key, or else the result of read, kept until the next write.</summary>
    public async Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> read)
    {
        if (cache.TryGetValue(key, out T? cached)) return cached!;

        // Taken before reading: if a write clears the cache while the read is going on, the token is already cancelled,
        // so the entry expires at once and the possibly outdated answer is never served again.
        var writes = Volatile.Read(ref _writes);
        var value = await read();
        cache.Set(key, value, new MemoryCacheEntryOptions()
            .AddExpirationToken(new CancellationChangeToken(writes.Token))
            .SetAbsoluteExpiration(MaxAge));
        return value;
    }

    /// <summary>Forgets every cached answer.</summary>
    public void Clear() => Interlocked.Exchange(ref _writes, new CancellationTokenSource()).Cancel();
}

/// <summary>
/// Clears <see cref="ReadCache"/> after anything writes to the database. An EF Core interceptor is a hook EF calls around
/// its own work (https://learn.microsoft.com/ef/core/logging-events-diagnostics/interceptors), so this covers every
/// writer without changing it:
/// - SavedChanges: every SaveChanges (inserts and updates);
/// - NonQueryExecuted: ExecuteUpdate and ExecuteDelete, which skip SaveChanges;
/// - TransactionCommitted: writes inside an explicit transaction become visible only at commit, so clear again then.
/// </summary>
public sealed class CacheInvalidationInterceptor(ReadCache cache) : ISaveChangesInterceptor, IDbCommandInterceptor, IDbTransactionInterceptor
{
    public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        cache.Clear();
        return result;
    }

    public ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        cache.Clear();
        return ValueTask.FromResult(result);
    }

    public int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        cache.Clear();
        return result;
    }

    public ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        cache.Clear();
        return ValueTask.FromResult(result);
    }

    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => cache.Clear();

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        cache.Clear();
        return Task.CompletedTask;
    }
}
