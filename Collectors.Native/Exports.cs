using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using OpenStudyKit.Collectors;

namespace OpenStudyKit.Native;

internal static unsafe class Exports
{
    private static readonly ConcurrentDictionary<long, Session> Sessions = new();
    private static long _nextHandle;

    [UnmanagedCallersOnly(EntryPoint = "osk_supported_collectors")]
    public static int SupportedCollectors() => AvailableCollectors;

    private static int AvailableCollectors => CollectorPlatformDetection.Current switch
    {
        CollectorPlatform.Windows => 15,
        CollectorPlatform.MacOS => 15,
        _ => 0
    };

    [UnmanagedCallersOnly(EntryPoint = "osk_create")]
    public static int Create(int kind, byte* options, int length, long* handle)
    {
        if (handle == null || length < 0 || length > 65536 || (options == null && length != 0))
            return -1;
        *handle = 0;
        if (kind is not (1 or 2 or 4 or 8)) return -1;
        if ((AvailableCollectors & kind) == 0) return -2;

        try
        {
            var json = new ReadOnlySpan<byte>(options, length);
            ICollector collector = kind switch
            {
                1 => new MouseActivityCollector(length == 0 ? null :
                    JsonSerializer.Deserialize(json, NativeJson.Default.MouseCollectionOptions)),
                2 => new WindowActivityCollector(length == 0 ? null :
                    JsonSerializer.Deserialize(json, NativeJson.Default.WindowCollectionOptions)),
                4 => CreateSessionActivity(json),
                _ => CreateKeyboardActivity(json)
            };
            var id = Interlocked.Increment(ref _nextHandle);
            Sessions[id] = new Session(collector);
            *handle = id;
            return 0;
        }
        catch (JsonException) { return -1; }
        catch (ArgumentException) { return -1; }
        catch (Exception) { return -3; }
    }

    private static IdleActivityCollector CreateSessionActivity(ReadOnlySpan<byte> json)
    {
        var options = json.IsEmpty ? new SessionOptions() :
            JsonSerializer.Deserialize(json, NativeJson.Default.SessionOptions) ?? new SessionOptions();
        return new IdleActivityCollector(options.ThresholdSeconds, options.RecordLock, options.RecordSleep);
    }

    private static KeyboardMetadataCollector CreateKeyboardActivity(ReadOnlySpan<byte> json)
    {
        var options = json.IsEmpty ? new KeyboardOptions() :
            JsonSerializer.Deserialize(json, NativeJson.Default.KeyboardOptions) ?? new KeyboardOptions();
        return new KeyboardMetadataCollector(options.IntervalSeconds, options.IncludeEmptyIntervals,
            string.Join(",", options.SelectedKeys ?? []), options.PreciseLogging);
    }

    [UnmanagedCallersOnly(EntryPoint = "osk_start")]
    public static int Start(long handle) => WithSession(handle, session =>
        session.Collector.StartAsync().GetAwaiter().GetResult());

    [UnmanagedCallersOnly(EntryPoint = "osk_stop")]
    public static int Stop(long handle) => WithSession(handle, session =>
        session.Collector.StopAsync().GetAwaiter().GetResult());

    [UnmanagedCallersOnly(EntryPoint = "osk_destroy")]
    public static int Destroy(long handle) => WithSession(handle, session =>
    {
        session.Collector.EventProduced -= session.OnEvent;
        session.Collector.DisposeAsync().AsTask().GetAwaiter().GetResult();
        Sessions.TryRemove(handle, out _);
    });

    [UnmanagedCallersOnly(EntryPoint = "osk_read")]
    public static int Read(long handle, byte* buffer, int capacity)
    {
        if (capacity < 0 || (buffer == null && capacity != 0)) return -1;
        var result = 0;
        var status = WithSession(handle, session =>
        {
            if (session.Pending is null && session.Events.Reader.TryRead(out var item))
                session.Pending = JsonSerializer.SerializeToUtf8Bytes(item, NativeJson.Default.CollectorEvent);
            if (session.Pending is not { } payload) return;

            result = payload.Length;
            if (capacity < payload.Length) return;
            payload.CopyTo(new Span<byte>(buffer, capacity));
            session.Pending = null;
        });
        return status == 0 ? result : status;
    }

    private static int WithSession(long handle, Action<Session> action)
    {
        try
        {
            if (!Sessions.TryGetValue(handle, out var session)) return -1;
            lock (session)
            {
                if (!Sessions.ContainsKey(handle)) return -1;
                action(session);
            }
            return 0;
        }
        catch (Exception) { return -3; }
    }

    private sealed class Session
    {
        public Session(ICollector collector)
        {
            Collector = collector;
            collector.EventProduced += OnEvent;
        }

        public ICollector Collector { get; }
        public Channel<CollectorEvent> Events { get; } = Channel.CreateBounded<CollectorEvent>(
            new BoundedChannelOptions(1024) { FullMode = BoundedChannelFullMode.DropOldest });
        public byte[]? Pending { get; set; }

        public void OnEvent(object? sender, CollectorEvent item) => Events.Writer.TryWrite(item);
    }
}

internal sealed record SessionOptions(
    int ThresholdSeconds = IdleActivityCollector.DefaultThresholdSeconds, bool RecordLock = false, bool RecordSleep = false);

internal sealed record KeyboardOptions(
    int IntervalSeconds = 5, bool IncludeEmptyIntervals = false, string[]? SelectedKeys = null, bool PreciseLogging = false);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(CollectorEvent))]
[JsonSerializable(typeof(MouseCollectionOptions))]
[JsonSerializable(typeof(WindowCollectionOptions))]
[JsonSerializable(typeof(SessionOptions))]
[JsonSerializable(typeof(KeyboardOptions))]
internal partial class NativeJson : JsonSerializerContext;
