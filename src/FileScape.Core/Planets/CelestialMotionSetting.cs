namespace FileScape.Core.Planets;

/// <summary>Settings → Display → Celestial motion (CMOT-14): whether the worlds move round each other.</summary>
public enum CelestialMotionSetting
{
    /// <summary>The worlds stop where they are; started with Off, every world stays where the layout put it.</summary>
    Off,

    /// <summary>The worlds drift very slowly (<see cref="CelestialTuning"/>).</summary>
    Subtle,
}

/// <summary>
/// The choices of <see cref="CelestialMotionSetting"/>: the game's default, the names saved in the preferences file
/// (<see cref="Interaction.Preferences.CelestialMotion"/>, key <c>celestialMotion</c>) and given to the probes'
/// <c>--test-celestial</c>, the Settings row's titles and tooltips, and what applies to someone who has not chosen.
/// <para>What a change must preserve: the keys are a file format ("subtle", "off"; people's settings files hold them), so
/// never rename one; an unknown or missing key means "not chosen"; someone who has not chosen gets Off when their system
/// asks for less animation, and a choice always wins over the system (<see cref="Effective"/>).</para>
/// </summary>
public static class CelestialMotionSettings
{
    /// <summary>
    /// What someone who has not chosen gets. Provisional (CMOT-15): Subtle stays the default only if David finds it
    /// comfortable to play with. This is the one place to change it.
    /// </summary>
    public const CelestialMotionSetting GameDefault = CelestialMotionSetting.Subtle;

    /// <summary>The choices, in the Settings drop-down's order.</summary>
    public static IReadOnlyList<CelestialMotionSetting> All { get; } = [CelestialMotionSetting.Subtle, CelestialMotionSetting.Off];

    /// <summary>The saved name of <paramref name="setting"/>.</summary>
    public static string Key(CelestialMotionSetting setting) => setting == CelestialMotionSetting.Off ? "off" : "subtle";

    /// <summary>The setting a saved name or the probes' argument names (case ignored, spaces trimmed); null when it names none.</summary>
    public static CelestialMotionSetting? FromKey(string? key) => key?.Trim().ToLowerInvariant() switch
    {
        "subtle" => CelestialMotionSetting.Subtle,
        "off" => CelestialMotionSetting.Off,
        _ => null,
    };

    /// <summary>The Settings drop-down's title.</summary>
    public static string Title(CelestialMotionSetting setting) => setting == CelestialMotionSetting.Off ? "Off" : "Subtle";

    /// <summary>The Settings tooltip: what the choice does, plainly (since AD-107 Off also stops the stars, and the surface sky turns visibly).</summary>
    public static string Description(CelestialMotionSetting setting) => setting == CelestialMotionSetting.Off
        ? "The worlds and the stars stop where they are. Started with Off, every world stays near its usual place."
        : "The sky turns slowly round the world above you, nearby worlds spin and drift over their pads, and in the overview the worlds circle each other. Nothing under your feet moves. It waits while FileScape is in the background.";

    /// <summary>
    /// What applies: the person's choice, or, when they have not made one (null), Off if their system asks for less
    /// animation and else the game's default.
    /// </summary>
    public static CelestialMotionSetting Effective(CelestialMotionSetting? chosen, bool systemReducesMotion) =>
        chosen ?? (systemReducesMotion ? CelestialMotionSetting.Off : GameDefault);
}
