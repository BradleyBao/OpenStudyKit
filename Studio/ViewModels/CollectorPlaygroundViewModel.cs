using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenStudyKit.Collectors;

namespace Studio.ViewModels;

public partial class CollectorPlaygroundViewModel : ViewModelBase
{
    private readonly Action _close;
    private bool _closed;

    public CollectorPlaygroundViewModel(Action close)
    {
        _close = close;
        WindowOptions = WindowCollectionSchema.Options.Select(option => new CollectionOptionViewModel(option,
            WindowCollectionSchema.GetPlatformRestriction(option.Id, CollectorPlatformDetection.Current))).ToArray();
        MouseOptions = MouseCollectionSchema.Options.Select(option => new CollectionOptionViewModel(option)).ToArray();
        Collectors =
        [
            new(new TimerCollector(), OnCollectorChangedAsync),
            new(new WindowActivityCollector(), OnCollectorChangedAsync, WindowOptions, () => _ = ApplyWindowOptionsAsync()),
            new(new MouseActivityCollector(), OnCollectorChangedAsync, MouseOptions, () => _ = ApplyMouseOptionsAsync()),
            new(new IdleActivityCollector(), OnCollectorChangedAsync),
            new(new KeyboardMetadataCollector(), OnCollectorChangedAsync)
        ];
        foreach (var option in MouseOptions)
            option.PropertyChanged += OnMouseOptionChanged;
        foreach (var option in WindowOptions)
            option.PropertyChanged += OnWindowOptionChanged;

        foreach (var collector in Collectors)
            collector.Instance.EventProduced += OnCollectorEvent;
    }

    public ObservableCollection<PlaygroundCollector> Collectors { get; }
    public IReadOnlyList<CollectionOptionViewModel> MouseOptions { get; }
    public IReadOnlyList<CollectionOptionViewModel> WindowOptions { get; }
    private PlaygroundCollector MouseCollector => Collectors.Single(collector => collector.Instance.Metadata.Id == "mouse-activity");
    private PlaygroundCollector WindowCollector => Collectors.Single(collector => collector.Instance.Metadata.Id == "window-activity");
    public ObservableCollection<string> Activity { get; } = [];
    [ObservableProperty] public partial bool ShowOpenStudyLog { get; set; } = true;
    [ObservableProperty] public partial string Summary { get; set; } = "Select a collector to test it.";

    [RelayCommand]
    private async Task BackAsync()
    {
        _closed = true;
        foreach (var option in MouseOptions)
            option.PropertyChanged -= OnMouseOptionChanged;
        foreach (var option in WindowOptions)
            option.PropertyChanged -= OnWindowOptionChanged;
        foreach (var collector in Collectors)
        {
            await collector.Gate.WaitAsync();
            try
            {
                try { await StopRunAsync(collector, "playground-closed"); }
                catch (Exception) { /* The run already reported the stop failure. */ }

                collector.Instance.EventProduced -= OnCollectorEvent;
                await collector.Instance.DisposeAsync();
            }
            catch (Exception error) { Summary = $"{collector.Name} cleanup failed: {error.Message}"; }
            finally { collector.Gate.Release(); }
        }
        _close();
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var collector in Collectors)
            collector.IsSelected = false;
        Summary = "All collectors cleared.";
    }

    private async Task OnCollectorChangedAsync(PlaygroundCollector collector, bool selected)
    {
        if (_closed || !collector.IsSupported) return;
        await collector.Gate.WaitAsync();
        try
        {
            if (_closed || selected != collector.IsSelected) return;
            if (selected)
            {
                if (collector.IsKeyboard)
                {
                    if (collector.KeyboardIntervalSeconds is not (>= 1 and <= 60) ||
                        decimal.Truncate(collector.KeyboardIntervalSeconds.Value) != collector.KeyboardIntervalSeconds.Value)
                    {
                        collector.Status = "Invalid interval";
                        Summary = "Enter a whole keyboard interval from 1 to 60 seconds.";
                        return;
                    }
                    var keyboard = new KeyboardMetadataCollector((int)collector.KeyboardIntervalSeconds.Value,
                        collector.IncludeEmptyKeyboardIntervals, collector.KeyboardSelectedKeys, collector.KeyboardPreciseLogging);
                    collector.Instance.EventProduced -= OnCollectorEvent;
                    await collector.Instance.DisposeAsync();
                    keyboard.EventProduced += OnCollectorEvent;
                    collector.ReplaceInstance(keyboard);
                }
                if (collector.IsIdle)
                {
                    if (collector.IdleThresholdSeconds is not (>= 1 and <= 3600) ||
                        decimal.Truncate(collector.IdleThresholdSeconds.Value) != collector.IdleThresholdSeconds.Value)
                    {
                        collector.Status = "Invalid threshold";
                        Summary = "Enter a whole idle threshold from 1 to 3600 seconds.";
                        return;
                    }

                    await StopRunAsync(collector, "configuration-changed");
                    collector.Instance.EventProduced -= OnCollectorEvent;
                    await collector.Instance.DisposeAsync();
                    var next = new IdleActivityCollector((int)collector.IdleThresholdSeconds.Value,
                        collector.RecordSessionLock, collector.RecordSystemSleep);
                    next.EventProduced += OnCollectorEvent;
                    collector.ReplaceInstance(next);
                }

                if (collector.IsMouse && !BuildMouseOptions().HasEventType)
                {
                    collector.Status = "Choose event type";
                    Summary = "Select at least one mouse event type.";
                    return;
                }
                if (collector.IsWindow && !BuildWindowOptions().HasEventType)
                {
                    collector.Status = "Choose event type";
                    Summary = "Select at least one window event type.";
                    return;
                }
                await StartRunAsync(collector);
                collector.Status = "Running";
                Summary = $"{collector.Name} is running.";

            }
            else
            {
                await StopRunAsync(collector, "manual");
                collector.Status = "Off";
                Summary = $"{collector.Name} is off.";

            }
        }
        catch (NotImplementedException)
        {
            collector.Status = "Not implemented";
            Summary = $"{collector.Name} is selected. Collection has not started.";

        }
        catch (Exception ex)
        {
            collector.Status = "Error";
            Summary = $"{collector.Name} failed: {ex.Message}";
        }
        finally { collector.Gate.Release(); }
    }

    private void OnMouseOptionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CollectionOptionViewModel.IsEnabled) || _closed) return;
        MouseCollector.RefreshOptionsPreview();
        _ = ApplyMouseOptionsAsync();
    }

    private void OnWindowOptionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CollectionOptionViewModel.IsEnabled) || _closed) return;
        WindowCollector.RefreshOptionsPreview();
        _ = ApplyWindowOptionsAsync();
    }

    private async Task ApplyWindowOptionsAsync()
    {
        var collector = WindowCollector;
        await collector.Gate.WaitAsync();
        try
        {
            if (_closed || !collector.IsSupported) return;
            var options = BuildWindowOptions();
            await StopRunAsync(collector, "configuration-changed");
            collector.Instance.EventProduced -= OnCollectorEvent;
            await collector.Instance.DisposeAsync();
            if (!options.HasEventType)
            {
                collector.Status = "Choose event type";
                Summary = "Select at least one window event type.";
                return;
            }

            var next = new WindowActivityCollector(options);
            next.EventProduced += OnCollectorEvent;
            collector.ReplaceInstance(next);
            if (collector.IsSelected)
            {
                await StartRunAsync(collector);
                collector.Status = "Running";
                Summary = "Window activity restarted with the selected options.";

            }
            else collector.Status = "Off";
        }
        catch (Exception ex)
        {
            collector.Status = "Error";
            Summary = $"Window activity failed: {ex.Message}";
        }
        finally { collector.Gate.Release(); }
    }

    private async Task ApplyMouseOptionsAsync()
    {
        var collector = MouseCollector;
        await collector.Gate.WaitAsync();
        try
        {
            if (_closed || !collector.IsSupported) return;
            var options = BuildMouseOptions();
            await StopRunAsync(collector, "configuration-changed");
            collector.Instance.EventProduced -= OnCollectorEvent;
            await collector.Instance.DisposeAsync();
            if (!options.HasEventType)
            {
                collector.Status = "Choose event type";
                Summary = "Select at least one mouse event type.";
                return;
            }

            var next = new MouseActivityCollector(options);
            next.EventProduced += OnCollectorEvent;
            collector.ReplaceInstance(next);
            if (collector.IsSelected)
            {
                await StartRunAsync(collector);
                collector.Status = "Running";
                Summary = "Mouse activity restarted with the selected options.";

            }
            else
            {
                collector.Status = "Off";
            }
        }
        catch (Exception ex)
        {
            collector.Status = "Error";
            Summary = $"Mouse activity failed: {ex.Message}";
        }
        finally { collector.Gate.Release(); }
    }

    private MouseCollectionOptions BuildMouseOptions()
    {
        bool Enabled(string id) => MouseOptions.First(option => option.Id == id).IsEnabled;
        return new MouseCollectionOptions
        {
            Clicks = Enabled("clicks"), DoubleClicks = Enabled("doubleClicks"),
            Scroll = Enabled("scroll"), Movement = Enabled("movement"),
            Coordinates = Enabled("coordinates"), ApplicationName = Enabled("applicationName"),
            WindowTitle = Enabled("windowTitle"),
            IgnoredApplicationNames = SplitFilterLines(MouseCollector.IgnoredApplications),
            IgnoredWindowTitleContains = SplitFilterLines(MouseCollector.IgnoredTitles)
        };
    }

    private WindowCollectionOptions BuildWindowOptions()
    {
        bool Enabled(string id) => WindowOptions.First(option => option.Id == id).IsEnabled;
        return new WindowCollectionOptions
        {
            Focus = Enabled("focus"), Open = Enabled("open"), Close = Enabled("close"),
            Minimize = Enabled("minimize"), Restore = Enabled("restore"),
            Maximize = Enabled("maximize"), FullScreen = Enabled("fullScreen"),
            ApplicationName = Enabled("applicationName"), ProcessId = Enabled("processId"),
            WindowTitle = Enabled("windowTitle"),
            IgnoredApplicationNames = SplitFilterLines(WindowCollector.IgnoredApplications),
            IgnoredWindowTitleContains = SplitFilterLines(WindowCollector.IgnoredTitles)
        };
    }

    private static List<string> SplitFilterLines(string? input) =>
        (input ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private void OnCollectorEvent(object? sender, CollectorEvent e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_closed || !Collectors.Any(collector => collector.IsSelected &&
                ReferenceEquals(collector.Instance, sender) && collector.Instance.Metadata.Id == e.CollectorId))
                return;
            ShowEvent(e);
        });
    }

    private async Task StartRunAsync(PlaygroundCollector collector)
    {
        var run = new CollectorRun(collector.Instance, e => Dispatcher.UIThread.Post(() =>
        {
            if (ShowOpenStudyLog) ShowEvent(e);
            if (e.EventType == "collector-error" && e.Data["phase"] == "runtime" &&
                collector.Run?.Id.ToString("D") == e.Data["runtime_id"])
            {
                collector.Status = "Error";
                Summary = $"{collector.Name} failed while running.";
            }
        }));
        collector.Run = run;
        try { await run.StartAsync(); }
        catch
        {
            collector.Run = null;
            throw;
        }
    }

    private static async Task StopRunAsync(PlaygroundCollector collector, string reason)
    {
        if (collector.Run is not { } run) return;
        await run.StopAsync(reason);
        collector.Run = null;
    }

    private void ShowEvent(CollectorEvent e)
    {
        var details = string.Join(", ", e.Data.Select(field => $"{field.Key}: {field.Value}"));
        var eventName = (e.CollectorId, e.EventType) switch
        {
            ("window-activity", "open") => "created",
            ("window-activity", "close") => "destroyed",
            _ => e.EventType
        };
        var collectorName = e.CollectorId == "idle-activity" ? "session-activity" : e.CollectorId;
        AddActivity($"{e.Timestamp.UtcDateTime:HH:mm:ss.fff} UTC  {collectorName}: {eventName} ({details})");
    }

    private void AddActivity(string message)
    {
        Activity.Insert(0, message);
        if (Activity.Count > 100) Activity.RemoveAt(Activity.Count - 1);
    }
}

public partial class PlaygroundCollector : ObservableObject
{
    private readonly Func<PlaygroundCollector, bool, Task> _onChanged;
    private readonly Action? _onFiltersChanged;
    private ICollector _instance;

    public PlaygroundCollector(ICollector instance, Func<PlaygroundCollector, bool, Task> onChanged,
        IReadOnlyList<CollectionOptionViewModel>? options = null, Action? onFiltersChanged = null)
    {
        _instance = instance;
        _onChanged = onChanged;
        _onFiltersChanged = onFiltersChanged;
        Options = options ?? [];
        var platform = CollectorPlatformDetection.Current switch
        {
            CollectorPlatform.MacOS => "macOS",
            CollectorPlatform.Unknown => "this platform",
            var detected => detected.ToString()
        };
        IsSupported = instance.Metadata.SupportedPlatforms.Contains(platform, StringComparer.OrdinalIgnoreCase);
        if (!IsSupported)
            Status = $"Not Supported on {platform}";
    }

    public ICollector Instance => _instance;
    public CollectorRun? Run { get; set; }
    public IReadOnlyList<CollectionOptionViewModel> Options { get; }
    public string OptionsPreview => string.Join(" · ", Options.Where(option => option.IsEnabled).Select(option => option.Name));
    public SemaphoreSlim Gate { get; } = new(1, 1);
    public string Name => Instance.Metadata.Name;
    public string Description => Instance.Metadata.Description;
    public bool IsSensitive => Instance.Metadata.IsSensitive;
    public bool IsSupported { get; }
    public bool IsMouse => Instance.Metadata.Id == "mouse-activity";
    public bool IsWindow => Instance.Metadata.Id == "window-activity";
    public bool IsIdle => Instance.Metadata.Id == "idle-activity";
    public bool IsKeyboard => Instance is KeyboardMetadataCollector;
    [ObservableProperty] public partial string KeyboardSelectedKeys { get; set; } = "";
    [ObservableProperty] public partial bool KeyboardPreciseLogging { get; set; }
    [ObservableProperty] public partial decimal? KeyboardIntervalSeconds { get; set; } = 5;
    [ObservableProperty] public partial bool IncludeEmptyKeyboardIntervals { get; set; }
    public bool IsConfigurable => IsMouse || IsWindow;

    public void ReplaceInstance(ICollector instance) => _instance = instance;
    public void RefreshOptionsPreview() => OnPropertyChanged(nameof(OptionsPreview));

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool RecordSessionLock { get; set; }
    [ObservableProperty] public partial bool RecordSystemSleep { get; set; }
    [ObservableProperty] public partial decimal? IdleThresholdSeconds { get; set; } = IdleActivityCollector.DefaultThresholdSeconds;
    [ObservableProperty] public partial string Status { get; set; } = "Off";
    [ObservableProperty] public partial string IgnoredApplications { get; set; } = "";
    [ObservableProperty] public partial string IgnoredTitles { get; set; } = "";

    partial void OnIsSelectedChanged(bool value) => _ = _onChanged(this, value);
    partial void OnIgnoredApplicationsChanged(string value) => _onFiltersChanged?.Invoke();
    partial void OnIgnoredTitlesChanged(string value) => _onFiltersChanged?.Invoke();
}
