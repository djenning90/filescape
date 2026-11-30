using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace FileScape.Platform.Windows;

/// <summary>
/// Reads a Windows reparse point's tag (LINK-01, AD-18), which directory enumeration does not expose:
/// FindFirstFileExW's dwReserved0 for one path. The scanner is handed <see cref="ReadTag"/> as
/// <c>WorldExplorer.Options.ReadReparseTag</c> and classifies with the pure <c>FileScape.Core.Scanning.Reparse.Classify</c>.
/// Preserve: null (never an exception) when the tag cannot be read or the entry is not a reparse point.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsReparse
{
    /// <summary>The reparse tag of a path (Windows), or null if it cannot be read or this is not Windows.</summary>
    public static uint? ReadTag(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var h = FindFirstFileExW(path, 1 /* FindExInfoBasic */, out var data, 0, IntPtr.Zero, 0);
        if (h == new IntPtr(-1))
        {
            return null;
        }

        FindClose(h);
        return (data.Attributes & (uint)FileAttributes.ReparsePoint) != 0 ? data.Reserved0 : null;
    }

    /// <summary>
    /// WIN32_FIND_DATAW, laid out field for field for P/Invoke (260 = MAX_PATH, 14 = the 8.3 name buffer). Only
    /// <see cref="Attributes"/> and <see cref="Reserved0"/> (dwReserved0: the reparse tag when the entry is a reparse point) are read.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Win32FindData
    {
        public uint Attributes;
        public uint CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh;
        public uint SizeHigh, SizeLow;
        public uint Reserved0, Reserved1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string FileName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string AlternateFileName;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstFileExW(string fileName, int infoLevel, out Win32FindData data, int searchOp, IntPtr filter, int flags);

    [DllImport("kernel32.dll")]
    private static extern bool FindClose(IntPtr handle);
}
