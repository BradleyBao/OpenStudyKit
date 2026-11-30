namespace OpenStudyKit.Collectors;

public sealed class MouseActivityCollector : CollectorBase
{
    public MouseActivityCollector() : base(new CollectorMetadata(
        "mouse-activity", "Mouse activity", "Click and scroll events",
        false, [], [], [])) { }

    public override Task StartAsync(CancellationToken cancellationToken = default)
    {
        // TODO: implement here - subscribe to permitted mouse click and scroll events on the current platform.
        // Declare supported platforms, required permissions, and event fields in Metadata above.
        // Call Publish("click" or "scroll", data); avoid unnecessary pointer coordinates.
        // Set IsRunning = true only after collection starts successfully.
        throw new NotImplementedException("Mouse activity collection is not implemented.");
    }

    public override Task StopAsync()
    {
        // TODO: implement here - remove mouse subscriptions or hooks and release resources.
        IsRunning = false;
        return Task.CompletedTask;
    }
}
