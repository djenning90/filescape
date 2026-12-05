using FileScape.Core.Planets;
using Godot;

namespace FileScape.App;

/// <summary>
/// <c>--automate=planets-living-sky --root=sample [--part=all|NAME[,NAME…]]</c> (AD-107, LSKY-1..23): the living surface sky
/// in the running game. This file owns the dispatch and slice F's own part; each build slice adds its parts in its own file
/// (<c>PlanetsProbe.LivingSkyMotion.cs</c> for slice M, <c>.LivingSkyField.cs</c> for U, <c>.LivingSkyPick.cs</c> for N, <c>.LivingSkyIntegration.cs</c> for I), so the
/// slices never edit the same probe file. <c>all</c> (the default) runs <c>clock</c> and every part a slice lists in its
/// <c>LivingSky…Parts</c>; parts a slice handles but does not list (a recording clip) run only when named.
/// <para>
/// <c>clock</c> (slice F; design 2.2): the surface's time holds while the overview is open and resumes exactly, and the frozen
/// surface is never what the screen shows: in every frame with the overview open (its flash and pull-back included) the world
/// you stand on is at most <see cref="SkyClockHiddenPixels"/> across from the camera, and from the first frame after the
/// overview closes the surface's time advances again with the overview's step (no catching up, no fast-forward).
/// </para>
/// <para>
/// What a change must preserve: each part starts and ends on the Starter Sky's surface with Settings closed, so the parts run
/// in any combination; minutes pass by <c>AdvanceCelestial</c> ([direct]) and labelled so; frames are judged per frame by the
/// tracker in <see cref="TrackLivingSkyFrame"/>, which costs nothing while no trace is wanted.
/// </para>
/// </summary>
public partial class PlanetsProbe
{
    /// <summary>The world you stand on, drawn no larger than this radius (viewport pixels), is not what the screen shows (a speck at most).</summary>
    private const float SkyClockHiddenPixels = 1f;

    /// <summary>Two time steps of the same frame are the same step within this, seconds (doubles summed from different bases).</summary>
    private const double SkyClockStepTolerance = 1e-9;

    /// <summary>A stay in the overview that the surface must not see, minutes ([direct], overview time only).</summary>
    private const double SkyClockOverviewStayMinutes = 10;

    /// <summary>One frame of the clock trace: the frame, whether the overview is open, both times, the eased rate, and how large the world you stand on is drawn (radius, px) and how far the camera is from its centre (m).</summary>
    private readonly record struct SkyClockSample(ulong Frame, bool Open, double Surface, double Overview, double Rate, float WorldPixels, float CameraMetres);

    /// <summary>The clock trace while <c>clock</c> runs; null otherwise (the tracker does nothing).</summary>
    private List<SkyClockSample>? _skyClockTrace;

    /// <summary>The parts this file runs itself.</summary>
    private static readonly string[] LivingSkyFoundationParts = ["clock"];

    private async Task LivingSkyRun()
    {
        var part = Arg("part") ?? "all";
        await Until(() => App.Tree is { Count: > 1 } && App.Experience == Experience.Planets && P.Composition != null, 30);
        await WaitSettled();
        await WaitOwnListing("the Starter Sky", "the living sky checks");
        P.PauseMeteors(true);
        await Until(() => P.CameraSettled, 8);
        await Seconds(1.0);
        var c = P.CelestialTime;
        string[] all = [.. LivingSkyFoundationParts, .. LivingSkyMotionParts, .. LivingSkyFieldParts, .. LivingSkyPickParts, .. LivingSkyIntegrationParts];
        Log(F($"living sky: {CelestialMotionSettings.Key(c.Setting)}, overview t {c.Seconds:0.00} s, surface t {c.SurfaceSeconds:0.00} s, rate {c.Rate:0.00}; parts {part} (all: {string.Join(",", all)})"));
        foreach (var p in part == "all" ? all : part.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            Log($"-- part {p}");
            if (p == "clock") await LivingSkyClock();
            else if (await LivingSkyMotionPart(p) || await LivingSkyFieldPart(p) || await LivingSkyPickPart(p) || await LivingSkyIntegrationPart(p)) { }
            else Check(false, $"--part={p} is a part of planets-living-sky (parts: {string.Join(", ", all)}, or a slice's clip)");
        }
    }

    /// <summary>Called every frame by <see cref="_Process"/>: one sample while the clock trace runs.</summary>
    private void TrackLivingSkyFrame()
    {
        TrackTransitionFrame(); // slice I's transition part (PlanetsProbe.LivingSkyIntegration.cs)
        if (_skyClockTrace == null || !P.Active) return;
        var cam = P.Camera;
        var radius = P.Composition?.Shape.Radius ?? 0f;
        var metres = cam.GlobalPosition.DistanceTo(P.GroundTransform.Origin);
        var pixelsPerRadian = App.GetViewport().GetVisibleRect().Size.Y / (2f * MathF.Tan(Mathf.DegToRad(cam.Fov) / 2f));
        var pixels = metres > radius ? MathF.Asin(radius / metres) * pixelsPerRadian : float.PositiveInfinity;
        var t = P.CelestialTime;
        _skyClockTrace.Add(new SkyClockSample(Engine.GetProcessFrames(), P.UniverseOpen, P.SurfaceNow, P.CelestialNow, t.Rate, pixels, metres));
    }

    /// <summary>Slice F's check of design 2.2 (the flash and pull-back, the stay, the return): see the class summary.</summary>
    private async Task LivingSkyClock()
    {
        await Until(() => P.CelestialTime.Rate >= 0.999, 4);
        if (!Check(P.CelestialTime.Rate >= 0.999 && !P.CelestialTime.Held, F($"clock: the motion runs (rate {P.CelestialTime.Rate:0.00}, held {P.CelestialTime.Held}) so a held surface time can be told from a stopped one")))
            return;
        _skyClockTrace = [];
        await Seconds(0.5);
        await Shot("living-sky-clock-before-overview");
        await Key(Godot.Key.T);
        await Until(() => P.UniverseOpen, 4);
        await Shot("living-sky-clock-overview-flash");
        await Seconds(2.5);
        await Shot("living-sky-clock-overview-pulled-back");
        var held = P.SurfaceNow;
        var overviewBefore = P.CelestialNow;
        P.AdvanceCelestial(TimeSpan.FromMinutes(SkyClockOverviewStayMinutes), surface: false); // [direct] a long stay in the overview
        await Frames(2);
        Check(P.SurfaceNow == held && P.CelestialNow - overviewBefore >= SkyClockOverviewStayMinutes * 60,
            F($"clock: a {SkyClockOverviewStayMinutes:0}-minute stay in the overview ([direct]) moves the overview's time by {P.CelestialNow - overviewBefore:0.0} s and the surface's by {P.SurfaceNow - held:0.000} s"));
        await Seconds(0.5);
        await Key(Godot.Key.Escape);
        await Until(() => !P.UniverseOpen, 12);
        await Shot("living-sky-clock-return-glide");
        await Seconds(2.0);
        await Shot("living-sky-clock-back-on-the-surface");
        var trace = _skyClockTrace;
        _skyClockTrace = null;
        JudgeSkyClock(trace);
    }

    /// <summary>The per-frame verdicts of <see cref="LivingSkyClock"/> over its trace.</summary>
    private void JudgeSkyClock(List<SkyClockSample> trace)
    {
        var open = trace.FindIndex(s => s.Open);
        var close = open < 0 ? -1 : trace.FindIndex(open, s => !s.Open);
        if (!Check(open > 1 && close > open && close < trace.Count - 2, F($"clock: the trace has surface frames, overview frames and surface frames again ({trace.Count} frames, opened at {open}, closed at {close})"))) return;
        var lastSurface = trace[open - 1];
        // Before the overview: both times take the same step each frame (they are one clock while the surface has always been shown).
        var before = Enumerable.Range(1, open - 1).Max(i => Math.Abs(trace[i].Surface - trace[i - 1].Surface - (trace[i].Overview - trace[i - 1].Overview)));
        Check(before <= SkyClockStepTolerance, F($"clock: before the overview the surface's time takes the overview's step each frame (off by {before:E1} s at most over {open} frames)"));
        // While the overview is open (its flash, pull-back, the stay and the way back): the surface's time holds, and the
        // world you stand on is not on screen: the frozen surface is never what is shown.
        var during = trace.GetRange(open, close - open);
        var drift = during.Max(s => Math.Abs(s.Surface - lastSurface.Surface));
        var largest = during.Max(s => s.WorldPixels);
        var nearest = during.Min(s => s.CameraMetres);
        Check(drift == 0, F($"clock: in all {during.Count} overview frames the surface's time holds at {lastSurface.Surface:0.000} s exactly (moved {drift:E1} s at most)"));
        Check(largest <= SkyClockHiddenPixels, F($"clock: in every overview frame, the first (the flash) included, the world you stand on is not shown: drawn {largest:0.000} px at most (the camera at least {nearest:0} m from its centre)"));
        Log(F($"  first overview frame: the world you stand on drawn {during[0].WorldPixels:0.000} px, camera {during[0].CameraMetres:0} m from it; last surface frame before it: {lastSurface.WorldPixels:0} px, {lastSurface.CameraMetres:0.0} m"));
        // The return: the first surface frame stands exactly where the surface was left, and from the next frame on the
        // surface moves again with the overview's own step (no catching up, and the overview did not fast-forward).
        var first = trace[close];
        Check(first.Surface == lastSurface.Surface, F($"clock: the first surface frame after the overview is at the surface time it was left at ({first.Surface:0.000} s against {lastSurface.Surface:0.000} s): an exact return"));
        var after = trace.GetRange(close, trace.Count - close);
        var stalled = Enumerable.Range(1, after.Count - 1).Count(i => after[i].Rate > 0 && !(after[i].Surface > after[i - 1].Surface));
        var off = Enumerable.Range(1, after.Count - 1).Max(i => Math.Abs(after[i].Surface - after[i - 1].Surface - (after[i].Overview - after[i - 1].Overview)));
        Check(stalled == 0 && off <= SkyClockStepTolerance, F($"clock: from the next frame the surface moves again in every one of {after.Count - 1} frames ({stalled} held), with the overview's step (off by {off:E1} s at most)"));
        Log(F($"  first surface frames after the overview: the world you stand on drawn {first.WorldPixels:0} px, camera {first.CameraMetres:0.0} m from its centre"));
    }
}
