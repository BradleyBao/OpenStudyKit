namespace OpenStudyKit.Collectors;

public sealed class KeyboardMetadataCollector : CollectorBase
{
    public KeyboardMetadataCollector() : base(new CollectorMetadata(
        "keyboard-metadata", "Keyboard metadata", "Optional metadata; never typed text",
        true, [], [], [])) { }

    public override Task StartAsync(CancellationToken cancellationToken = default)
    {
        // TODO: implement here - require explicit participant consent and OS permission before any keyboard monitoring.
        // Declare supported platforms, required permissions, and event fields in Metadata above.
        // Publish only approved aggregate metadata; never publish key values, typed text, or clipboard data.
        // Set IsRunning = true only after collection starts successfully.
        throw new NotImplementedException("Keyboard metadata collection is not implemented.");
    }

    public override Task StopAsync()
    {
        // TODO: implement here - remove keyboard hooks and release resources immediately.
        IsRunning = false;
        return Task.CompletedTask;
    }
}
