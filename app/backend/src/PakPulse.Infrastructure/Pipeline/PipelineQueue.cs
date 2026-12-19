using System.Threading.Channels;

namespace PakPulse.Infrastructure.Pipeline;

/// <summary>
/// Topics waiting for a full pipeline run (the dashboard's "Collect now"). A Channel is .NET's built-in thread-safe queue:
/// the endpoint writes a topic id, PipelineWorker reads it in the background. A topic can be queued only once at a time.
/// Registered as a singleton, so the endpoint and the worker share it.
/// </summary>
public sealed class PipelineQueue
{
    private readonly Channel<(long TopicId, bool CollectNew)> _channel = Channel.CreateUnbounded<(long, bool)>();
    private readonly HashSet<long> _busy = [];
    private (long TopicId, DateTime Since)? _running;

    /// <summary>
    /// Queues a full run. collectNew = false skips collecting new posts: it only fills in posts that came without text,
    /// then processes what is there. False if the topic is already queued or running.
    /// </summary>
    public bool TryEnqueue(long topicId, bool collectNew = true)
    {
        lock (_busy)
            if (!_busy.Add(topicId)) return false;
        return _channel.Writer.TryWrite((topicId, collectNew));
    }

    public bool IsBusy(long topicId)
    {
        lock (_busy) return _busy.Contains(topicId);
    }

    /// <summary>"running", "queued" (waiting behind another topic) or "idle", and when the running one started.</summary>
    public (string State, DateTime? Since) StateOf(long topicId)
    {
        lock (_busy)
        {
            if (_running is { } r && r.TopicId == topicId) return ("running", r.Since);
            return _busy.Contains(topicId) ? ("queued", null) : ("idle", null);
        }
    }

    internal void Started(long topicId)
    {
        lock (_busy) _running = (topicId, DateTime.UtcNow);
    }

    internal IAsyncEnumerable<(long TopicId, bool CollectNew)> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);

    internal void Done(long topicId)
    {
        lock (_busy)
        {
            _busy.Remove(topicId);
            if (_running?.TopicId == topicId) _running = null;
        }
    }
}
