using System.Threading.Channels;

namespace PakPulse.Infrastructure.Pipeline;

/// <summary>
/// Topics waiting for a full pipeline run (the dashboard's "Collect now"). A Channel is .NET's built-in thread-safe queue:
/// the endpoint writes a topic id, PipelineWorker reads it in the background. A topic can be queued only once at a time.
/// Registered as a singleton, so the endpoint and the worker share it.
/// </summary>
public sealed class PipelineQueue
{
    private readonly Channel<long> _channel = Channel.CreateUnbounded<long>();
    private readonly HashSet<long> _busy = [];

    /// <summary>False if the topic is already queued or running.</summary>
    public bool TryEnqueue(long topicId)
    {
        lock (_busy)
            if (!_busy.Add(topicId)) return false;
        return _channel.Writer.TryWrite(topicId);
    }

    public bool IsBusy(long topicId)
    {
        lock (_busy) return _busy.Contains(topicId);
    }

    internal IAsyncEnumerable<long> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);

    internal void Done(long topicId)
    {
        lock (_busy) _busy.Remove(topicId);
    }
}
