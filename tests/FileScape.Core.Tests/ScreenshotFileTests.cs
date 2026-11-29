using System.Globalization;
using FileScape.Core.Capture;

namespace FileScape.Core.Tests;

/// <summary>
/// SHOT-06, SHOT-08 (AD-101): screenshot names, the destination policy and the writer. Names are unique and sortable;
/// the default is &lt;Pictures&gt;\FileScape\Screenshots and falls back (disclosed) only when Pictures is unavailable; an
/// explicitly chosen folder that fails is reported, never redirected; a save never overwrites and never leaves a
/// truncated PNG under its final name.
/// </summary>
public class ScreenshotFileTests
{
    private static readonly DateTime When = new(2026, 11, 29, 14, 3, 7, 123, DateTimeKind.Local);

    // ------------------------------------------------------------------ naming

    [Fact]
    public void Names_carry_the_time_to_the_millisecond_and_a_numbered_suffix_after_the_first_attempt()
    {
        ScreenshotNaming.FileName(When, 1).Should().Be("FileScape 2026-11-29 14-03-07.123.png");
        ScreenshotNaming.FileName(When, 2).Should().Be("FileScape 2026-11-29 14-03-07.123 (2).png");
        ScreenshotNaming.FileName(When, 17).Should().Be("FileScape 2026-11-29 14-03-07.123 (17).png");
        var act = () => ScreenshotNaming.FileName(When, 0);
        act.Should().Throw<ArgumentOutOfRangeException>();

        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            ScreenshotNaming.FileName(When, 1).Should().Be("FileScape 2026-11-29 14-03-07.123.png", "the name does not depend on the culture");
        }
        finally
        {
            CultureInfo.CurrentCulture = old;
        }

        ScreenshotNaming.FileName(When, 1).IndexOfAny(Path.GetInvalidFileNameChars()).Should().Be(-1);
        foreach (var bad in new[] { ':', '<', '>', '"', '/', '\\', '|', '?', '*' }) ScreenshotNaming.FileName(When, 3).Should().NotContain(bad.ToString(), "valid on Windows too");
    }

    [Fact]
    public void Partial_files_have_a_recognisable_name_and_only_those_are_ours()
    {
        var id = Guid.NewGuid();
        var name = ScreenshotNaming.PartialName(id);
        name.Should().Be(".filescape-" + id.ToString("N") + ".partial");
        ScreenshotNaming.IsOwnPartial(name).Should().BeTrue();
        ScreenshotNaming.IsOwnPartial(ScreenshotNaming.PartialName(Guid.NewGuid())).Should().BeTrue();
        foreach (var other in new[] { "photo.partial", ".filescape-.partial", ".filescape-abc.partial", ".filescape-" + id.ToString("N") + ".partial.png", "FileScape 2026-11-29 14-03-07.123.png", ".FILESCAPE-" + id.ToString("N") + ".partial", ".filescape-" + id.ToString("N")[..31] + "g.partial" })
        {
            ScreenshotNaming.IsOwnPartial(other).Should().BeFalse(other);
        }
    }

    // ------------------------------------------------------------------ destination

    private static Func<string?> Gives(string? value) => () => value;

    [Fact]
    public void The_default_is_FileScape_Screenshots_inside_the_OS_Pictures_folder()
    {
        var d = ScreenshotDestination.Resolve(null, Gives(@"C:\Users\Dana\OneDrive\Bilder"), Gives(@"C:\Users\Dana\AppData\Local"));
        d.Source.Should().Be(DestinationSource.Default);
        d.Folder.Should().Be(Path.Combine(@"C:\Users\Dana\OneDrive\Bilder", "FileScape", "Screenshots"), "a redirected Pictures folder is honoured as the OS reports it");
        d.Note.Should().BeNull();
        d.Describe().Should().Be(d.Folder + " (default)");

        ScreenshotDestination.Resolve("   ", Gives("/home/dana/Pictures"), Gives(null)).Source.Should().Be(DestinationSource.Default, "blank is no choice");
        ScreenshotDestination.Resolve("", Gives(@"\\nas\home\Pictures"), Gives(null)).Folder.Should().Be(Path.Combine(@"\\nas\home\Pictures", "FileScape", "Screenshots"), "a Pictures folder on a share");
    }

    [Fact]
    public void A_chosen_folder_wins_and_is_kept_exactly_including_Unicode_and_UNC()
    {
        foreach (var chosen in new[] { @"D:\Bilder\Ünïcødé 写真", @"\\nas\shots\FileScape", "/mnt/d/shots" })
        {
            var d = ScreenshotDestination.Resolve(chosen, Gives(@"C:\Users\Dana\Pictures"), Gives(@"C:\Users\Dana\AppData\Local"));
            d.Source.Should().Be(DestinationSource.Configured);
            d.Folder.Should().Be(chosen);
            d.Describe().Should().Be(chosen + " (your choice)");
        }

        ScreenshotDestination.Resolve("  D:\\Shots  ", Gives(null), Gives(null)).Folder.Should().Be("D:\\Shots", "trimmed");
        ScreenshotDestination.Resolve(@"D:\Shots", Gives(null), Gives(null), automationOut: @"C:\out").Folder.Should().Be(@"D:\Shots", "a probe's chosen folder is still the choice");
    }

    [Fact]
    public void A_folder_from_the_chooser_is_kept_in_the_platforms_own_form()
    {
        // Godot's chooser answers with forward slashes on Windows (os-planets-probe -Screenshot J, 2026-11-29: Settings then
        // showed "C:/Users/…" and the saved preference mixed separators with every file name joined to it).
        ScreenshotDestination.ChosenFolder("C:/Users/Dana/Ausgewählt ñ 選択", '\\').Should().Be(@"C:\Users\Dana\Ausgewählt ñ 選択");
        ScreenshotDestination.ChosenFolder("C:/Users/Dana/Shots/", '\\').Should().Be(@"C:\Users\Dana\Shots", "no trailing separator");
        ScreenshotDestination.ChosenFolder("C:/", '\\').Should().Be(@"C:\", "a drive's root keeps its separator");
        ScreenshotDestination.ChosenFolder("//nas/shots/FileScape", '\\').Should().Be(@"\\nas\shots\FileScape", "a share keeps its two leading separators");
        ScreenshotDestination.ChosenFolder(@"  D:\Shots\\Week  ", '\\').Should().Be(@"D:\Shots\Week", "trimmed, doubled separators made one");
        ScreenshotDestination.ChosenFolder("/mnt/d/shots/", '/').Should().Be("/mnt/d/shots", "a Linux path stays one");
        ScreenshotDestination.ChosenFolder("/", '/').Should().Be("/", "the root stays the root");
    }

    [Fact]
    public void Without_Pictures_it_falls_back_to_local_app_data_and_says_so()
    {
        foreach (var missing in new[] { null, "", "  " })
        {
            var d = ScreenshotDestination.Resolve(null, Gives(missing), Gives(@"C:\Users\Dana\AppData\Local"));
            d.Source.Should().Be(DestinationSource.Fallback);
            d.Folder.Should().Be(Path.Combine(@"C:\Users\Dana\AppData\Local", "FileScape", "Screenshots"));
            d.Note.Should().Contain("Pictures");
            d.Describe().Should().StartWith(d.Folder).And.Contain("Pictures unavailable");
        }

        var none = ScreenshotDestination.Resolve(null, Gives(null), Gives(""));
        none.Source.Should().Be(DestinationSource.Fallback);
        none.Folder.Should().BeEmpty("nowhere to save: reported at the capture, the clipboard still works");
        none.Describe().Should().Contain("no folder");
        none.SettingsLine().Should().StartWith("Screenshots can't be saved: ").And.NotContain("Saved in", "there is no folder to be saved in");
        ScreenshotDestination.Resolve(null, Gives(@"C:\P"), Gives(null)).SettingsLine().Should().Be("Saved in " + Path.Combine(@"C:\P", "FileScape", "Screenshots") + " (default)");
        var (_, error) = ScreenshotDestination.Prepare(none, Gives(null));
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void A_test_run_defaults_inside_its_output_folder_never_Pictures()
    {
        var d = ScreenshotDestination.Resolve(null, Gives(@"C:\Users\Dana\Pictures"), Gives(@"C:\Users\Dana\AppData\Local"), automationOut: @"C:\evidence\run");
        d.Folder.Should().Be(Path.Combine(@"C:\evidence\run", "screenshots"));
        d.ForTestRun.Should().BeTrue();
        d.Describe().Should().Contain("test run");
    }

    [Fact]
    public void Prepare_creates_the_default_lazily_and_falls_back_when_it_cannot()
    {
        using var t = new ScreenshotTempFolder();
        var pictures = t.Sub("Pictures Ünï");
        var local = t.Sub("Local");
        var d = ScreenshotDestination.Resolve(null, Gives(pictures), Gives(local));
        Directory.Exists(d.Folder).Should().BeFalse("Resolve never creates anything");
        var (ready, error) = ScreenshotDestination.Prepare(d, Gives(local));
        error.Should().BeNull();
        ready.Should().Be(d);
        Directory.Exists(d.Folder).Should().BeTrue();

        // Pictures is there but its FileScape folder cannot be made (a file is in the way).
        var blocked = t.Sub("Blocked Pictures");
        Directory.CreateDirectory(blocked);
        File.WriteAllText(Path.Combine(blocked, "FileScape"), "not a folder");
        var (fell, fellError) = ScreenshotDestination.Prepare(ScreenshotDestination.Resolve(null, Gives(blocked), Gives(local)), Gives(local));
        fellError.Should().BeNull();
        fell.Source.Should().Be(DestinationSource.Fallback);
        fell.Folder.Should().Be(Path.Combine(local, "FileScape", "Screenshots"));
        fell.Note.Should().Contain("Pictures");
        Directory.Exists(fell.Folder).Should().BeTrue();
    }

    [Fact]
    public void A_chosen_folder_that_fails_is_an_error_and_is_never_redirected()
    {
        using var t = new ScreenshotTempFolder();
        var file = t.Sub("a file");
        File.WriteAllText(file, "x");
        var local = t.Sub("Local");
        var chosen = ScreenshotDestination.Resolve(file, Gives(t.Sub("Pictures")), Gives(local));
        var (d, error) = ScreenshotDestination.Prepare(chosen, Gives(local));
        error.Should().Contain(file).And.Contain("not a folder");
        d.Should().Be(chosen, "an explicit choice is never silently replaced");
        Directory.Exists(local).Should().BeFalse("nothing was written elsewhere");

        var testRun = ScreenshotDestination.Resolve(null, Gives(t.Sub("Pictures")), Gives(local), automationOut: file);
        ScreenshotDestination.Prepare(testRun, Gives(local)).Error.Should().NotBeNull("a test run's folder does not fall back into the person's folders either");
        Directory.Exists(local).Should().BeFalse();
    }

    [Fact]
    public void Relative_chosen_paths_are_refused_rather_than_resolved_against_the_working_folder()
    {
        var (_, error) = ScreenshotDestination.Prepare(ScreenshotDestination.Resolve("shots", Gives(null), Gives(null)), Gives(null));
        error.Should().Contain("shots").And.Contain("full folder path");
        Directory.Exists(Path.Combine(Environment.CurrentDirectory, "shots")).Should().BeFalse();
    }

    /// <summary>The real OS Pictures folder resolves (redirection included) without anything being created or listed.</summary>
    [WindowsFact]
    public void The_OS_Pictures_folder_resolves_on_Windows_without_creating_anything()
    {
        var pictures = ScreenshotDestination.OsPictures();
        pictures.Should().NotBeNullOrWhiteSpace();
        Path.IsPathFullyQualified(pictures!).Should().BeTrue();
        var d = ScreenshotDestination.Resolve(null, ScreenshotDestination.OsPictures, ScreenshotDestination.OsLocalAppData);
        d.Source.Should().Be(DestinationSource.Default);
        d.Folder.Should().EndWith(@"\FileScape\Screenshots").And.StartWith(pictures);
        ScreenshotDestination.OsLocalAppData().Should().NotBeNullOrWhiteSpace();
    }

    // ------------------------------------------------------------------ writer

    private static readonly byte[] SomePng = [137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3];

    [Fact]
    public void Saves_into_a_Unicode_folder_under_the_timestamped_name_and_leaves_no_partial()
    {
        using var t = new ScreenshotTempFolder();
        var folder = t.Sub("Bilder Ünïcødé 写真", "FileScape");
        var r = ScreenshotWriter.Save(folder, SomePng, When);
        r.Error.Should().BeNull();
        r.Path.Should().Be(Path.Combine(folder, "FileScape 2026-11-29 14-03-07.123.png"));
        File.ReadAllBytes(r.Path!).Should().Equal(SomePng);
        Directory.GetFiles(folder).Should().ContainSingle();
    }

    [Fact]
    public void Collisions_take_the_next_suffix_and_never_overwrite()
    {
        using var t = new ScreenshotTempFolder();
        var existing = Path.Combine(t.Root, ScreenshotNaming.FileName(When, 1));
        File.WriteAllText(existing, "someone else's");
        File.WriteAllText(Path.Combine(t.Root, ScreenshotNaming.FileName(When, 2)), "another");
        var r = ScreenshotWriter.Save(t.Root, SomePng, When);
        r.Path.Should().Be(Path.Combine(t.Root, "FileScape 2026-11-29 14-03-07.123 (3).png"));
        File.ReadAllText(existing).Should().Be("someone else's");
    }

    [Fact]
    public void Fifty_rapid_saves_in_the_same_millisecond_from_several_threads_are_fifty_distinct_files()
    {
        using var t = new ScreenshotTempFolder();
        var results = new SaveResult[50];
        Parallel.For(0, 50, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => results[i] = ScreenshotWriter.Save(t.Root, [(byte)i, 1, 2, 3], When));
        results.Should().OnlyContain(r => r.Error == null && r.Path != null);
        results.Select(r => r.Path).Distinct().Should().HaveCount(50);
        for (var i = 0; i < 50; i++) File.ReadAllBytes(results[i].Path!)[0].Should().Be((byte)i, "each file holds its own picture");
        Directory.GetFiles(t.Root).Should().HaveCount(50, "no partials left");
    }

    [Fact]
    public void A_folder_that_is_a_file_gives_readable_error_text()
    {
        using var t = new ScreenshotTempFolder();
        var file = t.Sub("Shots");
        File.WriteAllText(file, "x");
        var r = ScreenshotWriter.Save(file, SomePng, When);
        r.Path.Should().BeNull();
        r.Error.Should().Be($"{file} is a file, not a folder");
    }

    [Fact]
    public void Only_our_own_stale_partials_are_cleaned_up()
    {
        using var t = new ScreenshotTempFolder();
        var stale = Path.Combine(t.Root, ScreenshotNaming.PartialName(Guid.NewGuid()));
        var fresh = Path.Combine(t.Root, ScreenshotNaming.PartialName(Guid.NewGuid()));
        var foreign = Path.Combine(t.Root, "holiday.partial");
        var foreignDot = Path.Combine(t.Root, ".filescape-notes.partial");
        foreach (var f in new[] { stale, fresh, foreign, foreignDot }) File.WriteAllText(f, "x");
        var old = DateTime.UtcNow - ScreenshotWriter.StalePartialAge - TimeSpan.FromMinutes(1);
        foreach (var f in new[] { stale, foreign, foreignDot }) File.SetLastWriteTimeUtc(f, old);

        ScreenshotWriter.Save(t.Root, SomePng, When).Error.Should().BeNull();
        File.Exists(stale).Should().BeFalse("an interrupted save of ours, older than the stale age");
        File.Exists(fresh).Should().BeTrue("may be another FileScape's save in progress");
        File.Exists(foreign).Should().BeTrue("not ours");
        File.Exists(foreignDot).Should().BeTrue("not our pattern");
    }

    [Fact]
    public void Staleness_is_judged_by_the_folders_clock_not_this_pcs()
    {
        // A share whose server clock is 30 minutes behind this PC: another FileScape's partial, written there a minute ago by
        // the server's clock, is 31 minutes old by ours. It must survive; one 11 minutes older than the folder's now must not.
        using var t = new ScreenshotTempFolder();
        var folderNow = DateTime.UtcNow - TimeSpan.FromMinutes(30);
        var inProgress = Path.Combine(t.Root, ScreenshotNaming.PartialName(Guid.NewGuid()));
        var abandoned = Path.Combine(t.Root, ScreenshotNaming.PartialName(Guid.NewGuid()));
        var mine = Path.Combine(t.Root, ScreenshotNaming.PartialName(Guid.NewGuid()));
        foreach (var f in new[] { inProgress, abandoned, mine }) File.WriteAllText(f, "x");
        File.SetLastWriteTimeUtc(inProgress, folderNow - TimeSpan.FromMinutes(1));
        File.SetLastWriteTimeUtc(abandoned, folderNow - ScreenshotWriter.StalePartialAge - TimeSpan.FromMinutes(1));
        File.SetLastWriteTimeUtc(mine, folderNow - TimeSpan.FromHours(1));

        ScreenshotWriter.DeleteStalePartials(t.Root, folderNow, keep: mine);
        File.Exists(inProgress).Should().BeTrue("fresh by the folder's clock, though stale by this PC's");
        File.Exists(abandoned).Should().BeFalse("stale by the folder's clock");
        File.Exists(mine).Should().BeTrue("the save in progress is never its own cleanup's victim");
    }

    [Fact]
    public void Errors_read_as_plain_sentences()
    {
        ScreenshotErrors.Describe(new UnauthorizedAccessException("denied"), @"D:\Shots").Should().Be(@"can't write to D:\Shots (no permission)");
        ScreenshotErrors.Describe(new DirectoryNotFoundException("x"), @"Z:\Shots").Should().Be(@"Z:\Shots isn't available");
        ScreenshotErrors.Describe(new DriveNotFoundException("x"), @"Z:\Shots").Should().Be(@"Z:\Shots isn't available");
        ScreenshotErrors.Describe(new IOException("There is not enough space on the disk.", unchecked((int)0x80070070)), @"D:\Shots").Should().Be(@"the disk is full (D:\Shots)");
        ScreenshotErrors.Describe(new PathTooLongException(), @"D:\Shots").Should().Be(@"the path is too long (D:\Shots)");
        ScreenshotErrors.Describe(new ArgumentException("bad"), "D:\\a\0b").Should().Contain("isn't a valid folder path");
        ScreenshotErrors.Describe(new IOException("The network name cannot be found."), @"\\nas\x").Should().Be(@"can't write to \\nas\x (The network name cannot be found.)");
        ScreenshotErrors.Describe(new InvalidOperationException("odd")).Should().Be("odd");
    }
}
