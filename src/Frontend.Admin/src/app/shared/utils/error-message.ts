import { HttpErrorResponse } from '@angular/common/http';

/** Backend errors are RFC 7807 ProblemDetails with a Bulgarian `detail` field — show that as-is. */
export function extractErrorMessage(err: unknown, fallback: string): string {
  if (err instanceof HttpErrorResponse) {
    const detail = (err.error as { detail?: string } | null)?.detail;
    if (detail) return detail;
  }
  return fallback;
}
