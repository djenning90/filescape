namespace FileScape.Synth.Scores;

/// <summary>
/// The catalogue entries of the instruments added in synth 0.6 (SynthEngine.OrchestralInstruments.cs and
/// SynthEngine.ElectronicInstruments.cs): the strings and the electronic selection. They are voiced the same in every
/// <see cref="InstrumentVoicing"/>, so each has the same entry under each voicing.
/// <para>What a change must preserve: the envelope comes from the engine's own numbers (<c>SynthEngine.LibraryEnvelope</c>),
/// never a copy; the ranges are the registers each voice was tuned and tested over (a drum sounds the same on every key: 0–127) (InstrumentLibraryTests play the lowest
/// and highest); the descriptions say honestly that these are synthesised approximations.</para>
/// </summary>
public static partial class InstrumentCatalog
{
    static partial void AddOrchestral(InstrumentVoicing voicing, List<InstrumentInfo> into)
    {
        _ = voicing; // the same in every voicing
        into.Add(Entry(SketchInstrument.Violin, "Violin", InstrumentFamily.Strings, false, 55, 103,
            "A solo violin line: melodies and obbligatos above the staff; General MIDI program 40.",
            "One bowed saw through a filter that bites open at the onset and settles (brighter when played harder), a short bow noise, vibrato that blooms after 0.2 s. A synthesised approximation: no body resonance or bow-pressure model."));
        into.Add(Entry(SketchInstrument.Viola, "Viola", InstrumentFamily.Strings, false, 48, 91,
            "A solo viola or an alto string line (inner voices); General MIDI program 41.",
            "As the violin, darker and with a firmer bow and slower vibrato. A synthesised approximation; from register alone a viola and a violin cannot be told apart."));
        into.Add(Entry(SketchInstrument.SoloCello, "Solo cello", InstrumentFamily.Strings, false, 36, 81,
            "A solo cello line, tenor and bass melodies; General MIDI program 42 (the older Cello is a section).",
            "One warm bowed saw with a filter scaled to its register, a firmer bow noise and a later, wider vibrato. A synthesised approximation."));
        into.Add(Entry(SketchInstrument.Contrabass, "Contrabass", InstrumentFamily.Strings, false, 28, 67,
            "The double bass under strings (arco); General MIDI program 43.",
            "Two close saws, a slow bow with low-passed rosin noise at the onset, little vibrato. A synthesised approximation; it is heard best with other strings above it."));
        into.Add(Entry(SketchInstrument.StringEnsemble, "String ensemble", InstrumentFamily.Strings, false, 28, 103,
            "A string section that should speak at the start of each note: chords and lines in any register; General MIDI programs 48–49.",
            "Three detuned saws per note with per-note intonation drift, an 80 ms attack and a softened bow, the filter scaled by register and velocity. A synthesised section, not a sampled orchestra."));
        into.Add(Entry(SketchInstrument.Pizzicato, "Pizzicato", InstrumentFamily.PluckedStrings, true, 28, 96,
            "Plucked strings: pizzicato accompaniment and ostinatos; General MIDI program 45.",
            "A round FM pluck whose brightness fades in about 60 ms, longer in the bass; it dies away by itself whatever the note's length."));
        into.Add(Entry(SketchInstrument.TremoloStrings, "Tremolo strings", InstrumentFamily.Strings, false, 36, 96,
            "Bowed tremolo for tension and swells; General MIDI program 44.",
            "The ensemble's detuned saws with the level dipping twelve times a second (a raised-cosine stroke), not separately bowed notes."));
    }

    static partial void AddElectronic(InstrumentVoicing voicing, List<InstrumentInfo> into)
    {
        _ = voicing; // the same in every voicing
        into.Add(Entry(SketchInstrument.SubBass, "Sub bass", InstrumentFamily.Basses, false, 24, 60,
            "The low sub under techno, trance, drum and bass and hip-hop; General MIDI synth basses where a pure low end is wanted.",
            "A sine with a touch of second and third harmonic (so small speakers hear it), 6 ms attack and a short release: no click, no filter movement."));
        into.Add(Entry(SketchInstrument.AcidBass, "Acid bass", InstrumentFamily.Basses, false, 28, 64,
            "Squelching acid lines (house, techno); velocity is the accent.",
            "One saw, driven, into a highly resonant low-pass with a fast envelope; a harder note opens the filter further and rings it more. Inspired by the classic bass-line machines, not a model of one."));
        into.Add(Entry(SketchInstrument.ReeseBass, "Reese bass", InstrumentFamily.Basses, false, 24, 60,
            "Dark, moving basses for drum and bass, techno and dubstep.",
            "Three saws 16 cents apart beating slowly, a gentle filter, a sine under them for weight."));
        into.Add(Entry(SketchInstrument.SynthPluck, "Synth pluck", InstrumentFamily.SynthLeads, false, 48, 96,
            "Trance and house arpeggios, plucked chords.",
            "Two detuned saws into a resonant filter that snaps shut in about 0.2 s; the level decays and is damped when the note ends."));
        into.Add(Entry(SketchInstrument.TranceLead, "Trance lead", InstrumentFamily.SynthLeads, false, 55, 96,
            "Trance and uplifting leads; General MIDI synth lead programs that want a big, bright saw.",
            "Three saws 18 cents apart into a resonant filter with a quick bloom, a plain saw an octave up, delayed vibrato. Distinct from the older SuperSaw (no bell, a resonant filter)."));
        into.Add(Entry(SketchInstrument.SawPad, "Saw pad", InstrumentFamily.Pads, false, 36, 96,
            "Wide, warm pads under electronic music; General MIDI pad programs.",
            "Two three-saw stacks panned apart, the filter swelling open over 0.6 s and settling; a 180 ms attack so chords still enter on time."));
        into.Add(Entry(SketchInstrument.TechnoKick, "Techno kick", InstrumentFamily.Percussion, true, 0, 127,
            "The four-on-the-floor kick of techno and house (General MIDI kit keys 35–36 in an electronic kit).",
            "A sine falling from 160 Hz to a tuned 48 Hz in 45 ms with a short click; the same pitch on any key."));
        into.Add(Entry(SketchInstrument.TechnoClap, "Techno clap", InstrumentFamily.Percussion, true, 0, 127,
            "The drum machine's clap on the backbeat (kit key 39).",
            "Band-passed noise chopped into bursts about 8.5 ms apart, fading in about 20 ms, over a short tail that rises under them."));
        into.Add(Entry(SketchInstrument.TechnoHat, "Techno closed hat", InstrumentFamily.Percussion, true, 0, 127,
            "Closed hi-hats: off-beats and sixteenths (kit keys 42, 44).",
            "High band-passed noise with an inharmonic FM pair for metal, gone in about 45 ms."));
        into.Add(Entry(SketchInstrument.TechnoOpenHat, "Techno open hat", InstrumentFamily.Percussion, true, 0, 127,
            "Open hi-hats on the off-beat (kit key 46).",
            "The closed hat's sound with a 0.35 s sizzle."));
    }

    /// <summary>One 0.6 instrument's entry, its envelope from the engine.</summary>
    private static InstrumentInfo Entry(SketchInstrument instrument, string name, InstrumentFamily family, bool struck, int lowestMidi, int highestMidi, string intendedUse, string character) =>
        new(instrument, name, family, struck, SynthEngine.LibraryEnvelope(instrument), lowestMidi, highestMidi, intendedUse, character);
}
