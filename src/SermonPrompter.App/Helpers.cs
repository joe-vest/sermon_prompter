using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SermonPrompter.Core;

namespace SermonPrompter.App;

/// <summary>A button that only acts when held for half a second, for actions that must not happen by accident.</summary>
public sealed class HoldButton : Button
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    public event EventHandler? Held;

    public HoldButton()
    {
        _timer.Tick += (_, _) => { _timer.Stop(); Held?.Invoke(this, EventArgs.Empty); };
        Unloaded += (_, _) => _timer.Stop();
    }

    protected override void OnIsPressedChanged(System.Windows.DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        if (IsPressed) _timer.Start(); else _timer.Stop();
    }
}

/// <summary>Stops the display and laptop going to sleep until disposed.</summary>
public sealed partial class ScreenAwake : IDisposable
{
    private const uint Continuous = 0x80000000, SystemRequired = 1, DisplayRequired = 2;

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);

    public ScreenAwake() => SetThreadExecutionState(Continuous | SystemRequired | DisplayRequired);
    public void Dispose() => SetThreadExecutionState(Continuous);
}

internal static class ColorHelpers
{
    public static SolidColorBrush Brush(this Rgb c)
    {
        var brush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }
}
