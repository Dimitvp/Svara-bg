import { DestroyRef, Injectable, effect, inject, signal, untracked } from '@angular/core';
import type { SoundEngine } from '../sound/sound-engine';
import { SceneMotionService } from './scene-motion.service';
import { WeatherService, stormElapsed } from './weather.service';
import type { SoundCue } from '../sound/sound-cues';

export type { SoundCue } from '../sound/sound-cues';
export type SoundScene = 'lobby' | 'table';

export interface PlayOptions {
  /** Seconds from now. */
  delay?: number;
  /** Stereo position, -1 (left) … 1 (right). */
  pan?: number;
}

const STORAGE_KEY = 'sound-enabled';
const UNLOCK_EVENTS = ['pointerdown', 'keydown', 'touchend'] as const;

interface SceneAttachment { scene: SoundScene; svg: SVGSVGElement; }

/**
 * The site's sound: the night ambience behind the квартал scenes and the table's effects.
 * The choice (on by default) is kept on this device.
 *
 * Browsers only let a page make sound after the player has interacted with it. The audio context
 * is created when the page opens: a browser that already trusts the site (its autoplay setting, or
 * how much the player has used it) lets it run at once; elsewhere it waits, suspended, for the
 * first click or key press. The synthesiser itself (no audio files, every sound is generated) is a
 * lazy chunk loaded when the context runs, keeping it out of the initial bundle.
 */
@Injectable({ providedIn: 'root' })
export class SoundService {
  private readonly _enabled = signal(readEnabled());
  readonly enabled = this._enabled.asReadonly();

  private context: AudioContext | null = null;
  private engine: SoundEngine | null = null;
  private loading: Promise<void> | null = null;
  private readonly scenes: SceneAttachment[] = [];
  /** Where talk is heard from (a bench in the scene); the latest wins. */
  private readonly chatter: number[] = [];
  private readonly weather = inject(WeatherService);
  private readonly motion = inject(SceneMotionService);

  constructor() {
    const unlock = () => { if (this._enabled()) this.start(); };
    UNLOCK_EVENTS.forEach(type => document.addEventListener(type, unlock, { capture: true, passive: true }));
    const onVisibility = () => this.engine?.setAmbienceAudible(!document.hidden);
    document.addEventListener('visibilitychange', onVisibility);
    if (this._enabled()) this.startIfAllowed();

    effect(() => {
      this.weather.storm();
      this.motion.mode();
      untracked(() => this.applyStorm());
    });

    inject(DestroyRef).onDestroy(() => {
      UNLOCK_EVENTS.forEach(type => document.removeEventListener(type, unlock, { capture: true }));
      document.removeEventListener('visibilitychange', onVisibility);
      this.engine?.dispose();
      this.context?.close().catch(() => {});
    });
  }

  toggle(): void {
    const enabled = !this._enabled();
    this._enabled.set(enabled);
    try { localStorage.setItem(STORAGE_KEY, enabled ? 'on' : 'off'); } catch { /* storage blocked: kept for this visit only */ }

    if (enabled) {
      // The toggle is itself a click, so the context may start; a soft pop confirms it.
      // The audio clock stood still while off: a storm going on is picked up again where it is now.
      this.start().then(() => { this.applyStorm(); this.play('chat'); });
    } else {
      this.engine?.setMuted(true);
      this.context?.suspend().catch(() => {});
    }
  }

  /** Plays a one-off effect. Dropped while sound is off or before the first interaction. */
  play(cue: SoundCue, options: PlayOptions = {}): void {
    if (!this._enabled() || !this.engine) return;
    this.engine.play(cue, options.delay ?? 0, options.pan ?? 0);
  }

  /**
   * Starts the ambience of a scene and voices its moving elements. The latest scene on screen
   * wins; the returned function hands back to the previous one.
   */
  attachScene(scene: SoundScene, svg: SVGSVGElement): () => void {
    const attachment: SceneAttachment = { scene, svg };
    this.scenes.push(attachment);
    this.applyScene();
    return () => {
      const index = this.scenes.indexOf(attachment);
      if (index >= 0) this.scenes.splice(index, 1);
      this.applyScene();
    };
  }

  /** The bench players' talk, from `pan` (-1 … 1); the returned function stops it. */
  attachChatter(pan: number): () => void {
    this.chatter.push(pan);
    this.applyChatter();
    return () => {
      const index = this.chatter.indexOf(pan);
      if (index >= 0) this.chatter.splice(index, 1);
      this.applyChatter();
    };
  }

  /**
   * Sounds at once where the browser allows it: after a click elsewhere in the app (e.g. "Играй
   * сега"), or on a fresh load in a browser that trusts the site. Otherwise the context stays
   * suspended until the first interaction resumes it.
   */
  private startIfAllowed(): void {
    if (typeof AudioContext === 'undefined') return;
    this.context = new AudioContext();
    if (navigator.userActivation?.hasBeenActive) {
      this.start();
      return;
    }
    this.context.addEventListener('statechange', () => {
      if (this.context?.state === 'running' && this._enabled()) this.start();
    }, { once: true });
  }

  private start(): Promise<void> {
    if (typeof AudioContext === 'undefined') return Promise.resolve();
    // Resumed inside the gesture itself: Safari refuses to start it any later.
    this.context ??= new AudioContext();
    const resumed = this.context.resume().catch(() => {});
    this.engine?.setMuted(false);

    this.loading ??= import('../sound/sound-engine')
      .then(({ SoundEngine }) => {
        this.engine = new SoundEngine(this.context!);
        this.engine.setAmbienceAudible(!document.hidden);
        this.applyScene();
        this.applyStorm();
        this.applyChatter();
      })
      .catch(() => { this.loading = null; /* offline: try again on the next interaction */ });
    return Promise.all([resumed, this.loading]).then(() => {});
  }

  private applyScene(): void {
    const top = this.scenes.at(-1) ?? null;
    this.engine?.setScene(top?.scene ?? null, top?.svg ?? null);
  }

  private applyChatter(): void {
    this.engine?.setChatter(this.chatter.at(-1) ?? null);
  }

  /** The storm is heard only where it can be seen: not over a still scene. */
  private applyStorm(): void {
    const storm = this.weather.storm();
    if (storm && this.motion.mode() !== 'off') this.engine?.storm(storm.plan, stormElapsed(storm), this.weather.season.precipitation);
    else this.engine?.stopStorm();
  }
}

function readEnabled(): boolean {
  try {
    return localStorage.getItem(STORAGE_KEY) !== 'off';
  } catch {
    return true;
  }
}
