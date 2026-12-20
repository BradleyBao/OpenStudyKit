using System;
using OpenStudyKit;

namespace Participant;

internal sealed class QuestionnaireReminder(QuestionnaireDefinition definition)
{
    private TimeSpan _intervalElapsed;
    private TimeSpan _foregroundElapsed;
    private bool _wasInApp;

    public string? Advance(TimeSpan elapsed, bool inApp)
    {
        // Do not count gaps caused by sleep or a suspended UI thread.
        if (elapsed > TimeSpan.FromSeconds(3))
        {
            _wasInApp = false;
            _foregroundElapsed = TimeSpan.Zero;
            return null;
        }

        _intervalElapsed += elapsed;
        _foregroundElapsed = inApp && _wasInApp ? _foregroundElapsed + elapsed : TimeSpan.Zero;
        _wasInApp = inApp;
        var intervalDue = definition.IntervalMinutes > 0 && _intervalElapsed >= TimeSpan.FromMinutes(definition.IntervalMinutes);
        var foregroundDue = definition.ForegroundMinutes > 0 && _foregroundElapsed >= TimeSpan.FromMinutes(definition.ForegroundMinutes);
        if (intervalDue) _intervalElapsed = TimeSpan.Zero;
        if (foregroundDue) ResetForeground();
        return (intervalDue, foregroundDue) switch
        {
            (true, true) => "interval-and-foreground",
            (true, false) => "interval",
            (false, true) => "foreground",
            _ => null
        };
    }

    public void Reset()
    {
        _intervalElapsed = TimeSpan.Zero;
        ResetForeground();
    }

    public void ResetForeground()
    {
        _foregroundElapsed = TimeSpan.Zero;
        _wasInApp = false;
    }
}
