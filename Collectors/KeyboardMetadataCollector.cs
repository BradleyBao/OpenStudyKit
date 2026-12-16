using System.Globalization;
using System.Threading.Channels;

namespace OpenStudyKit.Collectors;

internal interface IKeyboardHook
{
    ChannelReader<string?> Presses { get; }
    Task StartAsync();
    Task StopAsync();
}

public sealed class KeyboardMetadataCollector : CollectorBase
{
    public const string SupportedKeys = "LeftAlt, RightAlt, LeftCtrl, RightCtrl, LeftShift, RightShift, Enter, Escape, Tab, Up, Down, Left, Right, Home, End, PageUp, PageDown, Insert, Delete, Back, F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12";
    private static readonly string[] AllowedKeys = SupportedKeys.Split(", ");
    private readonly object _countsGate = new();
    private readonly Dictionary<string, int> _namedCounts;
    private readonly bool _preciseLogging;
    private readonly TimerCollector _timer;
    private readonly bool _includeEmptyIntervals;
    private int _presses;
    private IKeyboardHook? _hook;
    private Task? _reader;
    public override Task? BackgroundWork => _reader;

    public KeyboardMetadataCollector(int intervalSeconds = 5, bool includeEmptyIntervals = false,
        string? selectedKeys = null, bool preciseLogging = false)
        : base(new CollectorMetadata("keyboard-metadata", "Keyboard activity",
            "Key press counts and optional events in the current desktop session", true,
            ["Windows", "macOS"], [],
            [new("pressCount", "integer", "Key presses observed in this interval"),
             new("pressCount.<key>", "integer", "Interval count for a selected key"),
             new("key", "string", "Selected key name on a precise event")]))
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(intervalSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(intervalSeconds, 60);
        _includeEmptyIntervals = includeEmptyIntervals;
        _preciseLogging = preciseLogging;
        _namedCounts = ParseSelectedKeys(selectedKeys).ToDictionary(key => key, _ => 0);
        _timer = new TimerCollector(TimeSpan.FromSeconds(intervalSeconds));
        _timer.EventProduced += OnInterval;
    }

    public static string[] ParseSelectedKeys(string? input)
    {
        var recognized = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in (input ?? "").Split([',', '\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                recognized.Add("LeftAlt");
                recognized.Add("RightAlt");
                continue;
            }
            var key = AllowedKeys.FirstOrDefault(candidate => candidate.Equals(token, StringComparison.OrdinalIgnoreCase));
            if (key is null) throw new ArgumentException($"Unsupported key name: {token}");
            recognized.Add(key);
        }
        return recognized.ToArray();
    }

    public override async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (IsRunning) return;
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("Keyboard metadata requires Windows or macOS.");
        lock (_countsGate) ResetCounts();
        cancellationToken.ThrowIfCancellationRequested();
        IKeyboardHook hook = OperatingSystem.IsMacOS() ? new MacKeyboardHook() : new WindowsKeyboardHook();
        try
        {
            await hook.StartAsync().ConfigureAwait(false);
            await _timer.StartAsync(cancellationToken).ConfigureAwait(false);
            _hook = hook;
            lock (_countsGate) IsRunning = true;
            _reader = ReadPressesAsync(hook, cancellationToken);
        }
        catch
        {
            await hook.StopAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task ReadPressesAsync(IKeyboardHook hook, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var key in hook.Presses.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                RegisterPress(key);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        finally
        {
            lock (_countsGate) IsRunning = false;
            await hook.StopAsync().ConfigureAwait(false);
        }
    }

    private void RegisterPress(string? key)
    {
        string? selected = null;
        lock (_countsGate)
        {
            if (!IsRunning) return;
            _presses++;
            if (key is not null && _namedCounts.TryGetValue(key, out var count))
            {
                _namedCounts[key] = count + 1;
                selected = key;
            }
        }
        if (_preciseLogging)
        {
            var data = new Dictionary<string, string>();
            if (selected is not null) data["key"] = selected;
            Publish("key-pressed", data);
        }
    }

    private void OnInterval(object? sender, CollectorEvent item)
    {
        Dictionary<string, string> data;
        lock (_countsGate)
        {
            if (!IsRunning || (_presses == 0 && !_includeEmptyIntervals)) return;
            data = new() { ["pressCount"] = _presses.ToString(CultureInfo.InvariantCulture) };
            foreach (var (key, count) in _namedCounts)
                data[$"pressCount.{key}"] = count.ToString(CultureInfo.InvariantCulture);
            ResetCounts();
        }
        Publish("keyboard-activity", data, item.Timestamp);
    }

    private void ResetCounts()
    {
        _presses = 0;
        foreach (var key in _namedCounts.Keys)
            _namedCounts[key] = 0;
    }

    public override async Task StopAsync()
    {
        lock (_countsGate) IsRunning = false;
        try
        {
            if (_hook is not null) await _hook.StopAsync().ConfigureAwait(false);
            if (_reader is not null) await _reader.ConfigureAwait(false);
        }
        finally
        {
            _hook = null;
            _reader = null;
            await _timer.StopAsync().ConfigureAwait(false);
            lock (_countsGate) ResetCounts();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        await _timer.DisposeAsync().ConfigureAwait(false);
    }
}
