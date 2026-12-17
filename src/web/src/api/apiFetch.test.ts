import { http, HttpResponse } from 'msw';
import { describe, expect, it, vi } from 'vitest';
import { server } from '../test/server';
import { apiFetch, setSessionExpiredHandler } from './apiFetch';

function serveAntiforgery() {
  let issued = 0;
  server.use(
    http.get('*/api/antiforgery/token', () => HttpResponse.json({ token: `token-${String(++issued)}` })),
  );
  return () => issued;
}

function captureHeader(method: 'post' | 'get', path: string, status = 200) {
  const seen: (string | null)[] = [];
  server.use(
    http[method](`*${path}`, ({ request }) => {
      seen.push(request.headers.get('X-XSRF-TOKEN'));
      return status === 204 ? new HttpResponse(null, { status }) : HttpResponse.json({}, { status });
    }),
  );
  return seen;
}

describe('apiFetch', () => {
  it('sends the antiforgery token on mutations, fetching it once', async () => {
    const issued = serveAntiforgery();
    const seen = captureHeader('post', '/api/orders');

    await apiFetch('/api/orders', { method: 'POST' });
    await apiFetch('/api/orders', { method: 'POST' });

    expect(seen).toEqual(['token-1', 'token-1']);
    expect(issued()).toBe(1);
  });

  it('does not send a token on reads', async () => {
    const issued = serveAntiforgery();
    const seen = captureHeader('get', '/api/events');

    await apiFetch('/api/events');

    expect(seen).toEqual([null]);
    expect(issued()).toBe(0);
  });

  it('fetches a new token once the signed-in user changes', async () => {
    serveAntiforgery();
    const login = captureHeader('post', '/api/account/login');
    const orders = captureHeader('post', '/api/orders');

    await apiFetch('/api/account/login', { method: 'POST' });
    await apiFetch('/api/orders', { method: 'POST' });

    expect(login).toEqual(['token-1']);
    expect(orders).toEqual(['token-2']);
  });

  it('resolves every status as data, status and headers', async () => {
    server.use(
      http.get('*/api/events/x', () =>
        HttpResponse.json({ title: 'Evento não encontrado.' }, { status: 404 }),
      ),
    );

    const response = await apiFetch<{ status: number; data: { title: string } }>('/api/events/x');

    expect(response.status).toBe(404);
    expect(response.data.title).toBe('Evento não encontrado.');
  });

  it('reports an expired session when a protected call answers 401', async () => {
    const expired = vi.fn();
    setSessionExpiredHandler(expired);
    server.use(
      http.get('*/api/admin/events', () => HttpResponse.json({}, { status: 401 })),
      http.get('*/api/me', () => HttpResponse.json({}, { status: 401 })),
    );

    await apiFetch('/api/me');
    expect(expired).not.toHaveBeenCalled();

    await apiFetch('/api/admin/events');
    expect(expired).toHaveBeenCalledOnce();
  });
});
