import { TestBed } from '@angular/core/testing';
import { SoundService } from './sound.service';

describe('SoundService', () => {
  afterEach(() => localStorage.removeItem('sound-enabled'));

  function create() {
    TestBed.resetTestingModule();
    return TestBed.inject(SoundService);
  }

  it('is on until the player turns it off', () => {
    expect(create().enabled()).toBe(true);
  });

  it('remembers the choice on this device', () => {
    create().toggle();
    expect(create().enabled()).toBe(false);
  });

  it('turns back on', () => {
    const sound = create();
    sound.toggle();
    sound.toggle();
    expect(sound.enabled()).toBe(true);
    expect(localStorage.getItem('sound-enabled')).toBe('on');
  });

  it('stays silent where the browser has no Web Audio', () => {
    const sound = create();
    expect(() => {
      document.dispatchEvent(new Event('pointerdown'));
      sound.play('deal');
      sound.attachScene('lobby', document.createElementNS('http://www.w3.org/2000/svg', 'svg'))();
    }).not.toThrow();
  });
});
