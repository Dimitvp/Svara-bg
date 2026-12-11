import { describe, it, expect, afterEach } from 'vitest';
import { loadAnalytics } from './analytics.util';

describe('loadAnalytics', () => {
  const tracker = () => document.head.querySelector('script[src="https://analytics.svara.bg/script.js"]');

  afterEach(() => tracker()?.remove());

  it('injects nothing when the environment has no website id', () => {
    loadAnalytics(null);
    expect(tracker()).toBeNull();
  });

  it('injects nothing in the test build (development environment)', () => {
    loadAnalytics();
    expect(tracker()).toBeNull();
  });

  it('injects the deferred Umami script tagged with the website id', () => {
    loadAnalytics('site-id');
    const script = tracker() as HTMLScriptElement | null;
    expect(script).not.toBeNull();
    expect(script!.defer).toBe(true);
    expect(script!.getAttribute('data-website-id')).toBe('site-id');
  });
});
