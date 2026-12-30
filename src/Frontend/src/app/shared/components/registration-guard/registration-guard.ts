import { Component, DestroyRef, ElementRef, OnDestroy, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { environment } from '../../../../environments/environment';
import { TurnstileApi, loadTurnstile } from '../../utils/turnstile.util';

interface RegistrationForm {
  formToken: string;
  turnstileSiteKey: string | null;
}

/** Sent along with a form so Identity can tell a person from a bot. */
export interface RegistrationProof {
  formToken: string | null;
  turnstileToken: string | null;
  website: string;
}

/**
 * The bot checks of a form that makes Identity send email (registration, contact): a form token
 * (when the form opened), a honeypot field
 * people never see, and the Cloudflare Turnstile widget when Identity has it switched on.
 * The host form reads `proof()` on submit and calls `reset()` after a failed attempt, because
 * a Turnstile token is single-use.
 */
@Component({
  selector: 'app-registration-guard',
  templateUrl: './registration-guard.html',
  styleUrl: './registration-guard.scss',
})
export class RegistrationGuardComponent implements OnInit, OnDestroy {
  private readonly http       = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly widgetHost = viewChild.required<ElementRef<HTMLElement>>('widget');

  private readonly formToken      = signal<string | null>(null);
  private readonly siteKey        = signal<string | null>(null);
  private readonly turnstileToken = signal<string | null>(null);
  private turnstile: TurnstileApi | null = null;
  private widgetId: string | null = null;

  readonly honeypot = signal('');
  readonly error    = signal<string | null>(null);
  readonly ready    = computed(() => !!this.formToken() && (!this.siteKey() || !!this.turnstileToken()));

  ngOnInit(): void {
    this.http.get<RegistrationForm>(`${environment.identityUrl}/users/register/form`)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: form => {
          this.formToken.set(form.formToken);
          this.siteKey.set(form.turnstileSiteKey);
          if (form.turnstileSiteKey) void this.renderWidget(form.turnstileSiteKey);
        },
        error: () => this.error.set('Формата не се зареди. Опресни страницата.'),
      });
  }

  ngOnDestroy(): void {
    if (this.widgetId) this.turnstile?.remove(this.widgetId);
  }

  proof(): RegistrationProof {
    return {
      formToken:      this.formToken(),
      turnstileToken: this.turnstileToken(),
      website:        this.honeypot(),
    };
  }

  reset(): void {
    this.turnstileToken.set(null);
    if (this.widgetId) this.turnstile?.reset(this.widgetId);
  }

  onHoneypotInput(event: Event): void {
    this.honeypot.set((event.target as HTMLInputElement).value);
  }

  private async renderWidget(siteKey: string): Promise<void> {
    try {
      this.turnstile = await loadTurnstile();
      this.widgetId  = this.turnstile.render(this.widgetHost().nativeElement, {
        sitekey: siteKey,
        callback: token => {
          this.error.set(null);
          this.turnstileToken.set(token);
        },
        'expired-callback': () => this.turnstileToken.set(null),
        'error-callback':   () => this.error.set('Проверката за робот не успя. Опресни страницата и опитай отново.'),
      });
    } catch {
      this.error.set('Проверката за робот не се зареди. Изключи блокера на реклами за svara.bg и опресни страницата.');
    }
  }
}
