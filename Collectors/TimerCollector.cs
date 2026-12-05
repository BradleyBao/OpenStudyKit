using System.Diagnostics;
using System.Globalization;

namespace OpenStudyKit.Collectors;

public sealed class TimerCollector : ICollector
{
    private readonly TimeSpan _interval;
    private readonly Lock _gate = new();
    private CancellationTokenSource? _stopSource;
    private Task? _runTask;
    public Task? BackgroundWork => _runTask;
    private bool _disposed;

    public TimerCollector(TimeSpan? interval = null)
    {
        _interval = interval ?? TimeSpan.FromSeconds(1);
        if (_interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval));
    }

    public static CollectorMetadata Definition { get; } = new(
        "timer",
        "Experiment timer",
        "Elapsed experiment time",
        false,
        ["Windows", "macOS", "Linux"],
        [],
        [new CollectorField("elapsedSeconds", "decimal", "Seconds since this collector started")]);

    public CollectorMetadata Metadata => Definition;
    public event EventHandler<CollectorEvent>? EventProduced;

    public bool IsRunning
    {
        get { lock (_gate) return _runTask is { IsCompleted: false }; }
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_runTask is not null)
                throw new InvalidOperationException("The timer collector is already running.");

            _stopSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _runTask = RunAsync(_stopSource.Token);
        }
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        Task? task;
        CancellationTokenSource? source;
        lock (_gate)
        {
            task = _runTask;
            source = _stopSource;
            source?.Cancel();
        }

        if (task is null) return;
        try { await task.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_runTask, task))
                {
                    _runTask = null;
                    _stopSource = null;
                    source?.Dispose();
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (_gate) _disposed = true;
        await StopAsync().ConfigureAwait(false);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        using var timer = new PeriodicTimer(_interval);
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            EventProduced?.Invoke(this, new CollectorEvent(
                Metadata.Id,
                "elapsed",
                DateTimeOffset.UtcNow,
                new Dictionary<string, string>
                {
                    ["elapsedSeconds"] = clock.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)
                }));
        }
    }
}
