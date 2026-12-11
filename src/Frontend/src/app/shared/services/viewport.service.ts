import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';

export type LayoutMode = 'desktop' | 'phone-landscape' | 'phone-portrait';

/**
 * Which layout the window calls for. The same two media queries are the SCSS mixins in
 * styles/_breakpoints.scss; change them together.
 */
@Injectable({ providedIn: 'root' })
export class ViewportService {
  static readonly PHONE_PORTRAIT_QUERY  = '(orientation: portrait) and (max-width: 899px)';
  static readonly PHONE_LANDSCAPE_QUERY = '(orientation: landscape) and (max-height: 500px)';

  private readonly portraitQuery  = window.matchMedia(ViewportService.PHONE_PORTRAIT_QUERY);
  private readonly landscapeQuery = window.matchMedia(ViewportService.PHONE_LANDSCAPE_QUERY);

  private readonly _mode = signal<LayoutMode>(this.resolveMode());
  readonly mode            = this._mode.asReadonly();
  readonly isPhonePortrait = computed(() => this._mode() === 'phone-portrait');

  constructor() {
    const onChange = () => this._mode.set(this.resolveMode());
    this.portraitQuery.addEventListener('change', onChange);
    this.landscapeQuery.addEventListener('change', onChange);
    inject(DestroyRef).onDestroy(() => {
      this.portraitQuery.removeEventListener('change', onChange);
      this.landscapeQuery.removeEventListener('change', onChange);
    });
  }

  private resolveMode(): LayoutMode {
    if (this.portraitQuery.matches)  return 'phone-portrait';
    if (this.landscapeQuery.matches) return 'phone-landscape';
    return 'desktop';
  }
}
