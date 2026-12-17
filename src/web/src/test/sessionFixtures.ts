import { http, HttpResponse } from 'msw';
import { getGetAntiforgeryTokenMockHandler } from '../api/generated/antiforgery/antiforgery.msw';
import { getGetHealthMockHandler } from '../api/generated/health/health.msw';
import type { Account } from '../api/generated/model';
import { server } from './server';

export function aBuyer(overrides: Partial<Account> = {}): Account {
  return {
    id: '00000000-0000-7000-8000-00000000a001',
    name: 'Ana Souza',
    email: 'ana@example.com',
    roles: ['Buyer'],
    ...overrides,
  };
}

export function anAdmin(overrides: Partial<Account> = {}): Account {
  return aBuyer({
    id: '00000000-0000-7000-8000-00000000a002',
    name: 'Administrador',
    email: 'admin@ticketgate.local',
    roles: ['Admin'],
    ...overrides,
  });
}

/**
 * A fake API session: /api/me answers whoever is signed in (401 when nobody is), and sign-in, sign-up
 * and sign-out change it, like the real cookie would. Returns the requests' bodies for assertions.
 */
export function serveSession(initial: Account | null = null) {
  const state = { account: initial, requests: [] as { url: string; body: unknown }[] };
  server.use(
    // The footer shows the system status on every public page.
    getGetHealthMockHandler(),
    getGetAntiforgeryTokenMockHandler({ token: 'antiforgery-token' }),
    http.get('*/api/me', () =>
      state.account ? HttpResponse.json(state.account) : HttpResponse.json({ status: 401 }, { status: 401 }),
    ),
    http.post('*/api/account/logout', () => {
      state.account = null;
      return new HttpResponse(null, { status: 204 });
    }),
  );
  return state;
}

/** Sign-in answers with this account (or with the given problem status), as the real endpoint does. */
export function serveLogin(
  state: ReturnType<typeof serveSession>,
  outcome: Account | { status: number; title: string },
) {
  server.use(
    http.post('*/api/account/login', async ({ request }) => {
      state.requests.push({ url: '/api/account/login', body: await request.json() });
      if ('status' in outcome) {
        return HttpResponse.json(outcome, { status: outcome.status });
      }
      state.account = outcome;
      return HttpResponse.json(outcome);
    }),
  );
}

export function serveRegister(
  state: ReturnType<typeof serveSession>,
  outcome: Account | { status: number; title: string; errors?: Record<string, string[]> },
) {
  server.use(
    http.post('*/api/account/register', async ({ request }) => {
      state.requests.push({ url: '/api/account/register', body: await request.json() });
      if ('status' in outcome) {
        return HttpResponse.json(outcome, { status: outcome.status });
      }
      state.account = outcome;
      return HttpResponse.json(outcome, { status: 201 });
    }),
  );
}
