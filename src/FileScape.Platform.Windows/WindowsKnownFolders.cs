using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using FileScape.Core.Planets;

namespace FileScape.Platform.Windows;

/// <summary>
/// Windows known folders asked of the shell (SHGetKnownFolderPath): the picture libraries a gallery recognises
/// (PLANET-130; moved unchanged from <c>PictureLibraries.FromSystem</c>) and Downloads, which has no
/// <see cref="Environment.SpecialFolder"/> (PROM-01; moved unchanged from <c>Main.DownloadsFolder</c>).
/// Preserve: paths only — no folder is created, listed or read.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsKnownFolders
{
    /// <summary>
    /// This PC's picture folders: the Pictures, Camera Roll, Screenshots and Saved Pictures known folders (resolved by
    /// Windows, so a redirection into OneDrive is followed) and <c>%OneDrive%\Pictures</c>. Empty on other hosts. Asks
    /// for paths only, never creating a folder (KF_FLAG_DONT_VERIFY: a missing folder is not checked).
    /// </summary>
    public static PictureLibraries SystemPictureLibraries()
    {
        if (!OperatingSystem.IsWindows()) return PictureLibraries.Empty;
        var paths = new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
        foreach (var id in KnownPictureFolders) paths.Add(KnownFolderPath(id) ?? "");
        if (Environment.GetEnvironmentVariable("OneDrive") is { Length: > 0 } od) paths.Add(Path.Combine(od, "Pictures"));
        return new PictureLibraries(paths);
    }

    /// <summary>FOLDERID_CameraRoll, FOLDERID_Screenshots and FOLDERID_SavedPictures (KnownFolders.h; fixed by Windows).</summary>
    private static readonly Guid[] KnownPictureFolders =
    [
        new("AB5FB87B-7CE2-4F83-915D-550846C9537B"),
        new("B7BEDE81-DF94-4682-A7D8-57A52620B86F"),
        new("3B193882-D3AD-4EAB-965A-69829D1FB59F"),
    ];

    /// <summary>KF_FLAG_DONT_VERIFY: return the path without checking (or creating) the folder.</summary>
    private const uint KnownFolderDontVerify = 0x00004000;

    private static string? KnownFolderPath(Guid id)
    {
        try
        {
            if (SHGetKnownFolderPath(id, KnownFolderDontVerify, IntPtr.Zero, out var p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); }
            finally { Marshal.FreeCoTaskMem(p); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    /// <summary>Downloads has no <see cref="Environment.SpecialFolder"/>; it is asked of the shell by its known-folder id.</summary>
    public static string? DownloadsFolder()
    {
        var id = new Guid("374DE290-123F-4565-9164-39C4925E467B"); // FOLDERID_Downloads
        if (SHGetKnownFolderPathRef(ref id, 0, IntPtr.Zero, out var p) != 0) return null;
        try
        {
            return Marshal.PtrToStringUni(p);
        }
        finally
        {
            Marshal.FreeCoTaskMem(p);
        }
    }

#pragma warning disable SYSLIB1054
    /// <summary>The same shell32 export declared as <c>Main.DownloadsFolder</c> had it (the id by reference).</summary>
    [DllImport("shell32.dll", EntryPoint = "SHGetKnownFolderPath")]
    private static extern int SHGetKnownFolderPathRef(ref Guid id, uint flags, IntPtr token, out IntPtr path);
#pragma warning restore SYSLIB1054
}
