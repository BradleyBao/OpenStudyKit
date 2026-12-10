using System.Threading.Channels;

namespace OpenStudyKit.Collectors;

internal interface IKeyboardHook
{
    ChannelReader<string?> Presses { get; }
    Task StartAsync();
    Task StopAsync();
}

internal sealed class MacKeyboardHook : IKeyboardHook
{
    private const int KeyDown = 10;
    private const int FlagsChanged = 12;
    private const uint KeyboardKeycode = 9;
    private readonly MacMouseTracker _tap = new((_, _, _, _, _, _) => { });
    private readonly Channel<string?> _presses = Channel.CreateBounded<string?>(
        new BoundedChannelOptions(1024) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public ChannelReader<string?> Presses => _presses.Reader;

    public Task StartAsync() => _tap.StartAsync((1UL << KeyDown) | (1UL << FlagsChanged), OnEvent,
        error => _presses.Writer.TryComplete(error), "keyboard");

    public Task StopAsync()
    {
        _tap.Dispose();
        _presses.Writer.TryComplete();
        return Task.CompletedTask;
    }

    private void OnEvent(uint type, nint evt)
    {
        var code = MacMouseTracker.CGEventGetIntegerValueField(evt, KeyboardKeycode);
        if (type == FlagsChanged)
        {
            var (modifier, mask) = code switch
            {
                56 => ("LeftShift", 0x02UL),
                60 => ("RightShift", 0x04UL),
                59 => ("LeftCtrl", 0x01UL),
                62 => ("RightCtrl", 0x2000UL),
                58 => ("LeftAlt", 0x20UL),
                61 => ("RightAlt", 0x40UL),
                54 => ((string?)null, 0x10UL),
                55 => ((string?)null, 0x08UL),
                _ => ((string?)null, 0UL)
            };
            if ((MacMouseTracker.CGEventGetFlags(evt) & mask) != 0)
                _presses.Writer.TryWrite(modifier);
            return;
        }
        if (type != KeyDown) return;
        var name = code switch
        {
            36 or 76 => "Enter",
            48 => "Tab",
            51 => "Back",
            53 => "Escape",
            114 => "Insert",
            115 => "Home",
            116 => "PageUp",
            117 => "Delete",
            119 => "End",
            121 => "PageDown",
            123 => "Left",
            124 => "Right",
            125 => "Down",
            126 => "Up",
            122 => "F1", 120 => "F2", 99 => "F3", 118 => "F4",
            96 => "F5", 97 => "F6", 98 => "F7", 100 => "F8",
            101 => "F9", 109 => "F10", 103 => "F11", 111 => "F12",
            _ => null
        };
        _presses.Writer.TryWrite(name);
    }
}
