using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Studio.Models;

public partial class ScheduleDay : ObservableObject
{
    public ScheduleDay(DayOfWeek day, string name)
    {
        Day = day;
        Name = name;
    }

    public DayOfWeek Day { get; }
    public string Name { get; }

    [ObservableProperty] public partial bool IsEnabled { get; set; }
    [ObservableProperty] public partial TimeSpan? StartTime { get; set; } = new(6, 30, 0);
    [ObservableProperty] public partial TimeSpan? EndTime { get; set; } = new(18, 30, 0);
}

public sealed class WeeklySession
{
    public DayOfWeek Day { get; init; }
    public TimeSpan StartTime { get; init; }
    public TimeSpan EndTime { get; init; }
}
