# Porting FileScape: portability assessment and contributor guide

Status (2026-11-29, Milestone C phases 1 and 2, on main). FileScape is a Windows application today. This
guide says where its operating-system boundary is, what has been moved behind it, what each platform can do now, and
what a contributor writes to bring FileScape to Linux or macOS. **No Linux or macOS desktop port exists or is claimed.**
The portable projects build and pass their tests on Linux (WSL2, Ubuntu 24.04); the Godot app has never been launched
on Linux, and nothing has run on macOS.

Words used for status, as in `docs/development-methodology.md`: **demonstrated** (evidence recorded), **provisional**,
**unknown**, and here also **unsupported (reported)**: the capability is missing on purpose and FileScape says so.

## 1. The boundary

```
app/ (Godot 4.7 .NET)                                     FileScape.Core (net10.0, no engine, no OS interop)
┌───────────────────────────────────────────────┐        ┌────────────────────────────────────────────────┐
│ gameplay, UI, probes                          │        │ policy: scanning, layout, PathIdentity,         │
│   take OS services from AppPlatform.Services  │──uses──│ Locations (path rules), Reparse.Classify,       │
│ app/Scripts/Platform/AppPlatform.cs           │        │ TerminalLaunch / EditorLaunch (pure builders),  │
│   the one composition point                   │        │ ShellVerbs, ShellErrors, WindowsCommandLine     │
│ ConsoleLaunch (facade; adapter WindowsConsole)│        │ seams: IShellActions (+ShellCapabilities),      │
│ SkyAudio : SynthPlayer (vendored adapter)     │        │   ILocationProvider, IStandardFolders,          │
└──────────────┬────────────────────────────────┘        │   IThumbnailProvider, IImageClipboard,          │
               │ Windows only                             │   ReadReparseTag delegate, PlatformServices,    │
               ▼                                          │   PlatformChoice, PortableServices              │
┌───────────────────────────────────────────────┐        └────────────────────────────────────────────────┘
│ src/FileScape.Platform.Windows (net10.0)      │──implements──▲
│ every DllImport / COM / registry call;        │
│ [assembly: SupportedOSPlatform("windows")]    │
└───────────────────────────────────────────────┘
```

- **Core** holds product policy and the small interfaces the OS sits behind. It contains no `DllImport`, `ComImport`
  or registry call (since phase 2 the known-violation lists for Core and `app/Scripts` are empty; the one listed
  exception is the vendored synth adapter the app links in, below). What keeps interop out is `PlatformBoundaryTests`. The platform analyzer (CA1416, an error under `TreatWarningsAsErrors`) checks
  Core against Linux, macOS and Windows by the SDK's defaults, so an *unguarded* Windows-only call fails the build; a
  guarded one (`if (!OperatingSystem.IsWindows()) return …`) passes it, so CA1416 alone does not keep Windows APIs out.
- **`FileScape.Platform.Windows`** holds the Windows implementations. It references Core; Core never references it.
  It targets plain `net10.0` (not `-windows`), so it builds on Linux, and the assembly is
  `[assembly: SupportedOSPlatform("windows")]` (`AssemblyAttributes.cs`), so the analyzer makes every caller guard it.
  If its assembly cannot be loaded or bound at start-up (missing or mismatched in an export), `PlatformChoice` falls back
  to the portable services carrying the reason (`AdapterFailure`; `ConsoleLaunch.Detect` records the failure too). They
  cannot list folders on Windows (the scanner needs the adapter's reparse-tag reader), so `Main._Ready` reports the
  reason (an alert for a person, an error line under automation) and quits with exit code 1 instead of half-starting
  (tested with a throwing factory; not observed with a broken export).
- **The composition point** is `PlatformChoice.Create(host, recordShell, detachLaunches, windowsAdapter)` in Core,
  called by `AppPlatform.Compose` in the app. It is the only place that decides per OS. The Windows factory is passed
  in and called only on Windows; `AppPlatform` passes a separate, never-inlined method (`WindowsServices`) whose body
  alone names the adapter, so composing on Linux does not load the adapter assembly. `PlatformChoiceTests` proves this
  for `PlatformChoice`, `PortableServices` and that factory shape on WSL; it does not load the app.
  `Main._Ready` composes `AppPlatform.Services` once, right after `ConsoleLaunch.Detect()` and the command line; every
  shell, the image clipboard, locations, folders, thumbnails and the reparse reader come from it. `ConsoleLaunch`
  reaches the adapter's console probe through two more never-inlined `AppPlatform` methods (it runs before the services
  exist). By construction the app no longer names the adapter outside `AppPlatform.cs` (source scan), so nothing on
  Linux should load it; that has not been observed on a Linux desktop (section 6).
  **The one interop exception outside the adapter:** the synth's Godot adapter
  (`external/filescape-synth/godot/SynthPlayer.cs`, Milestone B, AD-102), which `app/FileScape.App.csproj` compiles
  into the app through a `Compile` link, declares `DllImport`s for MMCSS (`avrt`) and the timer resolution (`winmm`)
  and calls them behind `OperatingSystem.IsWindows()`. It is vendored and read-only here (the synth project's to
  port), so `PlatformBoundaryTests` lists it explicitly with that reason rather than moving it.
- **Engine-provided services** stay with Godot: windows and DPI, input, rendering, audio output, the text clipboard
  (`DisplayServer.ClipboardSet`), native file dialogs (`DisplayServer.FileDialogShow` with a Godot `FileDialog`
  fallback), `OS.GetUserDataDir()`. They are portable as far as Godot is; none is validated on Linux for FileScape.
- **.NET-portable services** stay as they are: `Environment.SpecialFolder` (XDG on Linux), `DriveInfo`,
  `FileSystemEnumerable`, `LinkTarget`, `File.GetUnixFileMode`, `Process`.

Enforcement: `tests/FileScape.Core.Tests/PlatformBoundaryTests.cs` and `PlatformChoiceTests.cs` /
`PlatformChoiceWindowsTests.cs`. The boundary tests scan every C# source of Core and of the app (everything under
`app/` and the files `app/*.csproj` links in with `Compile Include`), whole and with comments and string contents
removed, and keep explicit, shrinking lists, each entry with its reason:

- interop (`DllImport`, `LibraryImport`, `ComImport`, `GeneratedComInterface`/`GeneratedComClass` in any attribute
  position, across lines, with a target or through a `using` alias; `extern` methods; `ComWrappers`; `NativeLibrary`;
  unmanaged function pointers; COM activation by CLSID/ProgID; the registry): only `SynthPlayer.cs` (above);
- Windows programs named in code (`…cmd.exe` in a string, or `Process.Start("explorer")`, `ProcessStartInfo("powershell")`,
  Godot's `OS.Execute("rundll32", …)` without `.exe`), and process starts of any kind (only `SampleSky`'s `mklink`);
- OS branches (`OperatingSystem.Is…`, `RuntimeInformation.IsOSPlatform`, `OSPlatform.…`, `Environment.OSVersion`,
  Godot's `OS.GetName()` / `OS.HasFeature("windows")`), counted per file: the composition (`PlatformChoice`,
  `AppPlatform`), path rules (`Locations`, `WorldExplorer`, `Main.World`), the capture thread's STA, the sample's
  junction, `ConsoleLaunch` and the vendored `SynthPlayer`;
- the Core assembly by reflection (P/Invoke methods, `ComImport` and generated-COM types, `ComWrappers` subclasses);
- the adapter assembly's metadata (never loaded) for its Windows-only marker; Core does not reference the adapter;
  only the composition names the adapter in the app.

Only build folders (`bin`, `obj`, `bin.win`, `obj.win`, `.godot`, by exact name) are skipped. Each detection is proven
by a planted spelling in the tests' own theories, and was shown failing on planted files in a scratch copy (PD-1,
2026-11-30). It is a scan, not a compiler: for the app (whose assembly is Godot's and is not loaded by the tests) it is
the only check, and a deliberate evasion (reflection, generated sources) can still pass it.

### What is OS-specific, what is Godot, what is policy

| Concern | Kind | Where |
|---|---|---|
| Opening, revealing, starting programs | OS | `WindowsShellActions`, `DesktopShell` (adapter) |
| Which verb a folder or file opens with, risky extensions, error wording | Policy (Windows-flavoured) | `ShellVerbs`, `LaunchRisk`, `ShellErrors` (Core) |
| Quoting a Windows command line | Policy (pure) | `WindowsCommandLine` (Core): the recorded test log depends on it |
| Terminal and editor discovery | OS | `WindowsDeveloperTools` via `PlatformServices.FindWindowsTerminal` / `FindVsCode` |
| Which terminal/editor command for a folder | Policy (pure) | `TerminalLaunch.For`, `EditorLaunch.Options` (Core) |
| Location roots, WSL distributions | OS | `WindowsLocations` / `PosixLocations` (`ILocationProvider`) |
| Normalising, splitting and comparing paths | Policy (by path shape) | `Locations`, `PathIdentity` (Core) |
| Reparse tags | OS | `WindowsReparse.ReadTag` via `WorldExplorer.Options.ReadReparseTag` |
| What a reparse entry is | Policy | `Reparse.Classify` (Core): a null tag means a POSIX link |
| Known folders, picture libraries | OS | `WindowsStandardFolders` (`IStandardFolders`) |
| Thumbnails | OS | `WindowsThumbnails` over `ShellThumbnails` (`IThumbnailProvider`) |
| Image clipboard | OS | `IImageClipboard` (`PlatformServices.ImageClipboard`): `WindowsImageClipboard` (adapter), `UnsupportedImageClipboard` |
| Console wrapper and job object | OS (start-up) | `ConsoleLaunch` (app facade) → `WindowsConsole` (adapter), `ConsoleState` (Core) |
| Audio thread priority (MMCSS, timer resolution) | OS | the synth's `SynthPlayer` (vendored, `external/filescape-synth/godot/`) |
| Hidden, system and cloud attributes | Policy over .NET attributes | `DirectoryScanner.FlagsFor`, `Reparse.IsCloudTag` |
| Text clipboard, dialogs, windows, input | Godot | `DisplayServer` |

## 2. Capability matrix

Windows: the adapter, demonstrated by the Windows test suite and the journeys listed in section 7. Linux: what the
portable services do, demonstrated by `PlatformChoiceTests` on WSL (contract only; no Linux GUI run); since phase 2 the
app composes those same services off Windows (`AppPlatform.Compose`), which has not been observed on a Linux desktop
(section 6). macOS: the same code path as Linux; **not validated** (no macOS host).

| Area | Windows | Linux (today) | macOS (today) | Linux/macOS adapter to write |
|---|---|---|---|---|
| Open a file with its app / a folder in the file manager | ShellExecuteEx (explicit `open` verb for folders, PLANET-191); via Explorer outside the console job (PLANET-89) | unsupported. Portable services: "FileScape cannot open … on Linux yet: it has no Linux shell adapter …" (`Unsupported`) | same | `xdg-open` / `gio open`; macOS `open` |
| Show in folder, item selected | SHOpenFolderAndSelectItems | unsupported (as above) | same | `org.freedesktop.FileManager1.ShowItems` over D-Bus, else open the parent (`RevealSelectsItem = false`); macOS `open -R` |
| Start a program with arguments | ShellExecuteEx, `WindowsCommandLine` quoting | unsupported (as above) | same | `Process.Start` with `ArgumentList`, `UseShellExecute = false`, stdio redirected to null, detached (`setsid`) |
| Risky-to-open classification (FILE-03) | extension list (`LaunchRisk`) | Windows list only: the executable bit, `.desktop`, `.sh`, `.AppImage` are **not** recognised | `.app`, `.command`, `.pkg` not recognised | per-OS `LaunchRisk` (policy, Core) |
| Terminal here | Windows Terminal (`wt.exe -d`) or PowerShell; a WSL folder opens `wsl.exe -d <distro> --cd` | none: `TerminalLaunch.For` gives null for a POSIX path, the row is not offered | same | `$TERMINAL`, `x-terminal-emulator`, `gnome-terminal --working-directory`, `konsole --workdir`; macOS `open -a Terminal` |
| Open project in an editor | `.sln` association; VS Code (`Code.exe`); VS Code WSL remote | "No editor found for this project here" | same | `code` on PATH; a POSIX case in `EditorLaunch.Options` |
| Text clipboard | Godot | Godot (X11/Wayland per Godot; unknown for FileScape) | Godot | none |
| Image clipboard (screenshots) | `WindowsImageClipboard` (PNG + DIB) | `UnsupportedImageClipboard` (reported) | same | `wl-copy --type image/png` or `xclip -selection clipboard -t image/png`; macOS NSPasteboard |
| Screenshot folder, preferences, user data | `SpecialFolder` (Pictures, AppData), Godot user dir | .NET maps these to XDG; provisional | provisional | none expected; verify |
| Known folders (prominence, root landmark places) | profile, Desktop, Documents, Downloads (shell), Pictures, Music, Videos | none (`NoStandardFolders`) | none | XDG user dirs (`~/.config/user-dirs.dirs`); macOS `~/Desktop` … |
| Picture libraries (galleries) | Pictures (redirection followed), Camera Roll, Screenshots, Saved Pictures, `%OneDrive%\Pictures` | none; galleries by contents and marker still work | none | XDG `PICTURES` dir; macOS `~/Pictures` |
| Location roots | drives (`DriveInfo`) + WSL distributions (registry) | `/` only (`PosixLocations`) | `/` only | `/proc/self/mountinfo` filtered to `/`, `/home`, `/media/*`, `/run/media/*`, `/mnt/*` (skip pseudo filesystems); macOS `/Volumes` |
| WSL integration (`\\wsl.localhost`, `/mnt/c`, default distro, `~`) | yes | n/a (a WSL distribution seen from Windows) | n/a | none |
| Case rules | drives insensitive, WSL and `/` sensitive (by path shape) | sensitive | **sensitive assumed; APFS is insensitive by default** | `ILocationProvider.Discover` seeds `CaseSensitive` per root (macOS: `pathconf(_PC_CASE_SENSITIVE)`) |
| Broad places (LOC-02) | roots, the profile, OneDrive | depth ≤ 1 only: `/home/you` is **not** broad | same | a POSIX rule in `Locations.IsBroad` (home, cloud mounts) |
| Links | reparse tags: symlinks, junctions, mounted volumes, WSL links, app aliases, cloud files | symbolic links via `LinkTarget` (demonstrated: `PosixFact` tests) | provisional | none |
| Listing errors | Win32 codes in `HResult` (`WorldExplorer.ClassifyFailure`) | errno-based `HResult`: not-ready / network cases fall to the default; **unknown** | unknown | errno mapping, with tests |
| Hidden / system files | attributes | dot-names are `Hidden` (.NET) | same | none |
| Cloud placeholders | cloud reparse tags + recall attributes: never read whole | none to detect | **File Provider "dataless" files not detected: reading one may download it** | macOS `SF_DATALESS` check before any read |
| Thumbnails | Windows thumbnail cache and handlers (`WindowsThumbnails`) | not read (`NoThumbnails`): FileScape decodes what it may; a refused picture says "FileScape does not read Linux's thumbnails" (the desktop's cache exists; FileScape has no adapter for it) | same | read-only freedesktop cache `~/.cache/thumbnails/{normal,large,x-large,xx-large}/md5(uri).png`; macOS QuickLook (native) |
| Native file dialog | Godot native dialog | Godot (portal); unknown | Godot; unknown | none expected |
| Console wrapper / job | `ConsoleLaunch` (job detection, exit report) | reports "not Windows" | same | none expected (a terminal launch has no job) |
| Audio thread priority | MMCSS "Pro Audio", 1 ms timer | thread priority only; glitch behaviour unknown | unknown | optional (`SCHED_RR` needs privileges; usually not needed) |
| Permissions | never changed by the product | same | same | none |
| Starter Sky sample's junction | `cmd /c mklink /J` | skipped | skipped | `Directory.CreateSymbolicLink` in `SampleSky` |

## 3. Semantic differences a port must respect

Preserve native filesystem semantics; do not force Windows rules onto POSIX.

- **Case.** Identity is decided by path shape (`PathIdentity`): exact for POSIX paths. macOS volumes are usually
  case-insensitive (APFS default) and some Linux filesystems can be (ext4 casefold, mounted NTFS/FAT). The location
  provider must seed `CaseSensitive` per root from the filesystem, not from the OS.
- **Mounts, not drives.** POSIX has one tree. Location roots are mount points worth offering, not every mount:
  `/proc`, `/sys`, `/dev`, `/run` (except `/run/media`), snap squashfs and other pseudo filesystems must stay out
  (`ListAhead` already refuses to list Linux system filesystems ahead).
- **Links.** POSIX has symbolic links only (plus bind mounts, which look like ordinary folders). `Reparse.Classify`
  treats a null tag as a symbolic link; a POSIX port passes no `ReadReparseTag`. Junction, mounted-volume and app-alias
  cases do not exist there. Hard links exist on both and are not shown as links.
- **Cloud files.** Windows' cloud tags and recall attributes tell FileScape not to read a placeholder. Linux has no
  common equivalent (rclone/FUSE mounts look ordinary: treat them as broad by mount type). macOS File Provider files
  can be dataless: reading one downloads it, so a macOS port must detect `SF_DATALESS` before reading thumbnails,
  READMEs or pictures.
- **Errors.** On Windows FileScape decodes Win32 codes from `HResult`. On Unix .NET builds `HResult` from errno, so the
  "device not ready" and "network path" cases need an errno mapping (`ENOTCONN`, `EHOSTDOWN`, `ESTALE`, `EIO`) with
  tests; until then they fall to the generic message.
- **Executables.** On POSIX "runs code when opened" is the executable bit and launcher files (`.desktop`), not an
  extension list. `LaunchRisk` needs a POSIX rule before opening is enabled there.
- **Detaching started programs.** Windows needs `OutsideJob` because of the console wrapper's job (PLANET-89). On
  POSIX the equivalent hazard is a child holding FileScape's terminal or pipes: start with stdio redirected and in its
  own session (`DetachLaunches` is the flag the adapter receives).
- **Messages.** Thumbnail reasons use `IThumbnailProvider.NoThumbnailClause`; the card's and the screenshot buttons'
  tooltips take the file manager's name from `ShellCapabilities.FileManagerName`, and the reader's Open its opener's
  name from `ShellCapabilities.OpenerName`. Still Windows-worded: the root mark's "Show in Explorer" label and its
  toasts, the card's "with Windows" Open tooltips and confirmations, the reader's "Enter there opens it with Windows"
  toast, the picture viewer's and preview's "Open with Windows" buttons, Help text, and Places' "as Explorer does"
  note (all reached only on Windows data or harmless elsewhere; a port reviews them).
- **Capabilities are reported and consumed.** The OS shells report `Capabilities` consistently with their results
  (`WindowsShellActions` reports none off Windows; `UnsupportedShellActions` none, refusing every action), and refusals
  carry `ShellResult.Unsupported`. The recorder (`--test-shell=record`) is the deliberate exception: it reports the
  OS shell's capabilities but records every request and answers success whatever they say, so a probe sees what the
  UI asked for. Callers must therefore gate on `Capabilities` before acting; a path that does not would show successes
  in record mode that a real user of that host would not get. The capability-consuming UI paths:
  - the card's Open and Show in folder are off with a "not available here" reason when the shell cannot do them on
    live data (`SelectionActions.For(view, target, capabilities)`); the hub's Open also needs
    `ShellCapabilities.ComputerView` (Windows: `shell:MyComputerFolder`; none elsewhere), and the Show in folder
    tooltip promises a selection only when `RevealSelectsItem` is true;
  - the reading view (`ReaderActions`): its Open button is off with the reason when `!CanOpen` on live data, Open from
    the reader (button or Enter) is refused before any "can run a program" question, web links in a document are
    refused before the shell is asked, and the button's label and the question name `ShellCapabilities.OpenerName`
    ("Windows") only where the shell gives one;
  - the screenshot feedback's Show in folder and Settings' Show folder follow `CanReveal`/`CanOpen`;
  - the root mark's terminal and file-manager actions need `CanStart`/`CanOpen`;
  - every outcome is presented by `ShellOutcome` (`Main.ReportShell` and the reader alike): an unsupported result is
    "Not available here." in a neutral colour, not a failure.
- **Injected facts are required on Windows.** `WorldExplorer.Options` no longer defaults to Windows' discovery and
  reparse reader (Core has no interop). On Windows its constructor refuses a null `ReadReparseTag`, and null
  `Locations` with a null `LocationProvider`, rather than fall silently to POSIX behaviour; pass `PlatformServices`'
  members, or `_ => null` to ask for POSIX classification deliberately.

## 4. What a Linux or macOS contributor writes, in order

Each step is usable on its own and keeps Windows unchanged. Put Linux adapters in a new
`src/FileScape.Platform.Linux` project (`[assembly: SupportedOSPlatform("linux")]`), add a `linuxAdapter` factory
parameter to `PlatformChoice.Create` (called only for `PlatformHost.Linux`), and pass it from `AppPlatform.Compose`.
Extend `PlatformChoiceTests` with the Linux branch and keep the "adapter not loaded elsewhere" check.

1. **Build and launch.** Add a Linux export preset and templates (section 5) and launch the app with the portable
   services. Everything OS-specific then reports unsupported; the hub shows `/`. This is the first real Linux evidence.
2. **`ILocationProvider`** — mount discovery (`/proc/self/mountinfo`), per-root case sensitivity. Tests: a parsed
   mountinfo sample; pseudo filesystems excluded.
3. **`IStandardFolders`** — XDG user dirs, picture libraries. Then a POSIX rule for `Locations.IsBroad` (home is broad).
4. **`IShellActions`** — open (`xdg-open`), reveal (FileManager1 D-Bus, fallback to the parent), start (detached
   `Process.Start`); honest `ShellCapabilities` (`RevealSelectsItem` false on the fallback; `FileManagerName` from the
   desktop, e.g. "Files"). A POSIX `LaunchRisk` first. Probe with a recording log as the Windows journeys do.
5. **Developer tools** — `FindTerminal`-style discovery and a POSIX branch in `TerminalLaunch.For` / `EditorLaunch`
   (today `PlatformServices` names `FindWindowsTerminal`; generalise it then, keeping the Windows result identical).
6. **`IThumbnailProvider`** — the freedesktop cache, read-only, never writing thumbnails.
7. **`IImageClipboard`** — `wl-copy` / `xclip` with the PNG on stdin; unsupported when neither exists.
8. **Errors and cloud mounts** — errno mapping in `WorldExplorer.ClassifyFailure`; FUSE/cloud mounts treated as broad.

macOS follows the same order (`/Volumes`, `~/…`, `open`/`open -R`, QuickLook, NSPasteboard, the dataless check) and
needs a macOS host for every step.

## 5. Build, export and tooling prerequisites

- **SDK:** .NET 10. Core, the Windows adapter and the tests build and test on Linux with plain `dotnet`
  (`tools/fs.sh test-wsl`). `Directory.Build.props` keeps Windows and Linux `obj`/`bin` apart.
- **Godot:** 4.7.2 .NET (mono) for Linux, and its **Linux export templates**. `app/export_presets.cfg` has one preset,
  "Windows Desktop" (x86_64, embedded PCK, console wrapper). A port adds a "Linux" preset (x86_64, embedded PCK) and
  excludes the Windows adapter from it only if it becomes a separate plugin. Today it is an ordinary reference and
  ships in the Linux export; nothing in the app's code paths loads it on Linux (section 1; not yet observed on Linux).
- **`tools/fs.sh`** drives the Windows toolchain from WSL: `cmd.exe` for environment lookups, Windows `dotnet.exe`,
  the Godot `*_win64*.exe` editor, `powershell.exe Get-Process` for running builds, `tar.exe`, and `FileScape.exe`
  size and hash checks in the export verification. Only `test-wsl`, `test-wsl-area` and `test-wsl-perf` use Linux
  `dotnet`. A Linux port needs native `build`, `run`, `export`/`stage` paths (a Linux Godot, an `ELF` check instead of
  `FileScape.exe`, `pgrep` instead of `Get-Process`).
- **`tools/verify.sh`** resolves `%LOCALAPPDATA%`, `%TEMP%`, `%APPDATA%` through `cmd.exe`, passes Windows paths
  (`wslpath -w`) to every journey, and runs `tools/os-*.ps1` (Windows UI and OS probes). The journeys themselves are
  in-app automation (`--automate=…`) and are portable in principle; the OS-input probes would need X11 tools
  (`xdotool`) and do not exist for Wayland.
- **Fixtures:** `FileScape.Fixtures` builds Windows edge cases (`icacls`, `mklink`, `CreateHardLinkW`, sparse files);
  the WSL fixture script (`tools/make-wsl-fixture.sh`) builds the Linux ones. Both are guarded per OS.
- **Tests:** `WindowsFact`/`WindowsTheory`, `PosixFact`, `WslFixtureFact` mark host-specific tests; Windows-only tests
  that call the adapter carry `[SupportedOSPlatform("windows")]` for the analyzer.

## 6. What the WSL tests do and do not prove

They prove: Core, the Windows adapter and the tests compile on Linux; Core passes its suite on Linux with Linux .NET
semantics (case-sensitive ext4, POSIX symbolic links, errno-based exceptions); the portable services' contract (every
capability reports unsupported, nothing throws, capabilities agree with results, record and mock modes); `PlatformChoice`
with a factory shaped as `AppPlatform`'s does not load the Windows adapter on Linux; the behaviour baseline
(`FILESCAPE_BASELINE_OUT`) is unchanged.

They do not prove: that the app's own composition keeps the adapter unloaded (the app is not loaded by the tests; the
source scan shows only `AppPlatform.cs` names it, section 1); that the Godot app starts, renders, takes input, plays audio or shows
dialogs on Linux (it has never been launched there); anything about X11, Wayland, D-Bus, file managers or desktop
integration (WSL has no Linux desktop session in these runs); any adapter that does not exist yet. WSL's `/mnt/c` is a 9P/drvfs view of NTFS with
its own semantics and is not a model of a Linux disk. Nothing here says anything about macOS.

## 7. Validation steps

For any change at the boundary (Windows included):

1. `tools/fs.sh test-wsl-area platform` and `tools/fs.sh test-area platform` (boundary and composition tests).
2. `FILESCAPE_BASELINE_OUT=after.txt tools/fs.sh test-wsl-area baseline`, then `cmp` with a baseline captured before.
3. `tools/fs.sh build`, `tools/fs.sh test`, `tools/fs.sh test-wsl`; for Windows WSL access set `FILESCAPE_WSL_FIXTURE`
   (from `tools/make-wsl-fixture.sh`) and add it to `WSLENV`, so the WSL-fixture tests run instead of skipping.
4. The journeys most exposed to the platform services, with `--test-shell=record`:
   `tools/fs.sh check journeys planets-landmarks project-ui1.0 planets-gallery planets-gallery-fixture planets-actions
   planets-selection-actions places-connected planets-route-hub planets-fixture` (set `FS_LAUNCH_LOCK` on a shared
   desktop). The recorded shell log (`start wt.exe -d …`, `reveal …`) must be byte-identical.
   Windows may empty old fixtures under `%TEMP%` (2026-11-29: the walk, places and gallery fixtures had lost every
   file, which failed project-ui1.0, planets-gallery-fixture and places-connected): if a journey finds an empty
   fixture, recreate it (`FileScape.Fixtures.dll create-walk|create-places|create-gallery`) before suspecting the code.
5. `python3 -I tools/doc-coverage.py --list`.

For a new OS adapter, add: its own contract tests on that OS; the "adapter not loaded elsewhere" check for the other
hosts; a launch of the exported app on that OS with the journeys above; and the matrix row updated here with evidence.

## 8. Where to begin

Read section 1 and `src/FileScape.Core/Platform/PlatformServices.cs`, then `PlatformChoice.cs` and
`PortableServices.cs`: they are short and they are the whole contract. Run `tools/fs.sh test-wsl-area platform`. Then
take step 1 of section 4 (a Linux export that launches with the portable services) — it costs little, touches no
product code, and turns every "unknown" in the Linux column into evidence. Step 2 (`ILocationProvider` from
mountinfo) is the first adapter: small, testable without a GUI, and it makes the hub useful.

## 9. Phase 2 (done 2026-11-29, after Milestone A merged)

The edits phase 1 left (Main.cs, Main.Screenshot.cs and Capture were Milestone A's) are made, each its own commit on
main (review range `aa06037..546e297`):

1. `4075953`: `Main._Ready` composes `AppPlatform.Services` once (after `ConsoleLaunch.Detect()` and the command line,
   before the experiment's early return); reading it earlier throws. `StartScan` takes `NewShell(liveData)`;
   `SetupScreenshots` keeps its wider record rule and gives the recorder the OS shell's capabilities.
   `PhaseOneAliases.cs`, its CA1416 suppressions and the phase-1 adapter-list entries are gone.
2. `6efca74`: `WindowsImageClipboard` moved unchanged into the adapter; `PlatformServices.ImageClipboard`.
3. `2fad656`: `ConsoleLaunch`'s Win32 calls moved into `WindowsConsole` (adapter) returning `ConsoleState` (Core);
   `ConsoleLaunch` keeps the decisions and log lines, so Main's calls are unchanged.
4. `546e297`: the UI consumes the capabilities (section 3, "Capabilities are reported and consumed").

The MMCSS item left `app/Scripts` with the synth (Milestone B): it is in the vendored synth adapter.
Evidence (Windows): Core tests and `PlatformBoundaryTests` pass; journeys planets-selection-actions 45/0, -actions 28/0,
-landmarks 75/0, -screenshot 164/0, -gallery 64/0, -discover-wsl-root 6/0; `os-shutdown-probe.ps1` with FileScape.exe
and FileScape.console.exe typed at an interactive cmd: the terminal is free after the close in both, and the log shows
the console was let go (`evidence\2026-11-29-compound\C\`).
