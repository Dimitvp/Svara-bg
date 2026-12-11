import { ApplicationConfig, ErrorHandler, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { RouteReuseStrategy, provideRouter, withComponentInputBinding, withInMemoryScrolling, withNavigationErrorHandler } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';

import { routes } from './app.routes';
import { authInterceptor } from './auth/auth.interceptor';
import { AppReuseStrategy } from './app.reuse-strategy';
import { reloadOnceForChunkError } from './shared/utils/chunk-reload.util';
import { InstallPromptService } from './shared/services/install-prompt.service';

/** Lazy modules loaded outside the router (e.g. the table's PixiJS renderer) end up here. */
class ChunkReloadErrorHandler extends ErrorHandler {
  override handleError(error: unknown): void {
    if (!reloadOnceForChunkError(error)) super.handleError(error);
  }
}

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withInMemoryScrolling({ anchorScrolling: 'enabled', scrollPositionRestoration: 'top' }),
      // A lazy route's chunk failed: reload straight into the page the player was opening.
      withNavigationErrorHandler(e => { reloadOnceForChunkError(e.error, e.url); }),
    ),
    provideHttpClient(withInterceptors([authInterceptor])),
    { provide: RouteReuseStrategy, useClass: AppReuseStrategy },
    { provide: ErrorHandler, useClass: ChunkReloadErrorHandler },
    // The browser's install prompt can come before any page asks for it: listen from the start.
    provideAppInitializer(() => { inject(InstallPromptService); }),
  ],
};
