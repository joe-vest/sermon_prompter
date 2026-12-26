using System.Text.Json.Serialization;

namespace SermonPrompter.Core;

public enum PaceState { NoTarget, TooEarly, OnPace, Behind, Ahead }

/// <param name="Expected">Where the time says you should be, 0 to 1.</param>
/// <param name="Drift">How far behind (positive) or ahead (negative) you are.</param>
public readonly record struct Pace(PaceState State, double Expected, TimeSpan Drift)
{
    public const double Tolerance = 0.05;
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(2);

    public static Pace Evaluate(double fraction, TimeSpan elapsed, TimeSpan? target)
    {
        if (target is not { } t || t <= TimeSpan.Zero) return new(PaceState.NoTarget, 0, TimeSpan.Zero);
        double expected = elapsed / t;
        double shown = Math.Clamp(expected, 0, 1);
        var drift = elapsed - t * fraction;
        if (elapsed < Grace) return new(PaceState.TooEarly, shown, drift);
        if (fraction >= 0.999) return new(PaceState.OnPace, shown, TimeSpan.Zero);
        double gap = fraction - expected;
        var state = gap < -Tolerance ? PaceState.Behind : gap > Tolerance ? PaceState.Ahead : PaceState.OnPace;
        return new(state, shown, drift);
    }

    public string Label
    {
        get
        {
            int minutes = Math.Max(1, (int)Math.Round(Math.Abs(Drift.TotalMinutes)));
            return State switch
            {
                PaceState.Behind => $"{minutes} min behind",
                PaceState.Ahead => $"{minutes} min ahead",
                PaceState.OnPace => "on pace",
                _ => "",
            };
        }
    }
}

/// <summary>A timer that keeps counting through a restart, because it stores when it was started.</summary>
public sealed class SermonTimer
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(3);

    public TimeSpan Accumulated { get; set; }
    public DateTimeOffset? RunningSince { get; set; }

    [JsonIgnore] public bool IsRunning => RunningSince != null;
    [JsonIgnore] public bool IsStarted => IsRunning || Accumulated > TimeSpan.Zero;

    public TimeSpan Elapsed(DateTimeOffset now)
    {
        var running = RunningSince is { } since && now > since ? now - since : TimeSpan.Zero;
        return Accumulated + running;
    }

    public void Start(DateTimeOffset now) => RunningSince ??= now;

    public void Pause(DateTimeOffset now)
    {
        Accumulated = Elapsed(now);
        RunningSince = null;
    }

    public void Reset()
    {
        Accumulated = TimeSpan.Zero;
        RunningSince = null;
    }
}
