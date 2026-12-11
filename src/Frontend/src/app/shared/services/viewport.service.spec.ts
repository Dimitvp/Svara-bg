import { TestBed } from '@angular/core/testing';
import { ViewportService } from './viewport.service';

/** A matchMedia whose answers the test sets, and whose change listeners it can fire. */
function fakeMatchMedia(matching: Set<string>) {
  const listeners = new Map<string, () => void>();
  const matchMedia = (query: string) => ({
    get matches() { return matching.has(query); },
    addEventListener: (_: string, listener: () => void) => listeners.set(query, listener),
    removeEventListener: () => listeners.delete(query),
  });
  const fire = () => listeners.forEach(listener => listener());
  return { matchMedia, fire };
}

describe('ViewportService', () => {
  const originalMatchMedia = window.matchMedia;
  afterEach(() => { window.matchMedia = originalMatchMedia; });

  function create(matching: Set<string>) {
    const fake = fakeMatchMedia(matching);
    window.matchMedia = fake.matchMedia as unknown as typeof window.matchMedia;
    TestBed.resetTestingModule();
    return { service: TestBed.inject(ViewportService), fire: fake.fire };
  }

  it('is desktop when neither phone query matches', () => {
    expect(create(new Set()).service.mode()).toBe('desktop');
  });

  it('is a portrait phone', () => {
    const { service } = create(new Set([ViewportService.PHONE_PORTRAIT_QUERY]));
    expect(service.mode()).toBe('phone-portrait');
    expect(service.isPhonePortrait()).toBe(true);
  });

  it('is a landscape phone', () => {
    const { service } = create(new Set([ViewportService.PHONE_LANDSCAPE_QUERY]));
    expect(service.mode()).toBe('phone-landscape');
    expect(service.isPhonePortrait()).toBe(false);
  });

  it('follows the phone being turned', () => {
    const matching = new Set([ViewportService.PHONE_PORTRAIT_QUERY]);
    const { service, fire } = create(matching);

    matching.delete(ViewportService.PHONE_PORTRAIT_QUERY);
    matching.add(ViewportService.PHONE_LANDSCAPE_QUERY);
    fire();

    expect(service.mode()).toBe('phone-landscape');
  });
});
