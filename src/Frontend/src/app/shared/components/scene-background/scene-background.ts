import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { SceneMotionService } from '../../services/scene-motion.service';
import { SoundService } from '../../services/sound.service';
import { WeatherService, stormElapsed } from '../../services/weather.service';
import { StormOverlay } from '../../weather/storm-overlay';
import { SceneTrees, TREE_SPOTS } from '../../weather/scene-trees';
import { SceneMoon } from '../../weather/scene-moon';
import { BIN_SPOTS, SceneBin } from '../../weather/scene-bin';
import { BENCH_SPOTS, SceneBench } from '../../weather/scene-bench';
import { SceneSnow } from '../../weather/scene-snow';
import { putOnChristmasHat } from '../../weather/scene-hat';

export type SceneName = 'lobby' | 'table';

// One request per scene for the whole session, however many pages or kibik slots show it.
const sceneCache = new Map<SceneName, Promise<string>>();

/**
 * An animated квартал scene (assets/backgrounds/*-scene.svg) filling its host. The SVG is put
 * inline rather than in an <img> so the player's motion setting and the tab's visibility can
 * switch its animations through classes on the <svg> root, and its sounds can follow them.
 */
@Component({
  selector: 'app-scene-background',
  template: '',
  styleUrl: './scene-background.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
})
export class SceneBackgroundComponent {
  readonly scene = input.required<SceneName>();

  private readonly http = inject(HttpClient);
  private readonly host: HTMLElement = inject(ElementRef).nativeElement;
  private readonly motion = inject(SceneMotionService);
  private readonly sound = inject(SoundService);
  private readonly weather = inject(WeatherService);
  private readonly svg = signal<SVGSVGElement | null>(null);
  /** One per scene: it draws its layers into the <svg> the first time a storm comes. */
  private readonly stormOverlay = computed(() => {
    const svg = this.svg();
    return svg ? new StormOverlay(svg) : null;
  });

  constructor() {
    effect(() => {
      const scene = this.scene();
      this.load(scene).then(markup => {
        if (scene !== this.scene()) return;
        // Our own static asset, not user content, so it goes in as-is.
        this.host.innerHTML = markup;
        this.svg.set(this.host.querySelector('svg'));
      }).catch(() => { /* no scene: the page's plain background shows instead */ });
    });

    effect(() => {
      const svg = this.svg();
      if (!svg) return;
      const mode = this.motion.mode();
      svg.classList.toggle('scene--full', mode === 'on');
      svg.classList.toggle('scene--static', mode === 'off');
      svg.classList.toggle('scene--paused', this.motion.hidden());
    });

    // The scene's night ambience, and the sounds of its moving elements.
    effect(onCleanup => {
      const svg = this.svg();
      if (svg) onCleanup(this.sound.attachScene(untracked(this.scene), svg));
    });

    // A passing storm. Not in a still scene; without flashes where the device asks for less motion.
    effect(onCleanup => {
      const overlay = this.stormOverlay();
      const storm = this.weather.storm();
      const mode = this.motion.mode();
      if (!overlay || !storm || mode === 'off') return;
      const flashes = mode === 'on' || !matchMedia('(prefers-reduced-motion: reduce)').matches;
      overlay.play(storm.plan, stormElapsed(storm), { flashes, precipitation: this.weather.season.precipitation });
      onCleanup(() => overlay.stop());
    });

    // Winter: snow lying on the roofs, balconies, bushes, lamps and pavement, and a few flakes in the
    // air. Before the bin, the bench and the trees, so they stand on the snowy pavement, not under it.
    effect(onCleanup => {
      const svg = this.svg();
      if (!svg) return;
      const snow = new SceneSnow(svg, this.weather.season, this.motion.mode() !== 'off');
      onCleanup(() => snow.remove());
    });

    // Чечак in a Christmas hat through December and January.
    effect(onCleanup => {
      const svg = this.svg();
      if (svg && this.weather.season.christmas) onCleanup(putOnChristmasHat(svg));
    });

    // The overflowing bin on the pavement, and a plastic bag the wind now and then rolls away.
    effect(onCleanup => {
      const svg = this.svg();
      const spot = BIN_SPOTS[untracked(this.scene)];
      if (!svg || !spot) return;
      const bin = new SceneBin(svg, spot, {
        moving: this.motion.mode() !== 'off',
        onBagBlown: pan => this.sound.play('bag', { pan }),
        snow: this.weather.season.snowCover,
      });
      onCleanup(() => bin.remove());
    });

    // Players at a bench under the dying lamp: talk, a card slapped down now and then, laughter.
    effect(onCleanup => {
      const svg = this.svg();
      const spot = BENCH_SPOTS[untracked(this.scene)];
      if (!svg || !spot) return;
      const bench = new SceneBench(svg, spot, {
        moving: this.motion.mode() !== 'off',
        onCardSlap: pan => this.sound.play('card-slap', { pan }),
        onLaugh: pan => this.sound.play('laugh', { pan }),
        snow: this.weather.season.snowCover,
      });
      const stopChatter = this.sound.attachChatter(bench.pan);
      onCleanup(() => { bench.remove(); stopChatter(); });
    });

    // The moon crossing the sky, on its own slow clock.
    effect(onCleanup => {
      const svg = this.svg();
      if (!svg) return;
      const moon = new SceneMoon(svg, this.motion.mode() !== 'off');
      onCleanup(() => moon.remove());
    });

    // Street trees dressed for the season, with leaves blowing down the street in autumn.
    effect(onCleanup => {
      const svg = this.svg();
      const spots = TREE_SPOTS[untracked(this.scene)];
      if (!svg || !spots) return;
      const trees = new SceneTrees(svg, spots, this.weather.season, {
        moving: this.motion.mode() !== 'off',
        onGust: pan => this.sound.play('gust', { pan }),
      });
      onCleanup(() => trees.remove());
    });
  }

  private load(scene: SceneName): Promise<string> {
    let markup = sceneCache.get(scene);
    if (!markup) {
      markup = firstValueFrom(this.http.get(`assets/backgrounds/${scene}-scene.svg`, { responseType: 'text' }));
      markup.catch(() => sceneCache.delete(scene));
      sceneCache.set(scene, markup);
    }
    return markup;
  }
}
