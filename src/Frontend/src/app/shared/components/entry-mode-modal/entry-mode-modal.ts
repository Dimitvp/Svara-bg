import { Component, Input, Output, EventEmitter } from '@angular/core';

export type EntryMode = 'play' | 'watch';

@Component({
  selector: 'app-entry-mode-modal',
  standalone: true,
  template: `
    <div class="entry-modal-overlay" (click)="onOverlayClick($event)">
      <div class="entry-modal">
        <h3 class="entry-modal__title">{{ tableName }}</h3>
        <p class="entry-modal__sub">Как искаш да влезеш?</p>
        <div class="entry-modal__actions">
          <button class="btn btn--primary" (click)="select('play')">♠ Играй</button>
          @if (allowKibik) {
            <button class="btn btn--ghost" (click)="select('watch')">👁 Гледай (Кибик)</button>
          }
        </div>
        <button class="entry-modal__close" (click)="cancel()">✕</button>
      </div>
    </div>
  `,
  styles: [`
    .entry-modal-overlay {
      position: fixed; inset: 0; background: rgba(0,0,0,.65);
      display: flex; align-items: center; justify-content: center; z-index: 1000;
    }
    .entry-modal {
      background: #1a1a2e; border: 1px solid #444; border-radius: 12px;
      padding: 2rem 2.5rem; min-width: 280px; text-align: center; position: relative;
    }
    .entry-modal__title { margin: 0 0 .25rem; font-size: 1.2rem; color: #e8c86a; }
    .entry-modal__sub   { margin: 0 0 1.5rem; color: #aaa; font-size: .9rem; }
    .entry-modal__actions { display: flex; gap: 1rem; justify-content: center; flex-wrap: wrap; }
    .entry-modal__close {
      position: absolute; top: .5rem; right: .75rem;
      background: none; border: none; color: #888; font-size: 1.1rem; cursor: pointer;
    }
    .btn { padding: .6rem 1.4rem; border-radius: 8px; font-size: .95rem; cursor: pointer; border: none; }
    .btn--primary { background: #e8c86a; color: #111; font-weight: 700; }
    .btn--ghost   { background: transparent; color: #e8c86a; border: 1px solid #e8c86a; }
    .btn--primary:hover { background: #d4b45a; }
    .btn--ghost:hover   { background: rgba(232,200,106,.1); }
  `],
})
export class EntryModeModalComponent {
  @Input() tableName  = '';
  @Input() allowKibik = true;
  @Output() modeSelected = new EventEmitter<EntryMode>();
  @Output() cancelled    = new EventEmitter<void>();

  select(mode: EntryMode): void {
    this.modeSelected.emit(mode);
  }

  cancel(): void {
    this.cancelled.emit();
  }

  onOverlayClick(event: MouseEvent): void {
    if ((event.target as HTMLElement).classList.contains('entry-modal-overlay')) {
      this.cancel();
    }
  }
}
