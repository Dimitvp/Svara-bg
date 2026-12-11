import { TestBed } from '@angular/core/testing';
import { SceneMotionService } from './scene-motion.service';

describe('SceneMotionService', () => {
  afterEach(() => localStorage.removeItem('scene-motion'));

  function create() {
    TestBed.resetTestingModule();
    return TestBed.inject(SceneMotionService);
  }

  it('follows the device setting (auto) until the player chooses', () => {
    expect(create().mode()).toBe('auto');
  });

  it('remembers the choice on this device', () => {
    create().setMode('on');
    expect(create().mode()).toBe('on');
  });

  it('falls back to auto for an unknown stored value', () => {
    localStorage.setItem('scene-motion', 'sideways');
    expect(create().mode()).toBe('auto');
  });
});
