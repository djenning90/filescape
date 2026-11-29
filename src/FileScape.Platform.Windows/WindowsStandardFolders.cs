using System.Runtime.Versioning;
using FileScape.Core.Places;
using FileScape.Core.Planets;
using FileScape.Core.Platform;

namespace FileScape.Platform.Windows;

/// <summary>
/// The folders Windows names (PROM-01, PLANET-130): the profile, Desktop, Documents, Pictures, Music, Videos
/// (<see cref="Environment.SpecialFolder"/>, not verified) and Downloads (the shell's known folder), and the picture
/// libraries (<see cref="WindowsKnownFolders.SystemPictureLibraries"/>). The known-folder map is moved unchanged from
/// <c>Main.KnownFolders</c>: the same order, so the first name for a path wins as before.
/// Preserve: paths only; each call asks Windows again (callers cache).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsStandardFolders : IStandardFolders
{
    public IReadOnlyDictionary<string, string> KnownFolders()
    {
        var map = new Dictionary<string, string>(ProminenceContext.PathComparer);
        if (OperatingSystem.IsWindows())
        {
            void Add(Environment.SpecialFolder f, string name)
            {
                var path = Environment.GetFolderPath(f, Environment.SpecialFolderOption.DoNotVerify);
                if (!string.IsNullOrEmpty(path)) map.TryAdd(path.TrimEnd('\\'), name);
            }

            Add(Environment.SpecialFolder.UserProfile, "Home");
            Add(Environment.SpecialFolder.Desktop, "Desktop");
            Add(Environment.SpecialFolder.MyDocuments, "Documents");
            Add(Environment.SpecialFolder.MyPictures, "Pictures");
            Add(Environment.SpecialFolder.MyMusic, "Music");
            Add(Environment.SpecialFolder.MyVideos, "Videos");
            if (WindowsKnownFolders.DownloadsFolder() is { } downloads) map.TryAdd(downloads.TrimEnd('\\'), "Downloads");
        }

        return map;
    }

    public PictureLibraries PictureFolders() => WindowsKnownFolders.SystemPictureLibraries();
}
