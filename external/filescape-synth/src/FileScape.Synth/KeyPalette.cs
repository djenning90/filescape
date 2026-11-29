namespace FileScape.Synth;

/// <summary>
/// A tonal palette: the key a place's music is heard in (its root and mode) and its sound (the chord progression, the
/// music box's density, the bell's FM ratio, the pad). One palette per kind of place a host wants to tell apart by ear;
/// the names are the moods FileScape gave them (each comment gives the root and mode of a depth-band folder's music).
/// <para>
/// Why it exists: the engine indexes its key tables by this value and hashes it into a place's music key and the
/// variation of each cycle, so it is part of the sound, not only a label. FileScape maps its PlanetTheme onto it member
/// for member.
/// </para>
/// <para>
/// What a change must preserve: the members, their order and their values 0..10 (the ordinal tests pin them). A new
/// palette is appended at the end with its row in every key table; renaming a member changes no sample but does change
/// diagnostics text.
/// </para>
/// </summary>
public enum KeyPalette
{
    /// <summary>F lydian: the hub's calm crossroads (a folder of folders).</summary>
    Hearth,

    /// <summary>D major pentatonic: bright and open (FileScape: mostly pictures).</summary>
    Meadow,

    /// <summary>G mixolydian: warm brass (FileScape: a project or mostly code).</summary>
    Workshop,

    /// <summary>B♭ major: the reference palette of the tests and baselines (FileScape: mostly documents).</summary>
    Library,

    /// <summary>E major pentatonic with a low bell ratio: bell flowers (FileScape: mostly audio).</summary>
    Chime,

    /// <summary>A dorian: a lantern theatre (FileScape: mostly video).</summary>
    Theatre,

    /// <summary>C minor pentatonic: dark, low (FileScape: mostly archives or programs).</summary>
    Vault,

    /// <summary>B lydian with a high, glassy pad (FileScape: mostly data files).</summary>
    Crystal,

    /// <summary>G major pentatonic, busy: a wild garden (FileScape: a mix).</summary>
    Wild,

    /// <summary>D minor pentatonic over a drone, sparse, no plucked bass (FileScape: an empty folder).</summary>
    Quiet,

    /// <summary>E♭ major pentatonic over a cluster pad, sparse (FileScape: a folder not listed yet, or denied).</summary>
    Veiled,
}
