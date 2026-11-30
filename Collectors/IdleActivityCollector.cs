namespace OpenStudyKit.Collectors;

public sealed class IdleActivityCollector : CollectorBase
{
    public IdleActivityCollector() : base(new CollectorMetadata(
        "idle-activity", "Idle activity", "Inactivity periods",
        false, [], [], [])) { }

    public override Task StartAsync(CancellationToken cancellationToken = default)
    {
        // TODO: implement here - detect system idle transitions using the current platform's APIs.
        // Declare supported platforms, required permissions, and event fields in Metadata above.
        // Call Publish("idle-started" or "idle-ended", data) without recording input contents.
        // Set IsRunning = true only after collection starts successfully.
        throw new NotImplementedException("Idle activity collection is not implemented.");
    }

    public override Task StopAsync()
    {
        // TODO: implement here - stop idle monitoring and release resources.
        IsRunning = false;
        return Task.CompletedTask;
    }
}
