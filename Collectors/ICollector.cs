namespace OpenStudyKit.Collectors;

public interface ICollector : IAsyncDisposable
{
    CollectorMetadata Metadata { get; }
    bool IsRunning { get; }
    event EventHandler<CollectorEvent>? EventProduced;

    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync();
}
