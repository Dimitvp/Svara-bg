import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';
import { loadAnalytics } from './app/shared/utils/analytics.util';

loadAnalytics();

bootstrapApplication(App, appConfig)
  .catch((err) => console.error(err));
