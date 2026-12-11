import type { SoundCue } from './sound-cues';
import { SceneSoundDirector } from './scene-sound-director';
import { STORM_BUILD_SECONDS, STORM_CLEAR_SECONDS, StormPlan } from '../weather/storm-plan';
import type { Precipitation } from '../weather/season';

type Scene = 'lobby' | 'table';

const MASTER_GAIN = 0.8;
/** The table's ambience sits under the cards: the квартал is only behind the felt there. */
const AMBIENCE_GAIN: Record<Scene, number> = { lobby: 1, table: 0.45 };
const SCENE_CUE_GAIN: Record<Scene, number> = { lobby: 1, table: 0.6 };
const FADE_S = 0.6;

type Bird = 'owl' | 'cuckoo';
/** The quiet between two bird calls, and the longest a call lasts. */
const BIRD_GAP_MS: [number, number] = [35_000, 80_000];
const BIRD_CALL_MS = 4_000;

/** The bench players' talk: a loop long enough not to be noticed, as quiet as the crickets. */
const CHATTER_SECONDS = 23;
const CHATTER_GAIN = 0.045;

interface ToneOptions {
  freq: number;
  freqEnd?: number;
  type?: OscillatorType;
  duration: number;
  gain: number;
  attack?: number;
}

interface NoiseOptions {
  duration: number;
  gain: number;
  filter: BiquadFilterType;
  freq: number;
  freqEnd?: number;
  q?: number;
  attack?: number;
}

/**
 * Every sound on the site, synthesised with the Web Audio API: a night ambience (crickets, wind,
 * a car now and then), the moving elements of the квартал scenes and the table's cards and coins.
 */
export class SoundEngine {
  private readonly master: GainNode;
  private readonly cueBus: GainNode;
  private readonly sceneBus: GainNode;
  private readonly ambienceBus: GainNode;
  /** Within the ambience: the crickets and the bench players, who go quiet in the rain. */
  private readonly fairWeatherBus: GainNode;
  private readonly noise: AudioBuffer;
  private stormNodes: AudioScheduledSourceNode[] = [];

  private scene: Scene | null = null;
  private director: SceneSoundDirector | null = null;
  private ambienceNodes: AudioScheduledSourceNode[] = [];
  private carTimer: ReturnType<typeof setTimeout> | null = null;
  private birdTimer: ReturnType<typeof setTimeout> | null = null;
  private lastBirds: [Bird | null, Bird | null] = [null, null];
  private ambienceAudible = true;
  private chatterPan: number | null = null;
  private chatterNodes: AudioScheduledSourceNode[] = [];
  private chatterLoop: Promise<AudioBuffer> | null = null;

  constructor(private readonly ctx: AudioContext) {
    this.master = this.gain(MASTER_GAIN, ctx.destination);
    this.cueBus = this.gain(1, this.master);
    this.sceneBus = this.gain(1, this.master);
    this.ambienceBus = this.gain(0, this.master);
    this.fairWeatherBus = this.gain(1, this.ambienceBus);
    this.noise = this.whiteNoise(2);
  }

  setMuted(muted: boolean): void {
    this.master.gain.setTargetAtTime(muted ? 0 : MASTER_GAIN, this.ctx.currentTime, 0.05);
  }

  /** Off while the tab is hidden; the table's effects still play (a turn chime is welcome then). */
  setAmbienceAudible(audible: boolean): void {
    this.ambienceAudible = audible;
    this.fadeAmbience();
  }

  setScene(scene: Scene | null, svg: SVGSVGElement | null): void {
    this.director?.dispose();
    this.director = svg ? new SceneSoundDirector(svg, (cue, delay, pan) => this.play(cue, delay, pan, this.sceneBus)) : null;

    if (scene === this.scene) return;
    this.scene = scene;
    if (scene) {
      this.sceneBus.gain.setTargetAtTime(SCENE_CUE_GAIN[scene], this.ctx.currentTime, 0.1);
      if (!this.ambienceNodes.length) this.startAmbience();
    } else {
      // Let the fade below finish first, unless another scene shows up meanwhile.
      setTimeout(() => { if (!this.scene) this.stopAmbience(); }, FADE_S * 2000);
    }
    this.fadeAmbience();
  }

  play(cue: SoundCue, delay: number, pan: number, bus: AudioNode = this.cueBus): void {
    if (this.ctx.state !== 'running') return;
    const t = this.ctx.currentTime + delay;
    const out = this.panner(pan, bus);
    CUES[cue](this, t, out);
  }

  /**
   * A passing storm, played from `elapsed` seconds in: rain swells and fades with the clouds, the
   * crickets go quiet under it, and each strike's thunder follows its flash, later the farther it is.
   */
  storm(plan: StormPlan, elapsed: number, precipitation: Precipitation): void {
    this.stopStorm();
    if (elapsed >= plan.duration) return;
    const now = this.ctx.currentTime;
    const end = now + plan.duration - elapsed;
    const clear = plan.duration - STORM_CLEAR_SECONDS;

    const rain = this.gain(0, this.ambienceBus);
    this.follow(rain.gain, [[0, 0], [1.5, 0], [STORM_BUILD_SECONDS + 1, 1], [clear, 1], [plan.duration - 2, 0]], elapsed);
    this.follow(this.fairWeatherBus.gain, [[0, 1], [STORM_BUILD_SECONDS, 0.1], [clear, 0.1], [plan.duration, 1]], elapsed);
    // A snowstorm is quiet underfoot: wind howling between the blocks, and no thunder.
    if (precipitation === 'snow') {
      this.stormNodes.push(
        ...this.windLayer(rain, 520, 200, 0.13, 0.09, end),
        ...this.windLayer(rain, 950, 300, 0.21, 0.05, end),
      );
      return;
    }
    this.stormNodes.push(
      this.rainLayer(rain, 'highpass', 1400, 0.07, end),  // the hiss of drops
      this.rainLayer(rain, 'lowpass', 800, 0.06, end),    // their weight on roofs and road
    );

    for (const strike of plan.strikes) {
      if (strike.at < elapsed) continue;
      const travel = strike.near ? 0.15 + Math.random() * 0.2 : 1 + Math.random() * 1.2;
      const t = now + strike.at - elapsed + travel;
      const out = this.panner((strike.x * 2 - 1) * 0.8, this.ambienceBus);
      if (strike.near) {
        this.noiseBurst(t, out, { duration: 0.12, gain: 0.35, filter: 'highpass', freq: 1800 });
        for (let i = 0; i < 4; i++) {
          this.noiseBurst(t + 0.03 + Math.random() * 0.25, out, { duration: 0.04, gain: 0.12, filter: 'bandpass', freq: 2500, q: 1.5 });
        }
        this.noiseBurst(t + 0.02, out, { duration: 3.5, gain: 0.45, filter: 'lowpass', freq: 600, freqEnd: 80, attack: 0.05 });
        this.noiseBurst(t + 0.6, out, { duration: 3, gain: 0.3, filter: 'lowpass', freq: 300, freqEnd: 60, attack: 0.4 });
      } else {
        this.noiseBurst(t, out, { duration: 4, gain: 0.28, filter: 'lowpass', freq: 280, freqEnd: 60, attack: 0.5 });
        this.noiseBurst(t + 1, out, { duration: 2.5, gain: 0.18, filter: 'lowpass', freq: 200, freqEnd: 50, attack: 0.6 });
      }
    }
  }

  /** Clear weather at once: the rain stops and the crickets come back. */
  stopStorm(): void {
    for (const node of this.stormNodes) {
      try { node.stop(); } catch { /* never started */ }
      node.disconnect();
    }
    this.stormNodes = [];
    this.fairWeatherBus.gain.cancelScheduledValues(this.ctx.currentTime);
    this.fairWeatherBus.gain.setTargetAtTime(1, this.ctx.currentTime, 0.5);
  }

  /**
   * The bench players talking among themselves, from `pan` (-1 … 1), or quiet for `null`. Part of
   * the ambience, so it fades with the scene and a hidden tab, and drops under the rain.
   */
  setChatter(pan: number | null): void {
    this.stopChatter();
    this.chatterPan = pan;
    if (pan === null || typeof OfflineAudioContext === 'undefined') return;

    this.chatterLoop ??= import('./bench-chatter').then(({ renderBenchChatter }) =>
      renderBenchChatter(this.ctx.sampleRate, CHATTER_SECONDS));
    this.chatterLoop.then(buffer => {
      if (this.chatterPan !== pan || this.chatterNodes.length) return;
      const source = this.ctx.createBufferSource();
      source.buffer = buffer;
      source.loop = true;
      source.connect(this.gain(CHATTER_GAIN, this.panner(pan, this.fairWeatherBus)));
      source.start(this.ctx.currentTime, Math.random() * CHATTER_SECONDS);
      this.chatterNodes.push(source);
    }).catch(() => { this.chatterLoop = null; });
  }

  dispose(): void {
    this.director?.dispose();
    this.stopStorm();
    this.stopAmbience();
    this.stopChatter();
  }

  private stopChatter(): void {
    for (const node of this.chatterNodes) {
      try { node.stop(); } catch { /* never started */ }
      node.disconnect();
    }
    this.chatterNodes = [];
  }

  // ── Building blocks (used by CUES) ──────────────────────────────────────────

  tone(t: number, out: AudioNode, o: ToneOptions): void {
    const osc = this.ctx.createOscillator();
    osc.type = o.type ?? 'sine';
    osc.frequency.setValueAtTime(o.freq, t);
    if (o.freqEnd) osc.frequency.exponentialRampToValueAtTime(o.freqEnd, t + o.duration);
    const env = this.envelope(t, o.gain, o.attack ?? 0.004, o.duration, out);
    osc.connect(env);
    osc.start(t);
    osc.stop(t + o.duration + 0.05);
  }

  noiseBurst(t: number, out: AudioNode, o: NoiseOptions): void {
    const source = this.ctx.createBufferSource();
    source.buffer = this.noise;
    const filter = this.ctx.createBiquadFilter();
    filter.type = o.filter;
    filter.Q.value = o.q ?? 1;
    filter.frequency.setValueAtTime(o.freq, t);
    if (o.freqEnd) filter.frequency.exponentialRampToValueAtTime(o.freqEnd, t + o.duration);
    const env = this.envelope(t, o.gain, o.attack ?? 0.002, o.duration, out);
    source.connect(filter).connect(env);
    // A burst longer than the noise buffer (thunder) loops it.
    source.loop = o.duration > this.noise.duration - 0.2;
    source.start(t, source.loop ? 0 : Math.random() * (this.noise.duration - o.duration - 0.1));
    source.stop(t + o.duration + 0.05);
  }

  /** A struck metal or bell: inharmonic partials that ring out at different rates. */
  ring(t: number, out: AudioNode, base: number, ratios: number[], gain: number, decay: number): void {
    ratios.forEach((ratio, i) =>
      this.tone(t, out, { freq: base * ratio, duration: decay / (1 + i * 0.6), gain: gain / (1 + i * 0.5), attack: 0.001 }));
  }

  /**
   * A soft, round bird note heard from a distance: it settles onto its pitch, holds, and sinks a
   * little as it fades. `waver` adds the owl's trembling.
   */
  hoot(t: number, out: AudioNode, freq: number, duration: number, gain: number, waver = false): void {
    const distance = this.ctx.createBiquadFilter();
    distance.type = 'lowpass';
    distance.frequency.value = 1600;
    distance.connect(out);

    const env = this.ctx.createGain();
    env.gain.setValueAtTime(0.0001, t);
    env.gain.linearRampToValueAtTime(gain, t + Math.min(0.08, duration * 0.25));
    env.gain.setValueAtTime(gain, t + duration * 0.7);
    env.gain.exponentialRampToValueAtTime(0.0001, t + duration);
    env.connect(distance);

    const voice = this.ctx.createOscillator();
    voice.frequency.setValueAtTime(freq * 1.05, t);
    voice.frequency.exponentialRampToValueAtTime(freq, t + 0.06);
    voice.frequency.exponentialRampToValueAtTime(freq * 0.94, t + duration);
    voice.connect(env);

    // A faint second harmonic gives the note some breath.
    const overtone = this.ctx.createGain();
    overtone.gain.value = 0.12;
    const harmonic = this.ctx.createOscillator();
    harmonic.frequency.setValueAtTime(freq * 2.1, t);
    harmonic.frequency.exponentialRampToValueAtTime(freq * 2 * 0.94, t + duration);
    harmonic.connect(overtone).connect(env);

    const nodes: OscillatorNode[] = [voice, harmonic];
    if (waver) {
      const tremble = this.ctx.createOscillator();
      tremble.frequency.value = 7;
      const depth = this.ctx.createGain();
      depth.gain.value = freq * 0.025;
      tremble.connect(depth).connect(voice.frequency);
      nodes.push(tremble);
    }
    for (const node of nodes) {
      node.start(t);
      node.stop(t + duration + 0.05);
    }
  }

  /** A filtered, pitched voice: the cats. */
  /** `q`: how narrow the mouth is; lower lets more of the voice through. */
  voice(t: number, out: AudioNode, pitch: [number, number, number], formant: [number, number, number],
        duration: number, gain: number, q = 3): void {
    const osc = this.ctx.createOscillator();
    osc.type = 'sawtooth';
    osc.frequency.setValueAtTime(pitch[0], t);
    osc.frequency.linearRampToValueAtTime(pitch[1], t + duration * 0.35);
    osc.frequency.linearRampToValueAtTime(pitch[2], t + duration);
    const filter = this.ctx.createBiquadFilter();
    filter.type = 'bandpass';
    filter.Q.value = q;
    filter.frequency.setValueAtTime(formant[0], t);
    filter.frequency.linearRampToValueAtTime(formant[1], t + duration * 0.35);
    filter.frequency.linearRampToValueAtTime(formant[2], t + duration);
    const env = this.envelope(t, gain, duration * 0.15, duration, out);
    osc.connect(filter).connect(env);
    osc.start(t);
    osc.stop(t + duration + 0.05);
  }

  private envelope(t: number, peak: number, attack: number, duration: number, out: AudioNode): GainNode {
    const env = this.ctx.createGain();
    env.gain.setValueAtTime(0.0001, t);
    env.gain.exponentialRampToValueAtTime(peak, t + attack);
    env.gain.exponentialRampToValueAtTime(0.0001, t + Math.max(duration, attack + 0.005));
    env.connect(out);
    return env;
  }

  private gain(value: number, out: AudioNode): GainNode {
    const node = this.ctx.createGain();
    node.gain.value = value;
    node.connect(out);
    return node;
  }

  private panner(pan: number, out: AudioNode): AudioNode {
    if (!pan || typeof this.ctx.createStereoPanner !== 'function') return out;
    const node = this.ctx.createStereoPanner();
    node.pan.value = Math.max(-1, Math.min(1, pan));
    node.connect(out);
    return node;
  }

  private whiteNoise(seconds: number): AudioBuffer {
    const buffer = this.ctx.createBuffer(1, Math.floor(this.ctx.sampleRate * seconds), this.ctx.sampleRate);
    const data = buffer.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
    return buffer;
  }

  // ── Night ambience ──────────────────────────────────────────────────────────

  private fadeAmbience(): void {
    const level = this.scene && this.ambienceAudible ? AMBIENCE_GAIN[this.scene] : 0;
    this.ambienceBus.gain.setTargetAtTime(level, this.ctx.currentTime, FADE_S / 3);
  }

  private startAmbience(): void {
    this.loopCrickets(9.7, 4400, -0.55, 0.05);
    this.loopCrickets(13.3, 4750, 0.5, 0.035);
    this.loopCrickets(17.9, 3900, 0.1, 0.018);
    this.loopWind();
    this.scheduleCar();
    this.scheduleBirdCall();
  }

  private stopAmbience(): void {
    for (const node of this.ambienceNodes) {
      try { node.stop(); } catch { /* never started */ }
      node.disconnect();
    }
    this.ambienceNodes = [];
    if (this.carTimer !== null) clearTimeout(this.carTimer);
    this.carTimer = null;
    if (this.birdTimer !== null) clearTimeout(this.birdTimer);
    this.birdTimer = null;
  }

  /** One cricket, rendered into a buffer that loops: chirps of three pulses about once a second. */
  private loopCrickets(seconds: number, carrier: number, pan: number, gain: number): void {
    const rate = this.ctx.sampleRate;
    const buffer = this.ctx.createBuffer(1, Math.floor(rate * seconds), rate);
    const data = buffer.getChannelData(0);
    const pulse = 0.018, gap = 0.034;
    let start = Math.random() * 0.5;
    while (start < seconds - 0.4) {
      const pulses = 2 + Math.floor(Math.random() * 3);
      const loudness = 0.6 + Math.random() * 0.4;
      for (let p = 0; p < pulses; p++) {
        const from = Math.floor((start + p * gap) * rate);
        const length = Math.floor(pulse * rate);
        for (let i = 0; i < length; i++) {
          const fade = Math.sin((Math.PI * i) / length);
          data[from + i] += Math.sin((2 * Math.PI * carrier * (from + i)) / rate) * fade * loudness;
        }
      }
      // Now and then a cricket rests for a few seconds.
      start += Math.random() < 0.12 ? 2 + Math.random() * 2 : 0.75 + Math.random() * 0.45;
    }

    const source = this.ctx.createBufferSource();
    source.buffer = buffer;
    source.loop = true;
    const level = this.gain(gain, this.panner(pan, this.fairWeatherBus));
    source.connect(level);
    source.start(this.ctx.currentTime + Math.random());
    this.ambienceNodes.push(source);
  }

  /** A low breeze: noise through a lowpass whose cutoff and level drift slowly. */
  private loopWind(): void {
    const source = this.ctx.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const filter = this.ctx.createBiquadFilter();
    filter.type = 'lowpass';
    filter.frequency.value = 380;
    filter.Q.value = 0.7;
    const level = this.gain(0.05, this.ambienceBus);
    source.connect(filter).connect(level);

    const cutoffLfo = this.lfo(0.07, 220, filter.frequency);
    const levelLfo = this.lfo(0.045, 0.025, level.gain);
    source.start();
    this.ambienceNodes.push(source, cutoffLfo, levelLfo);
  }

  private rainLayer(out: AudioNode, filter: BiquadFilterType, freq: number, gain: number, end: number): AudioBufferSourceNode {
    const source = this.ctx.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const shape = this.ctx.createBiquadFilter();
    shape.type = filter;
    shape.frequency.value = freq;
    source.connect(shape).connect(this.gain(gain, out));
    source.start();
    source.stop(end);
    return source;
  }

  /** A howling voice of wind: narrow-band noise whose pitch wanders slowly around `freq`. */
  private windLayer(out: AudioNode, freq: number, wander: number, rate: number, gain: number, end: number): AudioScheduledSourceNode[] {
    const source = this.ctx.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const band = this.ctx.createBiquadFilter();
    band.type = 'bandpass';
    band.Q.value = 5;
    band.frequency.value = freq;
    source.connect(band).connect(this.gain(gain, out));
    const howl = this.lfo(rate, wander, band.frequency);
    source.start();
    source.stop(end);
    howl.stop(end);
    return [source, howl];
  }

  /**
   * Has `param` follow a line through `points` ([seconds into the storm, value]), joined at
   * `elapsed`: the level it has there now, then on through the points still ahead.
   */
  private follow(param: AudioParam, points: [number, number][], elapsed: number): void {
    const now = this.ctx.currentTime;
    param.cancelScheduledValues(now);
    param.setValueAtTime(valueAt(points, elapsed), now);
    for (const [at, value] of points) {
      if (at > elapsed) param.linearRampToValueAtTime(value, now + at - elapsed);
    }
  }

  private lfo(freq: number, depth: number, target: AudioParam): OscillatorNode {
    const osc = this.ctx.createOscillator();
    osc.frequency.value = freq;
    const amount = this.ctx.createGain();
    amount.gain.value = depth;
    osc.connect(amount).connect(target);
    osc.start();
    return osc;
  }

  /**
   * Now and then an owl or a cuckoo calls from somewhere in the квартал. One timer for both, the
   * next call counted from the end of the last, so they never sing over each other; never the same
   * bird three times running, and both keep quiet in a storm.
   */
  private scheduleBirdCall(): void {
    const gap = BIRD_GAP_MS[0] + Math.random() * (BIRD_GAP_MS[1] - BIRD_GAP_MS[0]);
    this.birdTimer = setTimeout(() => {
      let length = 0;
      if (this.ctx.state === 'running' && this.ambienceAudible && !this.stormNodes.length) {
        const bird = this.lastBirds[0] === this.lastBirds[1] && this.lastBirds[0]
          ? (this.lastBirds[0] === 'owl' ? 'cuckoo' : 'owl')
          : Math.random() < 0.5 ? 'owl' : 'cuckoo';
        this.lastBirds = [bird, this.lastBirds[0]];
        this.play(bird, 0, (Math.random() * 2 - 1) * 0.8, this.ambienceBus);
        length = BIRD_CALL_MS;
      }
      this.birdTimer = setTimeout(() => this.scheduleBirdCall(), length);
    }, gap);
  }

  /** A car passing on a far street, left to right or back, every half a minute or so. */
  private scheduleCar(): void {
    this.carTimer = setTimeout(() => {
      if (this.ctx.state === 'running' && this.ambienceAudible) this.passingCar();
      this.scheduleCar();
    }, 25_000 + Math.random() * 40_000);
  }

  private passingCar(): void {
    const t = this.ctx.currentTime;
    const length = 7;
    const direction = Math.random() < 0.5 ? 1 : -1;
    const source = this.ctx.createBufferSource();
    source.buffer = this.noise;
    source.loop = true;
    const filter = this.ctx.createBiquadFilter();
    filter.type = 'lowpass';
    filter.frequency.setValueAtTime(180, t);
    filter.frequency.linearRampToValueAtTime(650, t + length / 2);
    filter.frequency.linearRampToValueAtTime(160, t + length);
    const level = this.ctx.createGain();
    level.gain.setValueAtTime(0.0001, t);
    level.gain.exponentialRampToValueAtTime(0.06, t + length / 2);
    level.gain.exponentialRampToValueAtTime(0.0001, t + length);
    source.connect(filter).connect(level);
    if (typeof this.ctx.createStereoPanner === 'function') {
      const pan = this.ctx.createStereoPanner();
      pan.pan.setValueAtTime(-0.8 * direction, t);
      pan.pan.linearRampToValueAtTime(0.8 * direction, t + length);
      level.connect(pan).connect(this.ambienceBus);
    } else {
      level.connect(this.ambienceBus);
    }
    source.start(t);
    source.stop(t + length + 0.1);
  }
}

/** The value of a line through `points` (sorted by time) at `time`, held flat past either end. */
export function valueAt(points: [number, number][], time: number): number {
  if (time <= points[0][0]) return points[0][1];
  for (let i = 1; i < points.length; i++) {
    const [t0, v0] = points[i - 1], [t1, v1] = points[i];
    if (time <= t1) return t1 === t0 ? v1 : v0 + ((v1 - v0) * (time - t0)) / (t1 - t0);
  }
  return points[points.length - 1][1];
}

type CueVoice = (engine: SoundEngine, t: number, out: AudioNode) => void;

const jitter = (value: number, spread: number) => value * (1 + (Math.random() - 0.5) * spread);

const CUES: Record<SoundCue, CueVoice> = {
  // ── Table ──
  shuffle: (e, t, out) => {
    // A riffle: card edges flicking past faster and faster, then the deck squared up.
    let at = t;
    for (let i = 0; i < 24; i++) {
      e.noiseBurst(at, out, { duration: 0.022, gain: jitter(0.16, 0.6), filter: 'bandpass', freq: jitter(3600, 0.4), q: 1.4 });
      at += 0.034 - i * 0.0009;
    }
    e.noiseBurst(at + 0.05, out, { duration: 0.12, gain: 0.22, filter: 'lowpass', freq: 900, freqEnd: 300 });
    e.noiseBurst(at + 0.2, out, { duration: 0.09, gain: 0.16, filter: 'lowpass', freq: 1100, freqEnd: 400 });
  },
  deal: (e, t, out) => {
    e.noiseBurst(t, out, { duration: 0.08, gain: jitter(0.22, 0.3), filter: 'bandpass', freq: 4200, freqEnd: 1600, q: 0.9, attack: 0.004 });
    e.noiseBurst(t + 0.075, out, { duration: 0.03, gain: 0.08, filter: 'lowpass', freq: 1400 });
  },
  coin: (e, t, out) => {
    const base = jitter(2900, 0.2);
    e.noiseBurst(t, out, { duration: 0.012, gain: 0.08, filter: 'highpass', freq: 5000 });
    e.ring(t, out, base, [1, 1.47, 2.09, 2.76], 0.07, 0.28);
    e.ring(t + jitter(0.055, 0.4), out, base * 1.06, [1, 1.47, 2.09], 0.03, 0.15);
  },
  fold: (e, t, out) => {
    e.noiseBurst(t, out, { duration: 0.24, gain: 0.14, filter: 'lowpass', freq: 1800, freqEnd: 350, attack: 0.03 });
    e.noiseBurst(t + 0.2, out, { duration: 0.05, gain: 0.08, filter: 'lowpass', freq: 700 });
  },
  reveal: (e, t, out) => {
    for (let i = 0; i < 3; i++) {
      e.noiseBurst(t + i * 0.07, out, { duration: 0.035, gain: 0.16, filter: 'bandpass', freq: 2600 + i * 300, q: 1.2 });
    }
  },
  svetlo: (e, t, out) => {
    [1568, 2093, 2637, 3136, 4186].forEach((freq, i) =>
      e.tone(t + i * 0.06, out, { freq, duration: 1.1, gain: 0.035, attack: 0.01 }));
    e.tone(t, out, { freq: 196, freqEnd: 392, type: 'triangle', duration: 0.9, gain: 0.05, attack: 0.25 });
  },
  turn: (e, t, out) => {
    e.ring(t, out, 784, [1, 2, 3.01], 0.09, 0.9);
    e.ring(t + 0.14, out, 1047, [1, 2, 3.01], 0.09, 1.1);
  },
  tick: (e, t, out) => {
    e.tone(t, out, { freq: 1250, duration: 0.05, gain: 0.07, attack: 0.001 });
    e.noiseBurst(t, out, { duration: 0.015, gain: 0.05, filter: 'highpass', freq: 3000 });
  },
  win: (e, t, out) => {
    [523, 659, 784, 1047, 1319].forEach((freq, i) =>
      e.tone(t + i * 0.09, out, { freq, type: 'triangle', duration: 0.7, gain: 0.08, attack: 0.008 }));
    for (let i = 0; i < 8; i++) {
      e.tone(t + 0.45 + i * 0.05, out, { freq: jitter(3500, 0.4), duration: 0.25, gain: 0.02 });
    }
  },
  svarka: (e, t, out) => {
    // A short brass-band "та-та-та-таа" on a major chord.
    const notes: [number, number, number][] = [[392, 0, 0.14], [392, 0.16, 0.14], [392, 0.32, 0.14], [523, 0.5, 0.9]];
    for (const [freq, at, duration] of notes) {
      e.tone(t + at, out, { freq, type: 'sawtooth', duration, gain: 0.05, attack: 0.02 });
      e.tone(t + at, out, { freq: freq * 1.26, type: 'sawtooth', duration, gain: 0.03, attack: 0.02 });
      e.tone(t + at, out, { freq: freq * 1.5, type: 'triangle', duration, gain: 0.04, attack: 0.02 });
    }
  },
  rocket: (e, t, out) => {
    e.tone(t, out, { freq: 700, freqEnd: 2600, duration: 0.5, gain: 0.03, attack: 0.05 });
    e.noiseBurst(t + 0.5, out, { duration: 0.35, gain: 0.25, filter: 'lowpass', freq: 2400, freqEnd: 300 });
    for (let i = 0; i < 6; i++) {
      e.noiseBurst(t + 0.6 + Math.random() * 0.4, out, { duration: 0.02, gain: 0.06, filter: 'highpass', freq: 4000 });
    }
  },
  thunder: (e, t, out) => {
    e.noiseBurst(t, out, { duration: 0.08, gain: 0.18, filter: 'highpass', freq: 2500 });
    e.noiseBurst(t + 0.05, out, { duration: 1.4, gain: 0.3, filter: 'lowpass', freq: 500, freqEnd: 70, attack: 0.03 });
  },
  seat: (e, t, out) => {
    e.tone(t, out, { freq: 190, freqEnd: 150, duration: 0.09, gain: 0.12, attack: 0.002 });
    e.noiseBurst(t, out, { duration: 0.05, gain: 0.07, filter: 'lowpass', freq: 900 });
  },
  chat: (e, t, out) => {
    e.tone(t, out, { freq: 620, freqEnd: 940, duration: 0.07, gain: 0.08, attack: 0.003 });
  },

  // ── Квартал scenes ──
  hop: (e, t, out) => {
    e.noiseBurst(t, out, { duration: 0.05, gain: 0.05, filter: 'lowpass', freq: 500 });
    e.tone(t + 0.01, out, { freq: jitter(330, 0.1), freqEnd: 520, type: 'triangle', duration: 0.08, gain: 0.025 });
  },
  land: (e, t, out) => {
    e.noiseBurst(t, out, { duration: 0.14, gain: 0.09, filter: 'lowpass', freq: 300 });
    e.noiseBurst(t + 0.02, out, { duration: 0.35, gain: 0.03, filter: 'bandpass', freq: 900, freqEnd: 500, attack: 0.03 });
  },
  'bike-bell': (e, t, out) => {
    e.ring(t, out, 2350, [1, 1.51, 2.27], 0.04, 0.6);
    e.ring(t + 0.17, out, 2350, [1, 1.51, 2.27], 0.035, 0.7);
  },
  meow: (e, t, out) => {
    const pitch = jitter(560, 0.2);
    e.voice(t, out, [pitch, pitch * 1.3, pitch * 0.85], [800, 1700, 900], 0.6, 0.18, 2);
  },
  'lamp-buzz': (e, t, out) => {
    e.tone(t, out, { freq: 100, type: 'sawtooth', duration: 0.09, gain: 0.012 });
  },
  'lamp-zap': (e, t, out) => {
    e.tone(t, out, { freq: 120, type: 'square', duration: 0.07, gain: 0.012 });
    e.noiseBurst(t, out, { duration: 0.05, gain: 0.025, filter: 'bandpass', freq: 3200, q: 2 });
  },
  gust: (e, t, out) => {
    e.noiseBurst(t, out, { duration: 2.2, gain: 0.06, filter: 'bandpass', freq: 380, freqEnd: 900, q: 0.8, attack: 0.7 });
    // Dry leaves scraping and tumbling along the pavement.
    for (let i = 0; i < 14; i++) {
      e.noiseBurst(t + 0.4 + Math.random() * 1.6, out, { duration: 0.03 + Math.random() * 0.05, gain: jitter(0.025, 0.8), filter: 'highpass', freq: 2500 + Math.random() * 2500 });
    }
  },
  bag: (e, t, out) => {
    // A puff of wind, and thin plastic crackling as it fills and tumbles away.
    e.noiseBurst(t, out, { duration: 1.2, gain: 0.04, filter: 'bandpass', freq: 500, freqEnd: 1100, q: 0.8, attack: 0.3 });
    for (let i = 0; i < 18; i++) {
      e.noiseBurst(t + 0.1 + Math.random() * 1.4, out, {
        duration: 0.015 + Math.random() * 0.03, gain: jitter(0.03, 0.8), filter: 'bandpass', freq: 3500 + Math.random() * 3000, q: 2,
      });
    }
  },
  owl: (e, t, out) => {
    // A tawny owl: a short "ху", a pause, then a long wavering "хууу-у-у".
    e.hoot(t, out, 400, 0.32, 0.05);
    e.hoot(t + 1.1, out, 395, 1.3, 0.06, true);
  },
  cuckoo: (e, t, out) => {
    // "Ку-ку", the second note a third lower, two to four times.
    const calls = 2 + Math.floor(Math.random() * 3);
    const high = jitter(690, 0.04);
    for (let i = 0; i < calls; i++) {
      const at = t + i * 0.85;
      e.hoot(at, out, high, 0.22, 0.05);
      e.hoot(at + 0.3, out, high * 0.84, 0.3, 0.045);
    }
  },
  'card-slap': (e, t, out) => {
    // A card brought down hard on a newspaper over wooden planks.
    e.noiseBurst(t, out, { duration: 0.05, gain: 0.16, filter: 'bandpass', freq: 1900, q: 0.8 });
    e.noiseBurst(t, out, { duration: 0.1, gain: 0.12, filter: 'lowpass', freq: 380 });
  },
  laugh: (e, t, out) => {
    // "Ха-ха-ха" falling away, and a second man joining in a little lower.
    const pitch = jitter(150, 0.15);
    for (let i = 0; i < 5; i++) {
      e.voice(t + i * 0.16, out, [pitch * (1.15 - i * 0.05), pitch * (1.1 - i * 0.05), pitch * (1 - i * 0.05)], [800, 820, 700], 0.11, 0.05, 1.5);
      e.noiseBurst(t + i * 0.16, out, { duration: 0.08, gain: 0.012, filter: 'bandpass', freq: 1500, q: 1 });
    }
    for (let i = 0; i < 3; i++) {
      e.voice(t + 0.3 + i * 0.2, out, [pitch * 0.8, pitch * 0.78, pitch * 0.72], [650, 700, 600], 0.12, 0.035, 1.5);
    }
  },
  'shooting-star': (e, t, out) => {
    e.tone(t, out, { freq: 3200, freqEnd: 1400, duration: 1.2, gain: 0.02, attack: 0.08 });
    [2637, 3136, 3951].forEach((freq, i) => e.tone(t + 0.1 + i * 0.12, out, { freq, duration: 0.6, gain: 0.012 }));
  },
};
