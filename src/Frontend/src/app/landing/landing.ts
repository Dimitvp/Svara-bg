import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../auth/auth.service';
import { ToastService } from '../shared/services/toast.service';

@Component({
  selector: 'app-landing',
  imports: [RouterLink],
  templateUrl: './landing.html',
  styleUrl: './landing.scss',
})
export class LandingComponent {
  private readonly auth   = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toast  = inject(ToastService);

  readonly startingGuestSession = signal(false);

  async playNow(): Promise<void> {
    if (this.startingGuestSession()) return;
    this.startingGuestSession.set(true);
    try {
      await this.auth.startGuestSession();
      await this.router.navigateByUrl('/lobby');
    } catch {
      this.toast.error('Грешка при стартиране на играта. Опитай отново.');
    } finally {
      this.startingGuestSession.set(false);
    }
  }
}
