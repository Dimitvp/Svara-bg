import { dockerEnvironment } from './environment.docker';

/**
 * The local Docker stack (and the Playwright E2E suite that runs against it): a production
 * build in every other respect — same Dockerfile, same relative URLs through nginx — but it
 * must never report to the live analytics site. Built with `--configuration production,local`.
 */
export const environment = {
  ...dockerEnvironment,
  umamiWebsiteId: null as string | null,
} as const;
