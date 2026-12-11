/** Three men's voices, a little apart in pitch. */
const VOICE_PITCHES = [104, 121, 138];
/** Formants (F1, F2) of а, о, у, е, и, ъ: enough to sound like speech, not enough to make words. */
const VOWELS: [number, number][] = [[750, 1200], [500, 900], [350, 800], [500, 1700], [300, 2100], [500, 1300]];
/** Heard from across the street: the consonants and the words are lost, the tune of talk stays. */
const DISTANCE_CUTOFF = 1400;
/** No phrase runs into the last part of the loop, so it joins without a seam. */
const TAIL_SECONDS = 0.8;

interface Voice {
  osc: OscillatorNode;
  f1: BiquadFilterNode;
  f2: BiquadFilterNode;
  level: GainNode;
  pitch: number;
}

/**
 * Renders a loop of the bench players talking among themselves: phrases of a few syllables
 * passed between three voices, with pauses and the odd interruption. Normalised to a peak of 1,
 * the caller sets the level.
 */
export async function renderBenchChatter(sampleRate: number, seconds: number): Promise<AudioBuffer> {
  const ctx = new OfflineAudioContext(1, Math.floor(sampleRate * seconds), sampleRate);
  const distance = ctx.createBiquadFilter();
  distance.type = 'lowpass';
  distance.frequency.value = DISTANCE_CUTOFF;
  distance.connect(ctx.destination);

  const voices = VOICE_PITCHES.map(pitch => createVoice(ctx, pitch, distance, seconds));
  let t = 0.3 + Math.random() * 0.5;
  let last = -1;
  while (t < seconds - TAIL_SECONDS - 2) {
    // Mostly someone else answers; now and then the same man goes on.
    let speaker = Math.floor(Math.random() * voices.length);
    if (speaker === last && Math.random() < 0.7) speaker = (speaker + 1) % voices.length;
    last = speaker;
    const end = speakPhrase(voices[speaker], t, seconds - TAIL_SECONDS);
    // A pause, or an interruption before the other has quite finished.
    t = Math.random() < 0.2 ? end - 0.25 : end + 0.3 + Math.random() * 1.4;
  }

  const buffer = await ctx.startRendering();
  normalise(buffer);
  return buffer;
}

function createVoice(ctx: OfflineAudioContext, pitch: number, out: AudioNode, seconds: number): Voice {
  const osc = ctx.createOscillator();
  osc.type = 'sawtooth';
  osc.frequency.value = pitch;
  const level = ctx.createGain();
  level.gain.value = 0;
  level.connect(out);

  const f1 = formant(ctx, osc, level, 1);
  const f2 = formant(ctx, osc, level, 0.5);
  osc.start(0);
  osc.stop(seconds);
  return { osc, f1, f2, level, pitch };
}

function formant(ctx: OfflineAudioContext, source: AudioNode, out: AudioNode, weight: number): BiquadFilterNode {
  const filter = ctx.createBiquadFilter();
  filter.type = 'bandpass';
  filter.Q.value = 6;
  const gain = ctx.createGain();
  gain.gain.value = weight;
  source.connect(filter).connect(gain).connect(out);
  return filter;
}

/** One phrase of 3–9 syllables, the voice falling towards its end. Returns when it ends. */
function speakPhrase(voice: Voice, start: number, limit: number): number {
  const syllables = 3 + Math.floor(Math.random() * 7);
  const loudness = 0.6 + Math.random() * 0.4;
  let t = start;
  for (let i = 0; i < syllables; i++) {
    const length = 0.11 + Math.random() * 0.14;
    if (t + length > limit) break;
    const [first, second] = VOWELS[Math.floor(Math.random() * VOWELS.length)];
    const declination = 1.12 - (0.22 * i) / syllables;
    const stress = i === 0 || Math.random() < 0.2 ? 1.08 : 1;

    voice.osc.frequency.setTargetAtTime(voice.pitch * declination * stress * (0.96 + Math.random() * 0.08), t, 0.03);
    voice.f1.frequency.setTargetAtTime(first, t, 0.02);
    voice.f2.frequency.setTargetAtTime(second, t, 0.02);
    voice.level.gain.setTargetAtTime(loudness * stress, t, 0.015);
    voice.level.gain.setTargetAtTime(0, t + length * 0.7, 0.025);
    t += length + 0.02 + Math.random() * 0.05;
  }
  return t;
}

function normalise(buffer: AudioBuffer): void {
  const data = buffer.getChannelData(0);
  let peak = 0;
  for (const sample of data) peak = Math.max(peak, Math.abs(sample));
  if (peak === 0) return;
  for (let i = 0; i < data.length; i++) data[i] /= peak;
}
