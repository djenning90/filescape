# Credits

FileScape Synth was written by **David Jennings** for [FileScape](https://github.com/djenning90/filescape), a game that
turns your folders into worlds you can walk, jump and fly between, and was extracted from it as its own library on
2026-11-29. Its own music, the FileScape theme and every built-in arrangement, sketch, starter theme and experience
piece (the scores and the `Compositions` namespace of the optional FileScape music bank, `banks/FileScapeMusic`) are
original compositions made for FileScape; none quotes other music. Examples may perform third-party compositions that are free to redistribute; each is credited
below.

The engine, the compositions and the tests were developed with Claude (Anthropic) as a coding assistant under David's
direction; commits note the co-author.

If you use the synth or its music, please credit "FileScape Synth by David Jennings", link to this repository or to
FileScape, and keep the MIT licence notice (see [LICENSE](LICENSE)).

## Third-party compositions in examples

Examples (outside the library) may play existing music on the synth's own instruments, to show that a developer can
supply musical material from anywhere. No recording is embedded: the notes are data, performed by the synth. Each
entry gives the facts a reader needs to check that it may be redistributed (see CONTRIBUTING.md); the composition
being old is not enough, so the source of the note data and its licence are recorded too.

| Field | What to record |
|-------|----------------|
| Composition | Title, catalogue number, the passage used (bars) |
| Composer | Name and dates |
| Public-domain basis | Why the composition is free to use (e.g. the composer died more than 100 years ago, so the work is in the public domain in every country with a term of life plus up to 100 years) |
| Source of the note data | Where the notes came from: transcribed for this repository from a named public-domain edition, or a named transcription |
| Licence of the note data | The licence of that source (public domain, CC0, …) and of the example's note data in this repository (MIT, with the rest of the code, unless stated) |
| Used by | The example's folder |

### Canon in D

| Field | |
|-------|-|
| Composition | Canon and Gigue in D major for three violins and basso continuo, P. 37 (T. 337), the Canon: the ground bass, the first violin's opening lines (bars 3–8) and the well-known semiquaver variation (four bars), arranged |
| Composer | Johann Pachelbel (1653–1706); composed c. 1680–1706 |
| Public-domain basis | The composer died in 1706, over three centuries ago: the composition is in the public domain worldwide |
| Source of the note data | Written by hand for this repository from the composition as it is commonly known; no modern edition, arrangement, MIDI file, tablature or website transcription was copied or consulted. **Not yet checked note for note against a named public-domain edition**, which CONTRIBUTING.md asks for: that check, with the bar numbers of the semiquaver variation, is an open item of the [publication checklist](docs/publication.md) |
| Licence of the note data | MIT, with the rest of the repository; the arrangement (instrumentation, tempo, the build) is the example's own, also MIT |
| Used by | [examples/CanonInD](examples/CanonInD) |

## MIDI test fixtures

The MIDI import's tests read seven real Standard MIDI Files, committed unmodified under their own licences (not MIT) in
[tests/fixtures/midi](tests/fixtures/midi). That folder's README gives, for each file, the title, the composer, who
made the MIDI, the source page, the direct URL, the licence and its evidence, the SHA-256 and the attribution text.
The files are only read by tests; they are not played by an example or shipped with the library.

| File | Work | MIDI by | Licence |
|---|---|---|---|
| beethoven-quartet-op18-4-i.mid | Beethoven, String Quartet Op. 18 No. 4, I | Stelios Samelis, Mutopia Project | Public Domain |
| mozart-symphony-25-i.mid | Mozart, Symphony No. 25 KV 183, I | Stelios Samelis, Mutopia Project | Public Domain |
| satie-gnossienne-1.mid | Satie, Gnossienne No. 1 | Knute Snortum, Mutopia Project | CC BY-SA 4.0 |
| bach-invention-1.mid | J. S. Bach, Invention No. 1, BWV 772 | Jeff Covey, Mutopia Project | CC BY-SA 3.0 |
| pachelbel-canon.mid | Pachelbel, Canon per 3 Violini e Basso (Canon in D) | Michael Fischer v. Mollard, Mutopia Project | CC BY 4.0 |
| gods-of-trance.mid | "Gods of Trance" | northivanastan, OpenGameArt | CC0 |
| quantum-2.mid | "Quantum 2" | northivanastan, OpenGameArt | CC0 |

The test-only reference parser DryWetMIDI (Maxim Dobroselsky, MIT) is a NuGet package of the test project. It is not
part of the library.
