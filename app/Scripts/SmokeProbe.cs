namespace FileScape.App;

/// <summary>
/// The delivery smoke check (--automate=smoke, run by tools/fs.sh export before promoting a build): the app starts on
/// synthetic data, composes a place, walks a few frames, and quits with 0. It proves the exported files run, and that a release export's own assemblies
/// are optimised (<see cref="UnoptimisedAssemblies"/>).
/// </summary>
public partial class SmokeProbe : ProbeBase
{
    public SmokeProbe(Main main, string outDir) : base(main, outDir, "smoke")
    {
    }

    /// <summary>
    /// How long the app may take to compose its first place, seconds: generous, so a slow first start of a fresh export
    /// is not mistaken for a broken build (the exact figure's rationale is not recorded).
    /// </summary>
    private const double FirstPlaceTimeoutSeconds = 30;

    /// <summary>How long the walk forward is held, seconds: enough for several physics frames of movement.</summary>
    private const double WalkSeconds = 0.5;

    protected override async Task RunProbe()
    {
        await Until(() => App.Place != null && !App.InTransition, FirstPlaceTimeoutSeconds);
        Check(App.Place != null && App.Place.Gates.Count > 0, "a place is composed on the sample data");
        await Hold(WalkSeconds, Godot.Key.Up);
        Check(App.Locomotion == Locomotion.Walking && App.Walker.Grounded, "the walker moves and stays grounded");
        if (!Godot.OS.IsDebugBuild())
        {
            var slow = UnoptimisedAssemblies();
            Check(slow.Count == 0, $"every FileScape assembly in a release export is optimised (not: {string.Join(", ", slow)})");
        }

        if (Failures == 0) Log($"smoke ok build={BuildInfo.Identifier}");
    }

    /// <summary>
    /// FileScape's loaded assemblies (Core, the app, the platform adapter, the synth and its bank) that tell the JIT not to
    /// optimise them. Godot exports build referenced projects as "ExportRelease", which the SDK does not optimise by itself:
    /// the Directory.Build.props files do, and every export before 2026-12-04 ran Core and the synth unoptimised.
    /// </summary>
    private static List<string> UnoptimisedAssemblies() =>
        AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name?.StartsWith("FileScape", StringComparison.Ordinal) == true)
            .Where(a => a.GetCustomAttributes(typeof(System.Diagnostics.DebuggableAttribute), false)
                .OfType<System.Diagnostics.DebuggableAttribute>().Any(d => d.IsJITOptimizerDisabled))
            .Select(a => a.GetName().Name!)
            .Order(StringComparer.Ordinal)
            .ToList();
}
