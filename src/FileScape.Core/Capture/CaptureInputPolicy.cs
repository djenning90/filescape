namespace FileScape.Core.Capture;

/// <summary>The kinds of input event the capture freeze tells apart (the app maps an engine event onto one).</summary>
public enum BufferedInputKind
{
    KeyPress,
    KeyRelease,

    /// <summary>A held key's automatic repeat.</summary>
    KeyEcho,

    /// <summary>A mouse button press.</summary>
    MouseButton,

    /// <summary>A mouse button release (the end of a drag or a click).</summary>
    MouseRelease,

    MouseMotion,
    Wheel,
    Other,
}

/// <summary>
/// What happens to input that arrives while a capture holds the frame still (SHOT-03, AD-100). The freeze lasts a frame or
/// two, so nothing is lost on purpose: events are buffered and replayed in order once the restore has run. Repeats are
/// dropped (the held key is still held when play resumes). The buffer is bounded at <see cref="MaxBufferedEvents"/>; mouse
/// motion is dropped first (beyond <see cref="MotionBudgetEvents"/>, since motion is the only flood and its later events
/// carry the pointer position anyway), and releases are always kept (a lost release would leave a key held or a drag
/// going). The app handles a screenshot press itself before asking (it is a new request, not buffered).
/// Preserve: releases are never dropped; the bound stays small (a few frames of input, not a recording).
/// </summary>
public static class CaptureInputPolicy
{
    /// <summary>The most events kept while frozen (releases may go beyond it). 128 is many frames of fast typing and clicking.</summary>
    public const int MaxBufferedEvents = 128;

    /// <summary>Mouse motion is kept only while fewer events than this are buffered (half the buffer: motion never crowds out keys).</summary>
    public const int MotionBudgetEvents = MaxBufferedEvents / 2;

    /// <summary>Whether to buffer an event of <paramref name="kind"/> when <paramref name="bufferedCount"/> are already buffered.</summary>
    public static bool Keep(BufferedInputKind kind, int bufferedCount) => kind switch
    {
        BufferedInputKind.KeyEcho => false,
        BufferedInputKind.KeyRelease or BufferedInputKind.MouseRelease => true,
        BufferedInputKind.MouseMotion => bufferedCount < MotionBudgetEvents,
        _ => bufferedCount < MaxBufferedEvents,
    };
}
