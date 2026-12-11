import { dockerEnvironment } from './environment.docker';

export const environment = {
  ...dockerEnvironment,
  // Self-hosted, cookieless Umami on analytics.svara.bg. Only the production site reports.
  umamiWebsiteId: '9f6aed6d-4ec7-4e72-8139-e54e2a5438cd' as string | null,
} as const;
