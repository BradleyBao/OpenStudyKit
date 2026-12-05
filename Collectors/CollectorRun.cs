using System.ComponentModel;

namespace OpenStudyKit.Collectors;

/// <summary>Tracks one attempt to run a collector. Serialize start and stop calls.</summary>
public sealed class CollectorRun(ICollector collector, Action<CollectorEvent> report)
{
    public const string LogSource = "OpenStudyLog";
    public Guid Id { get; } = Guid.NewGuid();

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await collector.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            ReportError("start", error);
            throw;
        }
        Emit("collector-started", []);
        if (collector.BackgroundWork is { } work)
            _ = ObserveBackgroundAsync(work);
    }

    private async Task ObserveBackgroundAsync(Task work)
    {
        try { await work.ConfigureAwait(false); }
        catch (OperationCanceledException) when (work.IsCanceled) { }
        catch (Exception error) { ReportError("runtime", error); }
    }

    public async Task StopAsync(string reason)
    {
        try
        {
            await collector.StopAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            ReportError("stop", error);
            throw;
        }
        Emit("collector-stopped", new() { ["reason"] = reason });
    }

    private void ReportError(string phase, Exception error) =>
        Emit("collector-error", new()
        {
            ["phase"] = phase,
            ["errorCode"] = error is Win32Exception native ? $"win32-{native.NativeErrorCode}" : error.GetType().Name,
            ["isRunning"] = collector.IsRunning ? "true" : "false"
        });

    private void Emit(string type, Dictionary<string, string> data)
    {
        data["collector_id"] = collector.Metadata.Id;
        data["runtime_id"] = Id.ToString("D");
        report(new CollectorEvent(LogSource, type, DateTimeOffset.UtcNow, data));
    }
}
