namespace FileScape.Synth.Scores;

/// <summary>
/// The catalogue's entries for the 35 instruments up to synth 0.5 (Bell … Rim: SynthEngine.Scores.cs,
/// .Instruments.cs, .Analog.cs, .GeneralInstruments.cs), under each voicing (synth 0.6, ART/INST).
/// <para>Why it exists: a player draws an instrument's envelope (the Sound tab's graph) and a reader chooses an instrument
/// (docs/instruments.md) from the catalogue, so each instrument's description sits in one table instead of being read out
/// of the voice code.</para>
/// <para>What a change must preserve: each envelope is the main (body) voice's as the engine voices a one-second note at
/// middle C (MIDI 60) at full velocity: the first voice the note queues that is not a transient layer (the piano's tone,
/// not its hammer; the kick's sine, not its click). InstrumentCatalogTests compares every entry with the voices the
/// engine queues, under both voicings, so a voice change must change its entry here. <see cref="InstrumentInfo.Struck"/>
/// is true exactly when that voice has no hold (it ends by itself whatever the note's length; the shapes' sustain and
/// release do not apply to it). The useful ranges, intended uses and characters are judgements, not measurements: say so
/// where it matters. Under Expressive an instrument takes its body envelope from <c>SynthEngine.ExpressiveEnvelope</c>
/// and its character from <see cref="ExpressiveCharacter"/>, each where non-null and independently of the other (the
/// kit's strike changes with Classic's body envelope); the rest are as in Classic.</para>
/// </summary>
public static partial class InstrumentCatalog
{
    /// <summary>The note every envelope is described at (it matters for the piano and the guitar, whose decay follows the pitch): middle C.</summary>
    public const int DescribedMidiNote = 60;

    /// <summary>The note length the descriptions assume, seconds (it matters for the riser, whose attack is its length).</summary>
    public const double DescribedLengthSeconds = 1;

    /// <summary>The widest range, for the unpitched sounds that ignore the note (the kit, the riser, the sub boom).</summary>
    private const int AnyMidiLow = 0, AnyMidiHigh = 127;

    /// <summary>The release a struck voice carries from the voice factory, T60 seconds (never used: nothing lets a struck voice go).</summary>
    private const double StruckReleaseSeconds = 0.3;

    static partial void AddExisting(InstrumentVoicing voicing, List<InstrumentInfo> into)
    {
        // Under Expressive the instruments that voicing re-voices (SynthEngine.ExpressiveVoicing.cs, .ExpressiveWorlds.cs)
        // take its body envelope and its description, each independently: the kit's strikes change (the description) while
        // most of their body envelopes stay Classic's (ExpressiveEnvelope null). The others are as in Classic.
        foreach (var info in ExistingClassic())
        {
            into.Add(voicing == InstrumentVoicing.Classic
                ? info
                : info with
                {
                    Envelope = SynthEngine.ExpressiveEnvelope(info.Instrument) ?? info.Envelope,
                    Character = ExpressiveCharacter(info.Instrument) ?? info.Character,
                });
        }
    }

    /// <summary>
    /// How the expressive voicing makes a re-voiced instrument (SynthEngine.ExpressiveVoicing.cs; the struck, plucked and
    /// synth leads and the kit: SynthEngine.ExpressiveWorlds.cs), or null where the Classic description still holds. The Classic descriptions name weaknesses (no bow noise, a slow attack, a late
    /// filter) that this voicing addresses, so the default voicing's description must not repeat them.
    /// </summary>
    private static string? ExpressiveCharacter(SketchInstrument instrument) => instrument switch
    {
        SketchInstrument.Violins =>
            "Three detuned saws through a filter that bites open at the onset and settles in 0.12 s (brighter when played harder), a short bow noise, vibrato after 0.18 s: a synthesised section.",
        SketchInstrument.Cello =>
            "Three detuned saws, darker than the violins, with the same onset bite, velocity brightness, bow noise and delayed vibrato: a synthesised section.",
        SketchInstrument.StringPad =>
            "The violins' saws with a 0.12 s attack, a soft bow noise and a shorter release: a pad that enters on time, still gentle on short notes.",
        SketchInstrument.Horn =>
            "Two detuned saws whose filter opens from 1.8 × the pitch in 40 ms (further when played harder), with vibrato after 0.25 s: a synthesised horn.",
        SketchInstrument.Flute =>
            "A sine with a short noise breath at the onset (stronger when played harder) and delayed vibrato: an approximation of a flute's tone, not its spectrum.",
        SketchInstrument.Clarinet =>
            "A filtered soft square (odd harmonics) with a short breath at the onset, velocity brightness and delayed vibrato: clarinet-like, without key noise.",
        SketchInstrument.Oboe =>
            "FM at ratio 1 (reedy), brighter when played harder, with a short breath at the onset and delayed vibrato.",
        SketchInstrument.Brass =>
            "Two saws whose filter opens in 60 ms, brighter when played harder (also when soft), with a quick attack and delayed vibrato.",
        SketchInstrument.Bell =>
            "Two-operator FM bell (ratio 2), brighter when struck harder, its brightness settling within 0.25 s; settles to a third of its peak while held, drier than at Classic.",
        SketchInstrument.Glass =>
            "FM bell at an inharmonic ratio (3.5), brighter when struck harder, the strike settling within 0.1 s; drier than at Classic: glassy, not a real glass instrument.",
        SketchInstrument.Marimba =>
            "FM bell at ratio 4 with a fast-falling index, brighter when struck harder, ringing longer in the low register (0.35–1.1 s); letting the key go damps it.",
        SketchInstrument.Pluck =>
            "A filtered soft square with a 25 ms noise pick at the onset (a second voice, harder when played harder): a synthesiser pluck, not an acoustic instrument.",
        SketchInstrument.SuperSaw =>
            "Two wide three-saw stacks whose filter bites open at the onset and settles in 0.1 s (brighter when played harder), and a bell an octave up for the attack.",
        SketchInstrument.Kick =>
            "A sine falling 200 → 50 Hz in 45 ms with a 4.8 kHz click that follows the velocity (a transient layer); pitch and length are ignored.",
        SketchInstrument.BigKick =>
            "The kick (falling 200 → 50 Hz, its click following the velocity) with a longer, lower sine tail under it (described: the kick's body).",
        SketchInstrument.Snare =>
            "Band-passed noise starting higher when played harder and settling to the classic band in 40 ms, over a falling triangle body; pitch and length are ignored.",
        SketchInstrument.Hat =>
            "Very short, very high band-passed noise: brighter and longer when played harder (22–44 ms decay), so a ghost note is shorter than an accent.",
        SketchInstrument.Crash =>
            "Wide high noise with a brighter strike, its band falling over 0.8 s, drier than at Classic.",
        SketchInstrument.Clap =>
            "Band-passed noise starting higher when played harder and settling in 30 ms.",
        _ => null,
    };

    // A method, not a static field: the partial parts' static initialisers run in no defined order, and Build (in
    // InstrumentCatalog.cs) runs from one of them.
    private static InstrumentInfo[] ExistingClassic() =>
    [
        Held(SketchInstrument.Bell, "Bell", InstrumentFamily.Bells, Env(0.004, 0.8, 0.32f, 0.4), 48, 96,
            "Melodies that should ring clearly over a bed: FileScape's hub theme.",
            "Two-operator FM bell (ratio 2) whose brightness falls as it rings; settles to a third of its peak while held."),
        Held(SketchInstrument.Glass, "Glass", InstrumentFamily.Bells, Env(0.002, 0.9, 0.25f, 0.5), 60, 100,
            "High, glassy melodies and sparkle.",
            "FM bell at an inharmonic ratio (3.5): glassy, not a real glass instrument."),
        Held(SketchInstrument.Marimba, "Marimba", InstrumentFamily.Bells, Env(0.002, 0.6, 0f, 0.3), 45, 96,
            "Short mallet figures and ostinatos.",
            "FM bell at ratio 4 with a fast-falling index: a woody knock that dies away; letting the key go damps it."),
        Held(SketchInstrument.Pluck, "Pluck", InstrumentFamily.SynthLeads, Env(0.003, 0.4, 0.3f, 0.15), 36, 96,
            "Soft plucked accompaniment and arpeggios.",
            "A filtered soft square: a synthesiser pluck, not an acoustic instrument."),
        Held(SketchInstrument.Flute, "Flute", InstrumentFamily.Woodwinds, Env(0.06, 1.5, 0.8f, 0.25), 60, 96,
            "Gentle melodies and counter-lines in the orchestra.",
            "A sine with vibrato and a short noise breath at the onset: an approximation of a flute's tone, not its spectrum."),
        Held(SketchInstrument.Clarinet, "Clarinet", InstrumentFamily.Woodwinds, Env(0.05, 1.5, 0.8f, 0.2), 50, 91,
            "Warm woodwind lines in the middle register.",
            "A filtered soft square (odd harmonics) with light vibrato: clarinet-like, without breath or key noise."),
        Held(SketchInstrument.Horn, "Horn", InstrumentFamily.Brass, Env(0.1, 1.5, 0.85f, 0.45), 34, 77,
            "Sustained horn chords and broad melodies.",
            "Two detuned saws whose filter opens over 0.35 s as the note swells: soft at the onset (a known weakness for fast notes)."),
        Held(SketchInstrument.Violins, "Violins", InstrumentFamily.Strings, Env(0.07, 1.5, 0.85f, 0.4), 55, 103,
            "A violin section's melody or upper harmony.",
            "Three detuned saws, fixed low-pass, vibrato: a synthesised section, no bow noise."),
        Held(SketchInstrument.Cello, "Cello", InstrumentFamily.Strings, Env(0.08, 1.5, 0.85f, 0.45), 36, 76,
            "A cello section's bass line or tenor melody.",
            "Three detuned saws, darker filter, vibrato: a synthesised section, no bow noise."),
        Held(SketchInstrument.SuperSaw, "Supersaw", InstrumentFamily.SynthLeads, Env(0.006, 0.6, 0.55f, 0.25), 36, 96,
            "Festival-style leads and big chords.",
            "Two wide three-saw stacks and a bell an octave up for the attack (a transient layer)."),
        Held(SketchInstrument.Unstable, "Unstable", InstrumentFamily.Bells, Env(0.02, 1.4, 0.4f, 0.7), 48, 88,
            "Uneasy, hazard-like melodies.",
            "Two slowly wobbling FM bells 18 cents apart: deliberately out of tune."),
        Struck(SketchInstrument.Harp, "Harp", InstrumentFamily.PluckedStrings, Env(0.002, 1.4, 0f, StruckReleaseSeconds), 24, 103,
            "Arpeggios and glissando-like figures that ring on.",
            "A plucked FM bell with a long ring; the note's length does not matter (it is never damped)."),
        Held(SketchInstrument.Pad, "Pad", InstrumentFamily.Pads, Env(0.25, 2, 0.75f, 0.8), 36, 84,
            "Soft sustained chords under a melody (one voice per chord note).",
            "A filtered triangle with a slow attack."),
        Held(SketchInstrument.StringPad, "String pad", InstrumentFamily.Strings, Env(0.35, 1.5, 0.85f, 0.7), 36, 96,
            "Slow-swelling string chords (an adagio's bed).",
            "The violins' saws with a 0.35 s attack and long release: a pad, too slow for short notes."),
        Held(SketchInstrument.Bass, "Bass", InstrumentFamily.Basses, Env(0.004, 0.9, 0.5f, 0.12), 28, 60,
            "A round bass line.",
            "A filtered triangle with a sine an octave below."),
        Held(SketchInstrument.SawBass, "Saw bass", InstrumentFamily.Basses, Env(0.003, 0.35, 0.4f, 0.06), 28, 60,
            "Driving eighth-note bass lines.",
            "Two detuned saws whose filter closes in 0.12 s, with a sine an octave below."),
        Struck(SketchInstrument.SubBoom, "Sub boom", InstrumentFamily.Effects, Env(0.003, 2, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "An impact (a launch): a sub-bass drop.",
            "A sine falling 70 → 34 Hz over 1.2 s; the note's pitch and length are ignored."),
        Struck(SketchInstrument.Kick, "Kick", InstrumentFamily.Percussion, Env(0.001, 0.32, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "The kit's kick drum.",
            "A sine falling 190 → 48 Hz with a short noise click (a transient layer); pitch and length are ignored."),
        Struck(SketchInstrument.BigKick, "Big kick", InstrumentFamily.Percussion, Env(0.001, 0.32, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "A drop's or launch's kick.",
            "The kick with a longer, lower sine tail under it (described: the kick's body)."),
        Struck(SketchInstrument.Snare, "Snare", InstrumentFamily.Percussion, Env(0.001, 0.17, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "The kit's snare drum.",
            "Band-passed noise over a falling triangle body; pitch and length are ignored."),
        Struck(SketchInstrument.Hat, "Closed hat", InstrumentFamily.Percussion, Env(0.0005, 0.035, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "A closed hi-hat.",
            "Very short, very high band-passed noise."),
        Struck(SketchInstrument.OpenHat, "Open hat", InstrumentFamily.Percussion, Env(0.001, 0.22, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "An open hi-hat.",
            "High band-passed noise with a longer tail."),
        Struck(SketchInstrument.Crash, "Crash", InstrumentFamily.Percussion, Env(0.002, 1.5, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "A soft crash for arrivals.",
            "Wide high noise whose band falls over 1.2 s, well into the reverb."),
        Struck(SketchInstrument.Riser, "Riser", InstrumentFamily.Effects, Env(DescribedLengthSeconds, 0.3, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "A wind-up into a new section.",
            "Band-passed noise sweeping 600 → 7000 Hz; its attack is the note's length (shown for a one-second note)."),
        Struck(SketchInstrument.Timpani, "Timpani", InstrumentFamily.Percussion, Env(0.002, 1.1, 0f, StruckReleaseSeconds), 38, 57,
            "Timpani strokes and rolls on the note's pitch.",
            "A sine settling onto the pitch, a fifth-above partial and a mallet noise (a transient layer); never damped."),
        Held(SketchInstrument.AuroraPad, "Aurora pad", InstrumentFamily.Pads, Env(0.9, 3, 0.85f, 1.4), 36, 84,
            "Slow, wide pads whose filter opens like a sky over about 2 s.",
            "Three detuned saws into a resonant filter with drive: an analog-style pad, far too slow for short notes."),
        Held(SketchInstrument.AuroraLead, "Aurora lead", InstrumentFamily.SynthLeads, Env(0.025, 1.2, 0.8f, 0.35), 48, 96,
            "Soft, brassy synthesiser melodies; louder is brighter.",
            "Two saws into a resonant filter that blooms with each note."),
        Held(SketchInstrument.AuroraBass, "Aurora bass", InstrumentFamily.Basses, Env(0.004, 0.9, 0.6f, 0.12), 24, 60,
            "A round analog bass with a short resonant pluck.",
            "One saw into a resonant filter."),
        Held(SketchInstrument.Piano, "Piano", InstrumentFamily.Keys, Env(0.003, 8, 0f, 0.25), 21, 108,
            "Piano parts of imported music; chords and melodies.",
            "Two FM voices (a hammer 'prompt', a transient layer, and the tone); the decay is longer in the bass (8 s T60 at middle C, described); damped when let go below G6."),
        Held(SketchInstrument.Organ, "Organ", InstrumentFamily.Keys, Env(0.006, 1, 1f, 0.08), 24, 96,
            "Organ parts: hymns, Bach, pop.",
            "Six harmonic sine ranks (16′ to 2′, drawbars 6-8-0-7-4-5); no decay, a short release."),
        Held(SketchInstrument.Guitar, "Guitar", InstrumentFamily.PluckedStrings, Env(0.002, 4 * Math.Pow(2, (48 - DescribedMidiNote) / 24.0), 0f, 0.15), 40, 88,
            "Guitar parts of imported music.",
            "One bright saw whose filter closes as it decays; decays longer in the bass (described at middle C); damped when let go."),
        Held(SketchInstrument.Brass, "Brass", InstrumentFamily.Brass, Env(0.025, 1.2, 0.8f, 0.12), 40, 82,
            "A brass section's chords and lines.",
            "Two saws whose filter opens in 70 ms, further when played hard."),
        Held(SketchInstrument.Oboe, "Oboe", InstrumentFamily.Woodwinds, Env(0.04, 1.5, 0.8f, 0.2), 58, 91,
            "Oboe and other reed parts.",
            "Steady FM at ratio 1 (reedy), light vibrato."),
        Struck(SketchInstrument.Clap, "Clap", InstrumentFamily.Percussion, Env(0.003, 0.14, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "The kit's hand clap.",
            "Band-passed noise."),
        Struck(SketchInstrument.Rim, "Rim shot", InstrumentFamily.Percussion, Env(0.0005, 0.035, 0f, StruckReleaseSeconds), AnyMidiLow, AnyMidiHigh,
            "The kit's rim shot (side stick).",
            "Bright band-passed noise and a high click."),
    ];

    private static EnvelopeInfo Env(double attackSeconds, double decayT60Seconds, float sustain, double releaseT60Seconds) =>
        new(Durations.FromSeconds(attackSeconds), Durations.FromSeconds(decayT60Seconds), sustain, Durations.FromSeconds(releaseT60Seconds));

    private static InstrumentInfo Held(SketchInstrument i, string name, InstrumentFamily family, EnvelopeInfo env, int low, int high, string use, string character) =>
        new(i, name, family, Struck: false, env, low, high, use, character);

    private static InstrumentInfo Struck(SketchInstrument i, string name, InstrumentFamily family, EnvelopeInfo env, int low, int high, string use, string character) =>
        new(i, name, family, Struck: true, env, low, high, use, character);
}
