import { TestBed } from '@angular/core/testing';
import { WeatherService } from './weather.service';

describe('WeatherService', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    localStorage.removeItem('storm-preview');
  });

  function create() {
    TestBed.resetTestingModule();
    return TestBed.inject(WeatherService);
  }

  it('starts in clear weather, with the first storm a minute or two away', () => {
    const weather = create();
    vi.advanceTimersByTime(59_000);
    expect(weather.storm()).toBeNull();
    vi.advanceTimersByTime(61_000);
    expect(weather.storm()).not.toBeNull();
  });

  it('brings a storm that clears again after its duration', () => {
    localStorage.setItem('storm-preview', '1');
    const weather = create();
    vi.advanceTimersByTime(5_000);
    const storm = weather.storm();
    expect(storm).not.toBeNull();

    vi.advanceTimersByTime(storm!.plan.duration * 1000);
    expect(weather.storm()).toBeNull();
  });
});
