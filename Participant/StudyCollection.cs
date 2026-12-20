using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;
using OpenStudyKit.Collectors;

namespace Participant;

internal sealed class StudyCollection : IDisposable
{
    private static readonly TimeSpan ScheduleCheckInterval = TimeSpan.FromMilliseconds(250);
    private readonly CancellationTokenSource _stop = new();

    public StudyCollection(StudyCollectionPlan plan, string directory, Guid sessionId, DateTimeOffset acceptedAtUtc, Action<string, bool> report)
    {
        Completion = Task.Run(() => RunAsync(plan, directory, sessionId, acceptedAtUtc, report, _stop.Token));
    }

    public Task<(StudyEnd End, string Message)> Completion { get; }

    public void RequestStop()
    {
        if (!Completion.IsCompleted)
            _stop.Cancel();
    }

    public void Dispose() => _stop.Dispose();

    private static async Task<(StudyEnd End, string Message)> RunAsync(StudyCollectionPlan plan, string directory, Guid sessionId, DateTimeOffset acceptedAtUtc,
        Action<string, bool> report, CancellationToken stop)
    {
        try
        {
            if (!plan.HasWork)
                return (StudyEnd.Completed, "Consent saved. This study does not collect activity.");

            Directory.CreateDirectory(directory);
            if (plan.Duration is { } duration)
            {
                var deadline = acceptedAtUtc + duration;
                var remaining = deadline - DateTimeOffset.UtcNow;
                if (remaining > TimeSpan.Zero)
                {
                    var clock = Stopwatch.StartNew();
                    await RecordAsync(plan, directory, sessionId, () => clock.Elapsed < remaining && DateTimeOffset.UtcNow < deadline,
                        report, stop).ConfigureAwait(false);
                }
                stop.ThrowIfCancellationRequested();
                return (StudyEnd.Completed, "Study complete. Recording has stopped.");
            }

            while (true)
            {
                stop.ThrowIfCancellationRequested();
                var end = plan.ActiveWindowEnd(DateTime.Now);
                if (end is not null)
                    await RecordAsync(plan, directory, sessionId, () => plan.ActiveWindowEnd(DateTime.Now) == end, report, stop)
                        .ConfigureAwait(false);
                else
                {
                    report("Waiting for the next scheduled session. No activity is being recorded.", false);
                    do { await Task.Delay(ScheduleCheckInterval, stop).ConfigureAwait(false); }
                    while (plan.ActiveWindowEnd(DateTime.Now) is null);
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return (StudyEnd.Interrupted, "No activity is being recorded.");
        }
        catch (Exception error)
        {
            return (StudyEnd.Failed, error.Message);
        }
    }

    private static async Task RecordAsync(StudyCollectionPlan plan, string directory, Guid sessionId, Func<bool> isInSession,
        Action<string, bool> report, CancellationToken stop)
    {
        if (plan.Collectors.Count == 0)
        {
            report("Questionnaire reminders are active.", true);
            while (isInSession())
                await Task.Delay(ScheduleCheckInterval, stop).ConfigureAwait(false);
            return;
        }

        report("Starting study collectors…", false);
        var useSqlite = plan.Destination == "Sqlite";
        var path = Path.Combine(directory, useSqlite ? $"{Guid.NewGuid():N}.sqlite" : "events.csv");
        var events = Channel.CreateBounded<CollectorEvent>(new BoundedChannelOptions(8192) { SingleReader = true });
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var record = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var overflow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = StudyEventFile.WriteAsync(plan.Destination, path, sessionId, events.Reader, ready, record.Task);
        var collectors = new List<ICollector>();
        var committed = false;
        Exception? failure = null;

        void OnEvent(object? sender, CollectorEvent item)
        {
            if (!stop.IsCancellationRequested && !overflow.Task.IsCompleted && isInSession() && !events.Writer.TryWrite(item))
                overflow.TrySetResult();
        }

        try
        {
            await ready.Task.ConfigureAwait(false);
            foreach (var create in plan.Collectors)
            {
                stop.ThrowIfCancellationRequested();
                if (!isInSession()) break;
                var collector = create();
                collectors.Add(collector);
                collector.EventProduced += OnEvent;
                try { await collector.StartAsync(stop).ConfigureAwait(false); }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    throw new InvalidOperationException($"{collector.Metadata.Name} could not start: {error.Message}", error);
                }
            }
            stop.ThrowIfCancellationRequested();
            if (overflow.Task.IsCompleted)
                throw new IOException("Study events could not be saved quickly enough.");
            if (collectors.Count == plan.Collectors.Count && isInSession())
            {
                var work = collectors.Where(collector => collector.BackgroundWork is not null)
                    .Select(collector => (collector.Metadata.Name, Task: collector.BackgroundWork!)).ToArray();
                var monitored = work.Select(item => item.Task).Append(writer).Append(overflow.Task).ToArray();
                record.SetResult(true);
                committed = true;
                report("Recording study activity", true);
                while (isInSession())
                {
                    var tick = Task.Delay(ScheduleCheckInterval, stop);
                    var completed = await Task.WhenAny(monitored.Append(tick)).ConfigureAwait(false);
                    stop.ThrowIfCancellationRequested();
                    if (completed == tick) continue;
                    if (completed == overflow.Task)
                        throw new IOException("Study events could not be saved quickly enough.");
                    if (completed == writer)
                    {
                        await writer.ConfigureAwait(false);
                        throw new IOException("Study storage closed unexpectedly.");
                    }
                    var name = work.First(item => item.Task == completed).Name;
                    var detail = completed.Exception?.GetBaseException().Message ?? "The collector closed unexpectedly.";
                    throw new InvalidOperationException($"{name}: {detail}");
                }
            }
        }
        catch (Exception error) { failure = error; }
        finally
        {
            foreach (var collector in collectors)
                collector.EventProduced -= OnEvent;
            foreach (var collector in collectors)
            {
                try { await collector.DisposeAsync().ConfigureAwait(false); }
                catch (Exception error) { if (failure is null or OperationCanceledException) failure = error; }
            }
            record.TrySetResult(false);
            events.Writer.TryComplete();
            try
            {
                await writer.ConfigureAwait(false);
                if (!committed && useSqlite) File.Delete(path);
            }
            catch (Exception error) { if (failure is null or OperationCanceledException) failure = error; }
        }
        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);
    }
}

internal enum StudyEnd { Completed, Interrupted, Failed }
