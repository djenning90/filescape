namespace FileScape.Synth;

// Two articulation controls for a voice (synth 0.6, slice INST): a vibrato that waits and then fades in, as a player's
// does (a held string or wind note starts straight and blooms), and an amplitude tremolo, the repeated bow strokes of
// tremolo strings. They exist for the 0.6 instruments (SynthEngine.OrchestralInstruments.cs, .ElectronicInstruments.cs)
// and the expressive voicing (SynthEngine.ExpressiveVoicing.cs); the older sounds never ask for them.
// The note's fields (VibratoDelay, VibratoRise, TremoloHz, TremoloDepth) are declared with NoteSpec's others (a record
// struct's fields must be in one declaration).
// What a change must preserve: both are off unless a note asks (VibratoDelay/VibratoRise 0, TremoloDepth 0), and then the
// render runs exactly the arithmetic it always ran (RenderVoice branches to these only when they are on), so every older
// sound and the golden file are unchanged; nothing here allocates.
public partial class SynthEngine
{
    /// <content>The articulation state of a voice.</content>
    protected sealed partial class Voice
    {
        // A delayed vibrato: frames still to wait, the depth it grows to and by how much per frame; VibRising while it grows.
        internal int VibWaitFrames;
        internal float VibDepthTarget, VibDepthPerFrame;
        internal bool VibRising;

        // A tremolo: its phase (cycles), step per frame, depth and the gain it reached at the end of the last control period.
        internal float TremPhase, TremInc, TremDepth, TremGain;

        /// <summary>
        /// The note's articulation (reset for every note, whatever it asks, so a reused voice carries nothing over). A
        /// delayed or rising vibrato starts at depth 0 and its phase at 0, so it begins smoothly from the true pitch.
        /// </summary>
        private void StartArticulation(in NoteSpec n, int rate)
        {
            VibRising = false;
            VibWaitFrames = 0;
            VibDepthTarget = 0f;
            VibDepthPerFrame = 0f;
            if (n.VibratoDepth > 0f && (n.VibratoDelay > 0f || n.VibratoRise > 0f))
            {
                VibRising = true;
                VibDepth = 0f;
                VibDepthTarget = n.VibratoDepth;
                VibWaitFrames = (int)(MathF.Max(0f, n.VibratoDelay) * rate);
                VibDepthPerFrame = n.VibratoDepth / MathF.Max(1f, n.VibratoRise * rate);
            }

            TremPhase = 0f;
            TremGain = 1f;
            TremDepth = Math.Clamp(n.TremoloDepth, 0f, 1f);
            TremInc = TremDepth > 0f ? MathF.Max(0f, n.TremoloHz) / rate : 0f;
        }

        /// <summary>Advances a delayed vibrato by <paramref name="frames"/> (one control period): waits, then grows to its depth.</summary>
        internal void AdvanceVibratoOnset(int frames)
        {
            if (VibWaitFrames > 0)
            {
                VibWaitFrames -= frames;
                return;
            }

            VibDepth += VibDepthPerFrame * frames;
            if (VibDepth >= VibDepthTarget)
            {
                VibDepth = VibDepthTarget;
                VibRising = false;
            }
        }

        /// <summary>
        /// The amplitude at the start of a control period of <paramref name="frames"/> and its per-frame step, with the
        /// tremolo applied: <paramref name="from"/> and <paramref name="to"/> are the envelope × level at the period's ends,
        /// each multiplied by the tremolo's gain there (a raised-cosine dip per stroke, 1 at the stroke's start).
        /// </summary>
        internal (float Amp, float DAmp) Tremolo(float from, float to, int frames)
        {
            var g0 = TremGain;
            TremPhase += TremInc * frames;
            if (TremPhase >= 1f) TremPhase -= (int)TremPhase;
            var g1 = 1f - TremDepth * (0.5f - 0.5f * MathF.Cos(2f * MathF.PI * TremPhase));
            TremGain = g1;
            var amp = from * g0;
            return (amp, (to * g1 - amp) / frames);
        }
    }
}
