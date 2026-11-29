using System.Runtime.Versioning;
using FileScape.Core.Model;
using FileScape.Core.Scanning;
using Microsoft.Win32;

namespace FileScape.Platform.Windows;

/// <summary>
/// Windows location discovery (AD-17, LOC-01): logical drives and the registered WSL distributions, read from cheap
/// system information only (DriveInfo's drive types and <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss</c>);
/// nothing is listed until it is visited and WSL is never started. Moved unchanged from <c>Locations.Discover</c>,
/// <c>Locations.WslDistributions</c>, <c>Locations.DefaultWslDistribution</c> and <c>WslHome.DefaultUid</c>.
/// Preserve: no call blocks on a slow drive (IsReady and VolumeLabel are not read); every failure gives an empty answer.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsLocations : ILocationProvider
{
    /// <summary>
    /// Drives and registered WSL distributions. The "/" answer off Windows is kept from the moved code only as a guard:
    /// this type is composed on Windows alone (PlatformChoice), and POSIX hosts use <c>PosixLocations</c>.
    /// </summary>
    public IReadOnlyList<LocationSeed> Discover()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [new LocationSeed("/", "/", LocationKind.Volume, CaseSensitive: true)];
        }

        var list = new List<LocationSeed>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                // DriveType is cheap; IsReady/VolumeLabel can block on network or optical drives, so they are not read here.
                list.Add(new LocationSeed(d.Name, d.Name, LocationKind.Drive, false, d.DriveType switch
                {
                    DriveType.Fixed => "local drive",
                    DriveType.Removable => "removable drive",
                    DriveType.Network => "network drive",
                    DriveType.CDRom => "optical drive",
                    _ => "drive",
                }));
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        foreach (var name in WslDistributions())
        {
            list.Add(new LocationSeed(name, Locations.WslPrefix + name, LocationKind.Wsl, CaseSensitive: true, "WSL · Linux"));
        }

        return list;
    }

    /// <summary>Registered WSL distribution names (HKCU\…\Lxss), without starting WSL.</summary>
    public IReadOnlyList<string> WslDistributions()
    {
        if (!OperatingSystem.IsWindows()) return [];
        var names = new List<string>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
            if (key == null) return names;
            foreach (var sub in key.GetSubKeyNames())
            {
                using var d = key.OpenSubKey(sub);
                if (d?.GetValue("DistributionName") is string n && !string.IsNullOrWhiteSpace(n)) names.Add(n);
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    /// <summary>The default WSL distribution's name, used for pasted Linux paths such as /home/user.</summary>
    public string? DefaultWslDistribution()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
            if (key?.GetValue("DefaultDistribution") is string guid)
            {
                using var d = key.OpenSubKey(guid);
                if (d?.GetValue("DistributionName") is string n) return n;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        return WslDistributions() is [var first, ..] ? first : null;
    }

    /// <summary>The distribution's default user id from the registry (Windows only), or null when it is not recorded (moved from <c>WslHome.DefaultUid</c>).</summary>
    public int? WslDefaultUid(string distro)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
            if (key == null) return null;
            foreach (var sub in key.GetSubKeyNames())
            {
                using var d = key.OpenSubKey(sub);
                if (d?.GetValue("DistributionName") is string n && n.Equals(distro, StringComparison.OrdinalIgnoreCase) && d.GetValue("DefaultUid") is int uid) return uid;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        return null;
    }
}
