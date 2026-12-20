using System.Threading.Channels;
using PakPulse.Core.Enums;

namespace PakPulse.Infrastructure.Pipeline;

/// <summary>
/// One queued run. MaxPosts null means Collection:MaxPostsPerRound from configuration. From: the step it starts at;
/// a resumed run (the dashboard's "Resume") starts after Collect and skips the steps before it.
/// </summary>
public sealed record PipelineJob(long TopicId, bool CollectNew, int? MaxPosts, PipelineStage From = PipelineStage.Collect)
{
    /// <summary>Tells this run apart from a later one for the same topic (a cancelled run stays in the channel).</summary>
    public Guid Id { get; } = Guid.NewGuid();
}

/// <summary>What <see cref="PipelineQueue.Cancel"/> did.</summary>
public enum CancelOutcome { NothingToCancel, RemovedFromQueue, Stopping }

/// <summary>
/// Topics waiting for a full pipeline run (the dashboard's "Collect now"). A Channel is .NET's built-in thread-safe queue:
/// the endpoint writes a job, PipelineWorker reads it in the background. A topic can be queued only once at a time.
/// Registered as a singleton, so the endpoint and the worker share it.
/// </summary>
public sealed class PipelineQueue
{
    private readonly Channel<PipelineJob> _channel = Channel.CreateUnbounded<PipelineJob>();
    private readonly Dictionary<long, PipelineJob> _busy = [];   // topic → its queued or running job
    private Running? _running;

    private sealed class Running(PipelineJob job, CancellationTokenSource cancel)
    {
        public PipelineJob Job { get; } = job;
        public DateTime Since { get; } = DateTime.UtcNow;
        public CancellationTokenSource Cancel { get; } = cancel;
        public bool Cancelling { get; set; }
    }

    /// <summary>
    /// Queues a full run. collectNew = false skips collecting new posts: it only fills in posts that came without text,
    /// then processes what is there. maxPosts caps the posts collected (null: the configured default).
    /// from: the step to start at (Collect for a full run). False if the topic is already queued or running.
    /// </summary>
    public bool TryEnqueue(long topicId, bool collectNew = true, int? maxPosts = null, PipelineStage from = PipelineStage.Collect)
    {
        var job = new PipelineJob(topicId, collectNew, maxPosts, from);
        lock (_busy)
        {
            if (!_busy.TryAdd(topicId, job)) return false;
        }
        return _channel.Writer.TryWrite(job);
    }

    public bool IsBusy(long topicId)
    {
        lock (_busy) return _busy.ContainsKey(topicId);
    }

    /// <summary>
    /// "running", "cancelling" (asked to stop, finishing its current call), "queued" (waiting behind another topic)
    /// or "idle", when the running one started, and the step it starts at (Collect when idle).
    /// </summary>
    public (string State, DateTime? Since, PipelineStage From) StateOf(long topicId)
    {
        lock (_busy)
        {
            if (_running is { } r && r.Job.TopicId == topicId) return (r.Cancelling ? "cancelling" : "running", r.Since, r.Job.From);
            return _busy.TryGetValue(topicId, out var queued) ? ("queued", null, queued.From) : ("idle", null, PipelineStage.Collect);
        }
    }

    /// <summary>
    /// Stops a topic's run: a queued one is dropped; a running one is asked to stop, and PipelineWorker marks its
    /// current step as cancelled (a collection in progress also stops its Apify run).
    /// </summary>
    public CancelOutcome Cancel(long topicId)
    {
        lock (_busy)
        {
            if (_running is { } r && r.Job.TopicId == topicId)
            {
                r.Cancelling = true;
                r.Cancel.Cancel();
                return CancelOutcome.Stopping;
            }
            return _busy.Remove(topicId) ? CancelOutcome.RemovedFromQueue : CancelOutcome.NothingToCancel;
        }
    }

    /// <summary>
    /// Marks a job as running and returns the token its steps must watch, or null if the job was cancelled while it
    /// waited (the worker then skips it). The token also fires when the app shuts down.
    /// </summary>
    internal CancellationToken? Start(PipelineJob job, CancellationToken stoppingToken)
    {
        lock (_busy)
        {
            if (!_busy.TryGetValue(job.TopicId, out var busy) || busy.Id != job.Id) return null;
            _running = new Running(job, CancellationTokenSource.CreateLinkedTokenSource(stoppingToken));
            return _running.Cancel.Token;
        }
    }

    internal IAsyncEnumerable<PipelineJob> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);

    internal void Done(PipelineJob job)
    {
        lock (_busy)
        {
            if (_busy.TryGetValue(job.TopicId, out var busy) && busy.Id == job.Id) _busy.Remove(job.TopicId);
            if (_running?.Job.Id == job.Id)
            {
                _running.Cancel.Dispose();
                _running = null;
            }
        }
    }
}
