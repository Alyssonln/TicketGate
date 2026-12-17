/**
 * The fetch every generated API call goes through (Orval mutator).
 *
 * - Mutations (POST, PUT, PATCH, DELETE) carry the antiforgery token in the X-XSRF-TOKEN header (ADR 0003).
 *   The token belongs to the signed-in user, so it is fetched again after signing in or out.
 * - A 401 from anything but the session endpoints means the session is gone: the app is told, and takes
 *   the Buyer to the login page and back.
 *
 * Like Orval's own fetch client, it resolves every status as { data, status, headers }.
 */

const AntiforgeryHeader = 'X-XSRF-TOKEN';
const AntiforgeryUrl = '/api/antiforgery/token';
const SafeMethods = new Set(['GET', 'HEAD', 'OPTIONS']);

let antiforgeryToken: Promise<string> | null = null;
let onSessionExpired: (() => void) | null = null;

/** Forget the antiforgery token: the next mutation fetches one for the current user. */
export function resetAntiforgeryToken(): void {
  antiforgeryToken = null;
}

/** Register what the app does when a call finds the session gone (a 401). */
export function setSessionExpiredHandler(handler: (() => void) | null): void {
  onSessionExpired = handler;
}

async function fetchAntiforgeryToken(): Promise<string> {
  const response = await fetch(AntiforgeryUrl, { credentials: 'same-origin' });
  if (!response.ok) {
    throw new Error(`Could not get an antiforgery token (status ${String(response.status)})`);
  }
  const body = (await response.json()) as { token: string };
  return body.token;
}

function isSessionEndpoint(url: string): boolean {
  return url.startsWith('/api/me') || url.startsWith('/api/account/');
}

export async function apiFetch<T>(url: string, options: RequestInit = {}): Promise<T> {
  const method = (options.method ?? 'GET').toUpperCase();
  const headers = new Headers(options.headers);

  if (!SafeMethods.has(method)) {
    antiforgeryToken ??= fetchAntiforgeryToken().catch((error: unknown) => {
      antiforgeryToken = null;
      throw error;
    });
    headers.set(AntiforgeryHeader, await antiforgeryToken);
  }

  const response = await fetch(url, { ...options, headers, credentials: 'same-origin' });

  if (url.startsWith('/api/account/')) {
    // Signing in, up or out changes the user the token was issued to.
    resetAntiforgeryToken();
  }

  if (response.status === 401 && !isSessionEndpoint(url)) {
    onSessionExpired?.();
  }

  const body = [204, 205, 304].includes(response.status) ? null : await response.text();
  const data: unknown = body ? JSON.parse(body) : {};
  return { data, status: response.status, headers: response.headers } as T;
}
