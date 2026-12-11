import { describe, it, expect, beforeEach } from 'vitest';
import {
  CHUNK_RELOAD_KEY, CHUNK_RELOAD_WINDOW_MS, ChunkReloadEnvironment,
  isChunkLoadError, reloadOnceForChunkError,
} from './chunk-reload.util';

const chunkError = () => new TypeError('Failed to fetch dynamically imported module: https://svara.bg/chunk-ABC123.js');

describe('isChunkLoadError', () => {
  it.each([
    'Failed to fetch dynamically imported module: https://svara.bg/chunk-X.js', // Chromium
    'error loading dynamically imported module: https://svara.bg/chunk-X.js',   // Firefox
    'Importing a module script failed.',                                         // Safari
  ])('recognises "%s"', message => {
    expect(isChunkLoadError(new TypeError(message))).toBe(true);
  });

  it('recognises a chunk error wrapped as an unhandled rejection', () => {
    expect(isChunkLoadError({ rejection: chunkError() })).toBe(true);
  });

  it('ignores every other error', () => {
    expect(isChunkLoadError(new Error('Cannot read properties of undefined'))).toBe(false);
    expect(isChunkLoadError(null)).toBe(false);
  });
});

describe('reloadOnceForChunkError', () => {
  let store: Map<string, string>;
  let reloads: (string | undefined)[];
  let clock: number;
  let env: ChunkReloadEnvironment;

  beforeEach(() => {
    store   = new Map();
    reloads = [];
    clock   = 1_000_000;
    env = {
      storage: { getItem: key => store.get(key) ?? null, setItem: (key, value) => void store.set(key, value) },
      reload:  url => void reloads.push(url),
      now:     () => clock,
    };
  });

  it('reloads once, to the navigation target, and records when', () => {
    expect(reloadOnceForChunkError(chunkError(), '/terms', env)).toBe(true);
    expect(reloads).toEqual(['/terms']);
    expect(store.get(CHUNK_RELOAD_KEY)).toBe(String(clock));
  });

  it('never reloads twice in a row, so a chunk that stays missing cannot loop', () => {
    reloadOnceForChunkError(chunkError(), undefined, env);
    clock += 5_000; // the reloaded page fails again

    expect(reloadOnceForChunkError(chunkError(), undefined, env)).toBe(false);
    expect(reloads).toHaveLength(1);
  });

  it('reloads again for a later deploy, once the window has passed', () => {
    reloadOnceForChunkError(chunkError(), undefined, env);
    clock += CHUNK_RELOAD_WINDOW_MS + 1;

    expect(reloadOnceForChunkError(chunkError(), undefined, env)).toBe(true);
    expect(reloads).toHaveLength(2);
  });

  it('leaves other errors alone', () => {
    expect(reloadOnceForChunkError(new Error('boom'), undefined, env)).toBe(false);
    expect(reloads).toHaveLength(0);
    expect(store.size).toBe(0);
  });

  it('does not reload when sessionStorage is unavailable, since nothing could stop a loop', () => {
    env = { ...env, storage: { getItem: () => { throw new DOMException('denied'); }, setItem: () => {} } };

    expect(reloadOnceForChunkError(chunkError(), undefined, env)).toBe(false);
    expect(reloads).toHaveLength(0);
  });
});
