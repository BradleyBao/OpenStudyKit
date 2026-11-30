using System;
using System.Collections.ObjectModel;
using System.Linq;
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
        Collectors =
        [
            new(new TimerCollector(), OnCollectorChangedAsync),
            new(new WindowActivityCollector(), OnCollectorChangedAsync),
            new(new MouseActivityCollector(), OnCollectorChangedAsync),
            new(new IdleActivityCollector(), OnCollectorChangedAsync),
            new(new KeyboardMetadataCollector(), OnCollectorChangedAsync)
        ];
        foreach (var collector in Collectors)
            collector.Instance.EventProduced += OnCollectorEvent;
    }

    public ObservableCollection<PlaygroundCollector> Collectors { get; }
    public ObservableCollection<string> Activity { get; } = [];
    [ObservableProperty] public partial string Summary { get; set; } = "Select a collector to test it.";

    [RelayCommand]
    private async Task BackAsync()
    {
        _closed = true;
        foreach (var collector in Collectors)
        {
            collector.Instance.EventProduced -= OnCollectorEvent;
            await collector.Instance.DisposeAsync();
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
        if (_closed) return;

        try
        {
            if (selected)
            {
                await collector.Instance.StartAsync();
                collector.Status = "Running";
                Summary = $"{collector.Name} is running.";
                AddActivity($"{DateTime.Now:HH:mm:ss}  {collector.Name}: started");
            }
            else
            {
                await collector.Instance.StopAsync();
                collector.Status = "Off";
                Summary = $"{collector.Name} is off.";
                AddActivity($"{DateTime.Now:HH:mm:ss}  {collector.Name}: stopped");
            }
        }
        catch (NotImplementedException)
        {
            collector.Status = "Not implemented";
            Summary = $"{collector.Name} is selected. Collection has not started.";
            AddActivity($"{DateTime.Now:HH:mm:ss}  {collector.Name}: test unavailable");
        }
        catch (Exception ex)
        {
            collector.Status = "Error";
            Summary = $"{collector.Name} failed: {ex.Message}";
        }
    }

    private void OnCollectorEvent(object? sender, CollectorEvent e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_closed || !Collectors.Any(collector => collector.IsSelected && collector.Instance.Metadata.Id == e.CollectorId))
                return;
            var details = string.Join(", ", e.Data.Select(field => $"{field.Key}: {field.Value}"));
            AddActivity($"{e.Timestamp:HH:mm:ss}  {e.CollectorId}: {e.EventType} ({details})");
        });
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

    public PlaygroundCollector(ICollector instance, Func<PlaygroundCollector, bool, Task> onChanged)
    {
        Instance = instance;
        _onChanged = onChanged;
    }

    public ICollector Instance { get; }
    public string Name => Instance.Metadata.Name;
    public string Description => Instance.Metadata.Description;
    public bool IsSensitive => Instance.Metadata.IsSensitive;

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial string Status { get; set; } = "Off";

    partial void OnIsSelectedChanged(bool value) => _ = _onChanged(this, value);
}
