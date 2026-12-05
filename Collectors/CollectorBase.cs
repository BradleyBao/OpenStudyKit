namespace OpenStudyKit.Collectors;

public abstract class CollectorBase(CollectorMetadata metadata) : ICollector
{
    public CollectorMetadata Metadata { get; } = metadata;
    public bool IsRunning { get; protected set; }
    public virtual Task? BackgroundWork => null;
    public event EventHandler<CollectorEvent>? EventProduced;

    protected void Publish(string eventType, IReadOnlyDictionary<string, string> data)
    {
        Publish(eventType, data, DateTimeOffset.UtcNow);
    }

    protected void Publish(string eventType, IReadOnlyDictionary<string, string> data, DateTimeOffset timestamp) =>
        EventProduced?.Invoke(this, new CollectorEvent(Metadata.Id, eventType, timestamp, data));

    public abstract Task StartAsync(CancellationToken cancellationToken = default);
    public abstract Task StopAsync();

    public virtual async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);
}
