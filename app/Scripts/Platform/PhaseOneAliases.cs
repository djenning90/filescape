// Milestone C phase 1 (2026-11-29): Main.cs and Main.Screenshot.cs belong to Milestone A while this phase runs, so they
// still construct WindowsShellActions by its short name, which now lives in FileScape.Platform.Windows. This file keeps
// them compiling unchanged: an alias for that one type (nothing else of the Windows adapter is imported), and the two
// known CA1416 findings at those constructions. They are real: both build the Windows shell on any OS (it then reports
// "requires Windows" off Windows). Phase 2 replaces them with PlatformServices.NewShell (docs/porting.md, "Phase 2 edits").
// TODO(phase 2): delete this file when Main.StartScan and Main.SetupScreenshots take their shells from PlatformServices.
global using WindowsShellActions = FileScape.Platform.Windows.WindowsShellActions;

[assembly: System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Scope = "member",
    Target = "~M:FileScape.App.Main.StartScan(FileScape.Core.Scanning.IScanSource)",
    Justification = "Milestone C phase 1: Main.cs is Milestone A's; the shell choice moves to PlatformServices in phase 2.")]
[assembly: System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Scope = "member",
    Target = "~M:FileScape.App.Main.SetupScreenshots(FileScape.App.CommandLine)",
    Justification = "Milestone C phase 1: Main.Screenshot.cs is Milestone A's; the shell choice moves to PlatformServices in phase 2.")]
