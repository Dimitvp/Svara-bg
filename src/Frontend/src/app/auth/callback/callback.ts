import { Component, OnInit, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../auth.service';

@Component({
  selector: 'app-callback',
  template: `
    <div class="callback-wrap">
      <p>{{ message() }}</p>
    </div>
  `,
  styles: [`
    .callback-wrap {
      display: flex;
      align-items: center;
      justify-content: center;
      height: 100dvh;
      color: var(--svara-karta);
      font-family: var(--font-body);
    }
  `],
})
export class CallbackComponent implements OnInit {
  readonly message = signal('Влизане…');

  constructor(
    private readonly route:  ActivatedRoute,
    private readonly router: Router,
    private readonly auth:   AuthService,
  ) {}

  ngOnInit(): void {
    const params = this.route.snapshot.queryParamMap;
    const code   = params.get('code');
    const state  = params.get('state');
    const error  = params.get('error');

    if (error) {
      this.message.set('Грешка при влизане. Опитай отново.');
      setTimeout(() => this.router.navigate(['/login'], { queryParams: { authError: '1' }, replaceUrl: true }), 2000);
      return;
    }

    if (!code || !state) {
      this.router.navigate(['/login'], { replaceUrl: true });
      return;
    }

    this.auth.exchangeCode(code, state)
      // replaceUrl: true — this callback URL carries a one-time code; without this,
      // pressing Back (or reloading this page from history) resubmits the already-used
      // code and the token exchange fails with a 400 the user never sees an explanation for.
      .then(() => this.router.navigate(['/lobby'], { replaceUrl: true }))
      .catch(() => {
        this.message.set('Неуспешно влизане. Опитай отново.');
        setTimeout(() => this.router.navigate(['/login'], { queryParams: { authError: '1' }, replaceUrl: true }), 2000);
      });
  }
}
