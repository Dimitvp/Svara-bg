import { Injectable, signal } from '@angular/core';

/** Chrome's install prompt event; not in the DOM typings. */
interface BeforeInstallPromptEvent extends Event {
  prompt(): Promise<void>;
}

/**
 * Whether the site can be installed as an app, and installing it. Chrome and the other Chromium
 * browsers offer their own prompt once (beforeinstallprompt), which is kept for a button to show.
 * Safari on iOS has no prompt: the player adds the site from the Share menu. Created at startup
 * (see app.config.ts), because the event can fire before any page asks for it.
 */
@Injectable({ providedIn: 'root' })
export class InstallPromptService {
  private deferredPrompt: BeforeInstallPromptEvent | null = null;

  private readonly _canPrompt = signal(false);
  /** The browser's own install prompt is ready. */
  readonly canPrompt = this._canPrompt.asReadonly();

  /** Already running as an installed app. */
  readonly isInstalled = window.matchMedia('(display-mode: standalone)').matches
    || (navigator as Navigator & { standalone?: boolean }).standalone === true;

  /** iOS: no prompt, only "Share, Add to Home Screen". */
  readonly isIos = /iPhone|iPad|iPod/.test(navigator.userAgent);

  constructor() {
    window.addEventListener('beforeinstallprompt', event => {
      event.preventDefault();
      this.deferredPrompt = event as BeforeInstallPromptEvent;
      this._canPrompt.set(true);
    });
    window.addEventListener('appinstalled', () => this.forgetPrompt());
  }

  /** Shows the browser's install prompt. It can be shown only once. */
  async install(): Promise<void> {
    const prompt = this.deferredPrompt;
    if (!prompt) return;
    this.forgetPrompt();
    await prompt.prompt();
  }

  private forgetPrompt(): void {
    this.deferredPrompt = null;
    this._canPrompt.set(false);
  }
}
