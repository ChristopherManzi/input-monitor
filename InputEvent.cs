namespace InputMonitor;

internal enum InputKind
{
    Keyboard,
    MouseButton,
    MouseWheel,
    Hid,
    Device,
}

/// <summary>A single, discrete input event together with every detail we could read.</summary>
internal sealed class InputEvent
{
    public required InputKind Kind { get; init; }

    /// <summary>Short form for the headline, e.g. "Shift + F5 ↓" or "Left button ↓".</summary>
    public required string Label { get; init; }

    /// <summary>All technical details on a single line.</summary>
    public required string Technical { get; init; }

    public required DeviceDescription Device { get; init; }

    /// <summary>Extra note when the input has a known side effect.</summary>
    public string Hint { get; init; } = "";

    public DateTime Timestamp { get; } = DateTime.Now;
}

/// <summary>
/// Mouse movement. Reported separately because it fires hundreds of times per second
/// and would otherwise make the history unusable.
/// </summary>
internal sealed record MouseMoveInfo(int ScreenX, int ScreenY, int DeltaX, int DeltaY, bool Absolute);
