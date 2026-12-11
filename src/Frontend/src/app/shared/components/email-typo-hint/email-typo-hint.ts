import { Component, computed, input, output } from '@angular/core';
import { suggestEmailCorrection } from '../../utils/email-typo.util';

/** "Did you mean …@gmail.com?" under an email field; clicking it applies the correction. */
@Component({
  selector: 'app-email-typo-hint',
  template: `
    @if (suggestion(); as corrected) {
      <button type="button" class="hint" (click)="accept.emit(corrected)">
        Може би имаше предвид <strong>{{ corrected }}</strong>?
      </button>
    }
  `,
  styles: `
    .hint {
      background: none;
      border: none;
      padding: 0;
      text-align: left;
      font-family: var(--font-body);
      font-size: 0.8rem;
      color: var(--svara-chechak);
      cursor: pointer;
    }
    .hint:hover strong { text-decoration: underline; }
  `,
})
export class EmailTypoHintComponent {
  readonly email  = input<string | null>('');
  readonly accept = output<string>();

  readonly suggestion = computed(() => suggestEmailCorrection(this.email() ?? ''));
}
