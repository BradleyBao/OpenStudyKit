namespace OpenStudyKit.Collectors;

public interface ICollector : IAsyncDisposable
{
    CollectorMetadata Metadata { get; }
    bool IsRunning { get; }
    Task? BackgroundWork => null;
    event EventHandler<CollectorEvent>? EventProduced;

    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync();
}
