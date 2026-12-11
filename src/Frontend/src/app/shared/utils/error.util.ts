/**
 * Turns a failed HttpClient call into a short, friendly Bulgarian message.
 * Never surfaces raw exception text — falls back to `fallback` when the
 * response body doesn't carry a recognisable message. Accepts `unknown` since
 * callers see this both as a typed RxJS subscribe error and as a `catch (err: unknown)`.
 */
export function friendlyHttpError(err: unknown, fallback: string): string {
  const isObj  = err !== null && typeof err === 'object';
  const status = isObj && 'status' in err && typeof (err as { status: unknown }).status === 'number'
    ? (err as { status: number }).status
    : 0;

  if (status === 0)
    return 'Няма връзка със сървъра. Провери интернет връзката си.';

  if (status === 429)
    return 'Твърде много опити. Изчакай малко и опитай отново.';

  if (status >= 500)
    return 'Сървърна грешка. Опитай отново след малко.';

  const body = isObj && 'error' in err ? (err as { error: unknown }).error : undefined;

  if (body && typeof body === 'object' && 'detail' in body
      && typeof (body as { detail: unknown }).detail === 'string') {
    return (body as { detail: string }).detail;
  }

  if (typeof body === 'string' && body.length < 300 && !body.trimStart().startsWith('<'))
    return body;

  if (Array.isArray(body) && body.length)
    return (body as string[]).join(' ');

  return fallback;
}

/**
 * Turns a failed SignalR hub invocation into a short, friendly message —
 * SignalR wraps server-thrown HubExceptions as `Error: "HubException: <message>"`.
 */
export function friendlyHubError(err: unknown, fallback: string): string {
  if (err instanceof Error) {
    const m = err.message.match(/HubException:\s*(.+)$/s);
    return (m ? m[1] : err.message).trim();
  }
  return fallback;
}
