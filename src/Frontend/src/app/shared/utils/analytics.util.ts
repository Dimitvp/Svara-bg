import { environment } from '../../../environments/environment';

const UMAMI_SCRIPT_URL = 'https://analytics.svara.bg/script.js';

/**
 * Adds the self-hosted Umami tracker, but only when this build's environment names a website to
 * report to — development builds, tests and the local Docker stack inject nothing at all.
 */
export function loadAnalytics(websiteId: string | null = environment.umamiWebsiteId): void {
  if (!websiteId) return;
  const script = document.createElement('script');
  script.defer = true;
  script.src   = UMAMI_SCRIPT_URL;
  script.setAttribute('data-website-id', websiteId);
  document.head.appendChild(script);
}
