import { Component, computed, inject, signal } from '@angular/core';
import { InstallPromptService } from '../../services/install-prompt.service';

const DISMISSED_KEY = 'install-banner-dismissed';

/**
 * Offers a phone player to install the site as an app (full screen, no browser bars): the
 * browser's own prompt where there is one, the Share-menu steps on iOS. Not shown on a desktop,
 * inside the installed app, or once closed on this device.
 */
@Component({
  selector: 'app-install-app-banner',
  templateUrl: './install-app-banner.html',
  styleUrl: './install-app-banner.scss',
})
export class InstallAppBannerComponent {
  readonly installer = inject(InstallPromptService);

  private readonly isPhone   = window.matchMedia('(pointer: coarse)').matches;
  private readonly dismissed = signal(readDismissed());

  readonly visible = computed(() =>
    this.isPhone && !this.installer.isInstalled && !this.dismissed()
    && (this.installer.canPrompt() || this.installer.isIos));

  dismiss(): void {
    this.dismissed.set(true);
    try { localStorage.setItem(DISMISSED_KEY, '1'); } catch { /* storage blocked: closed for this visit only */ }
  }
}

function readDismissed(): boolean {
  try { return localStorage.getItem(DISMISSED_KEY) === '1'; } catch { return false; }
}
