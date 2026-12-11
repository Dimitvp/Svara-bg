import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { SoundService } from '../../services/sound.service';

/** The speaker button that turns the site's sound on and off. */
@Component({
  selector: 'app-sound-toggle',
  template: `
    <button type="button" class="sound-toggle" (click)="sound.toggle()"
            [attr.aria-pressed]="sound.enabled()"
            [attr.aria-label]="sound.enabled() ? 'Спри звука' : 'Пусни звука'"
            [title]="sound.enabled() ? 'Звук: вкл' : 'Звук: изкл'">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"
           stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
        <path d="M11 5 6 9H3v6h3l5 4z" />
        @if (sound.enabled()) {
          <path d="M15.5 8.5a5 5 0 0 1 0 7" />
          <path d="M18.5 5.5a9 9 0 0 1 0 13" />
        } @else {
          <path d="m16 9 6 6" />
          <path d="m22 9-6 6" />
        }
      </svg>
    </button>
  `,
  styles: `
    :host { display: inline-flex; }

    .sound-toggle {
      display: flex;
      align-items: center;
      justify-content: center;
      min-width: 36px;
      min-height: 36px;
      padding: 0.25rem;
      background: transparent;
      border: none;
      border-radius: var(--radius-sm);
      color: var(--text-2);
      cursor: pointer;
      transition: color 0.15s, background 0.15s;

      &:hover { color: var(--svara-mastilo); background: var(--concrete-2); }
      &[aria-pressed='false'] { color: var(--text-3); }

      svg { width: 20px; height: 20px; }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SoundToggleComponent {
  readonly sound = inject(SoundService);
}
