import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { QuickPlayService } from '../services/quick-play.service';
import { ToastService } from '../shared/services/toast.service';

@Component({
  selector: 'app-landing',
  imports: [RouterLink],
  templateUrl: './landing.html',
  styleUrl: './landing.scss',
})
export class LandingComponent {
  private readonly quickPlay = inject(QuickPlayService);
  private readonly toast     = inject(ToastService);

  readonly startingGuestSession = signal(false);

  async playNow(): Promise<void> {
    if (this.startingGuestSession()) return;
    this.startingGuestSession.set(true);
    try {
      await this.quickPlay.start();
    } catch {
      this.toast.error('Грешка при стартиране на играта. Опитай отново.');
    } finally {
      this.startingGuestSession.set(false);
    }
  }
}
