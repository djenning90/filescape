using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using FileScape.Core.Capture;

namespace FileScape.Platform.Windows;

/// <summary>
/// The Windows clipboard for screenshots (SHOT-05, AD-101), through user32/kernel32 directly: Godot 4.7.2 can only put
/// text on the clipboard, and FileScape uses neither WinForms nor WPF. Each call creates a message-only owner window,
/// opens the clipboard (retrying <see cref="ClipboardOpenAttempts"/> times, <see cref="ClipboardRetryDelay"/> apart, while
/// a clipboard manager or Win+V history holds it), empties it, and sets two formats from global memory: the registered
/// "PNG" format (exact pixels for Office, browsers, GIMP, Paint.NET) and CF_DIB (Paint, Word and everything else; Windows
/// synthesises CF_BITMAP and CF_DIBV5 from it). The data is rendered at once (no delayed rendering), so the picture stays
/// on the clipboard after FileScape exits and the thread needs no message pump.
/// <para>
/// Call only from the screenshot worker's thread (<see cref="ScreenshotWorker"/>, STA): opening, emptying, setting,
/// closing and the owner window's create/destroy all happen on that one thread within one call. Never call it from a
/// test or a probe: it replaces the person's clipboard (probes use <see cref="RecordingImageClipboard"/>).
/// </para>
/// Preserve: memory is allocated before the clipboard is emptied (an allocation failure keeps the person's clipboard); a
/// handle passed to SetClipboardData successfully belongs to the system and is never freed; one that was not accepted is
/// freed here; CloseClipboard and DestroyWindow always run; the picture counts as copied only if CF_DIB was set (the PNG
/// format alone is not understood by every program), and a failed CF_DIB leaves the clipboard empty, not PNG-only.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsImageClipboard : IImageClipboard
{
    /// <summary>How many times to try opening a busy clipboard (with <see cref="ClipboardRetryDelay"/>: ≈ ¼ s in all,
    /// longer than a clipboard manager holds it, short enough that a capture burst does not queue up behind it).</summary>
    public const int ClipboardOpenAttempts = 10;

    /// <summary>The wait between attempts to open a busy clipboard.</summary>
    public static readonly TimeSpan ClipboardRetryDelay = TimeSpan.FromMilliseconds(25);

    public const string BusyReason = "the clipboard is busy";

    private const uint CfDib = 8, GmemMoveable = 0x0002;
    private static readonly IntPtr HwndMessage = new(-3);

    public ClipboardResult SetImage(byte[] png, byte[] dib, int width, int height, long sequence)
    {
        // Both global blocks are made before the clipboard is opened and emptied: the likely failure (not enough memory for
        // a large frame) then leaves the person's clipboard as it was, which is what "not copied" tells them.
        var dibBlock = ToGlobal(dib, out var allocError);
        if (dibBlock == IntPtr.Zero) return new(false, Failed("not enough memory to copy the picture", allocError));
        var pngFormat = RegisterClipboardFormatW("PNG");
        var pngBlock = pngFormat != 0 ? ToGlobal(png, out _) : IntPtr.Zero; // best effort: CF_DIB decides
        try
        {
            var owner = CreateWindowExW(0, "STATIC", "FileScape screenshot clipboard", 0, 0, 0, 0, 0, HwndMessage, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (owner == IntPtr.Zero) return new(false, Failed("couldn't prepare the clipboard", Marshal.GetLastPInvokeError()));
            try
            {
                var opened = false;
                for (var attempt = 0; attempt < ClipboardOpenAttempts && !opened; attempt++)
                {
                    if (attempt > 0) Thread.Sleep(ClipboardRetryDelay);
                    opened = OpenClipboard(owner);
                }

                if (!opened) return new(false, BusyReason);
                try
                {
                    if (!EmptyClipboard()) return new(false, Failed("the clipboard refused the picture", Marshal.GetLastPInvokeError()));
                    if (pngBlock != IntPtr.Zero && SetClipboardData(pngFormat, pngBlock) != IntPtr.Zero) pngBlock = IntPtr.Zero; // the system owns it now
                    if (SetClipboardData(CfDib, dibBlock) != IntPtr.Zero)
                    {
                        dibBlock = IntPtr.Zero; // the system owns it now
                        return new(true, null);
                    }

                    var dibError = ErrorOr(UnknownError);
                    // Not copied: do not leave a PNG-only clipboard that most programs read as empty (the old contents are
                    // gone already; EmptyClipboard is the honest state for "not copied").
                    EmptyClipboard();
                    return new(false, Failed("the clipboard refused the picture", dibError));
                }
                finally
                {
                    CloseClipboard();
                }
            }
            finally
            {
                DestroyWindow(owner);
            }
        }
        finally
        {
            if (pngBlock != IntPtr.Zero) GlobalFree(pngBlock);
            if (dibBlock != IntPtr.Zero) GlobalFree(dibBlock);
        }
    }

    /// <summary>Copies <paramref name="bytes"/> into a new moveable global block; <see cref="IntPtr.Zero"/> and the Win32 error on failure.</summary>
    private static IntPtr ToGlobal(byte[] bytes, out int error)
    {
        error = 0;
        var h = GlobalAlloc(GmemMoveable, (UIntPtr)bytes.Length);
        if (h == IntPtr.Zero)
        {
            error = ErrorOr(ErrorNotEnoughMemory);
            return IntPtr.Zero;
        }

        var p = GlobalLock(h);
        if (p == IntPtr.Zero)
        {
            error = ErrorOr(ErrorNotEnoughMemory);
            GlobalFree(h);
            return IntPtr.Zero;
        }

        Marshal.Copy(bytes, 0, p, bytes.Length);
        GlobalUnlock(h);
        return h;
    }

    private const int ErrorNotEnoughMemory = 8, UnknownError = -1;

    /// <summary>The last Win32 error, or <paramref name="fallback"/> when the call left none (so a failure is never "0").</summary>
    private static int ErrorOr(int fallback) => Marshal.GetLastPInvokeError() is var e and not 0 ? e : fallback;

    private static string Failed(string what, int error) => string.Create(CultureInfo.InvariantCulture, $"{what} (Windows error {error})");

#pragma warning disable SYSLIB1054 // DllImport like the other interop in Core; nothing here is on a hot path
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint format, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterClipboardFormatW(string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr handle);
#pragma warning restore SYSLIB1054
}
