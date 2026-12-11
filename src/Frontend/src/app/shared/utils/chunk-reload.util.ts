/**
 * A client still running the bundle from before a deploy asks for lazy chunks whose hashed
 * names no longer exist on the server, so every lazy route and module fails until the page is
 * reloaded. The first such failure reloads the page (picking up the new index.html and its new
 * chunk names). The time of that reload is kept in sessionStorage: a second failure within
 * CHUNK_RELOAD_WINDOW_MS is left to the normal error handling, so this can never loop.
 */
export const CHUNK_RELOAD_KEY       = 'chunk-reload-at';
export const CHUNK_RELOAD_WINDOW_MS = 60_000;

// Chromium, Firefox, Safari and the old webpack runtime word the same failure differently.
const CHUNK_LOAD_ERROR = /Failed to fetch dynamically imported module|error loading dynamically imported module|Importing a module script failed|ChunkLoadError|Loading chunk [\w-]+ failed/i;

export function isChunkLoadError(error: unknown): boolean {
  // Unhandled promise rejections can arrive wrapped ({ rejection }) by Angular's error plumbing.
  const inner = (error as { rejection?: unknown } | null)?.rejection ?? error;
  const text  = inner instanceof Error ? `${inner.name}: ${inner.message}` : String(inner);
  return CHUNK_LOAD_ERROR.test(text);
}

export interface ChunkReloadEnvironment {
  readonly storage: Pick<Storage, 'getItem' | 'setItem'>;
  /** Loads `url` as a full page load, or reloads the current page when it is omitted. */
  readonly reload:  (url?: string) => void;
  readonly now:     () => number;
}

const browserEnvironment: ChunkReloadEnvironment = {
  storage: { getItem: key => sessionStorage.getItem(key), setItem: (key, value) => sessionStorage.setItem(key, value) },
  reload:  url => url ? window.location.assign(url) : window.location.reload(),
  now:     () => Date.now(),
};

/**
 * Reloads the page once for a chunk-load failure. Returns true when it did (the caller should
 * swallow the error), false when the error is something else or a reload was already tried.
 * @param url where to land after the reload — a failed navigation's target, since the address
 *            bar still shows the page the player was leaving.
 */
export function reloadOnceForChunkError(
  error: unknown, url?: string, env: ChunkReloadEnvironment = browserEnvironment,
): boolean {
  if (!isChunkLoadError(error)) return false;
  try {
    const last = Number(env.storage.getItem(CHUNK_RELOAD_KEY));
    if (last && env.now() - last < CHUNK_RELOAD_WINDOW_MS) return false;
    env.storage.setItem(CHUNK_RELOAD_KEY, String(env.now()));
  } catch {
    return false; // storage blocked: without the guard a reload could loop, so don't
  }
  env.reload(url);
  return true;
}
