namespace OpenStudyKit.Collectors;

public sealed class WindowActivityCollector : CollectorBase
{
    public WindowActivityCollector() : base(new CollectorMetadata(
        "window-activity", "Window activity", "Foreground app changes and timestamps",
        false, [], [], [])) { }

    public override Task StartAsync(CancellationToken cancellationToken = default)
    {
        // TODO: implement here - observe foreground application changes using the current platform's APIs.
        // Declare supported platforms, required permissions, and event fields in Metadata above.
        // Call Publish("app-changed", data) for minimal app identifiers; avoid window titles and file paths.
        // Set IsRunning = true only after collection starts successfully.
        throw new NotImplementedException("Window activity collection is not implemented.");
    }

    public override Task StopAsync()
    {
        // TODO: implement here - detach OS hooks or stop polling and release resources.
        IsRunning = false;
        return Task.CompletedTask;
    }
}
