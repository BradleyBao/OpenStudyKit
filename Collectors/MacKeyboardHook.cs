using System.Threading.Channels;

namespace OpenStudyKit.Collectors;

internal sealed class MacKeyboardHook : IKeyboardHook
{
    private const uint KeyDown = 10, FlagsChanged = 12, KeyboardKeycode = 9;
    private readonly Channel<string?> _presses = Channel.CreateBounded<string?>(
        new BoundedChannelOptions(1024) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true });
    private MacInputEventTap? _tap;

    public ChannelReader<string?> Presses => _presses.Reader;

    public Task StartAsync()
    {
        _tap = new MacInputEventTap(OnInput);
        return _tap.StartAsync((1UL << (int)KeyDown) | (1UL << (int)FlagsChanged),
            error => _presses.Writer.TryComplete(error));
    }

    public Task StopAsync()
    {
        Interlocked.Exchange(ref _tap, null)?.Dispose();
        _presses.Writer.TryComplete();
        return Task.CompletedTask;
    }

    private void OnInput(uint type, nint input)
    {
        if (type is not (KeyDown or FlagsChanged)) return;
        var code = MacInputEventTap.CGEventGetIntegerValueField(input, KeyboardKeycode);
        // Modifier events are sent on both press and release. Use the side-specific flag.
        if (type == FlagsChanged && code != 57 && (MacInputEventTap.CGEventGetFlags(input) & ModifierMask(code)) == 0)
            return;
        _presses.Writer.TryWrite(KeyName(code));
    }

    private static ulong ModifierMask(long code) => code switch
    {
        56 => 0x02, 60 => 0x04, // Shift
        59 => 0x01, 62 => 0x2000, // Control
        58 => 0x20, 61 => 0x40, // Option
        55 => 0x08, 54 => 0x10, // Command
        63 => 0x800000, // Fn
        _ => 0
    };

    private static string? KeyName(long code) => code switch
    {
        56 => "LeftShift", 60 => "RightShift",
        59 => "LeftCtrl", 62 => "RightCtrl",
        58 => "LeftAlt", 61 => "RightAlt",
        36 or 76 => "Enter", 53 => "Escape", 48 => "Tab",
        114 => "Insert", 117 => "Delete", 51 => "Back",
        123 => "Left", 124 => "Right", 125 => "Down", 126 => "Up",
        115 => "Home", 119 => "End", 116 => "PageUp", 121 => "PageDown",
        122 => "F1", 120 => "F2", 99 => "F3", 118 => "F4", 96 => "F5", 97 => "F6",
        98 => "F7", 100 => "F8", 101 => "F9", 109 => "F10", 103 => "F11", 111 => "F12",
        _ => null
    };
}
