// A sales opening: thousands of virtual Buyers, already signed up, ask for the same Event's Tickets the moment its
// sales open, for far fewer Tickets than Buyers. What it proves: every Ticket is reserved and none twice (no overselling).
// What it measures: how long an Order takes in that spike. How to run it: tests/load/README.md.

import http from 'k6/http';
import { check, fail, sleep } from 'k6';
import { Counter, Gauge, Trend } from 'k6/metrics';

const API = __ENV.API_URL || 'http://host.docker.internal:5147';
const BUYERS = Number(__ENV.BUYERS || 2000);
const TICKETS = Number(__ENV.TICKETS || 500);
/** Time for every Buyer to sign up before sales open. */
const WARM_UP_SECONDS = Number(__ENV.WARM_UP_SECONDS || 180);
/** Nobody clicks at the very same instant: the Buyers' first click spreads over this long. */
const RUSH_SECONDS = Number(__ENV.RUSH_SECONDS || 5);
/** A Buyer whose request failed (not refused: failed) tries again, as a person would. */
const MAX_ATTEMPTS = 10;

const ADMIN = { email: 'admin@ticketgate.local', password: __ENV.ADMIN_PASSWORD || 'admin-ticketgate' };

const ordersPlaced = new Counter('orders_placed');
const soldOutAnswers = new Counter('sold_out_answers');
const failedAttempts = new Counter('failed_attempts');
/** Buyers who ended with an Order or a "sold out": whoever is missing here got no answer, whatever went wrong. */
const buyersAnswered = new Counter('buyers_answered');
const orderDuration = new Trend('order_duration', true);
const refusalDuration = new Trend('refusal_duration', true);
// Read back from the platform at the end.
const ticketsTaken = new Gauge('tickets_taken');
const ticketsLeft = new Gauge('tickets_left');
const ticketsOversold = new Gauge('tickets_oversold');

export const options = {
  scenarios: {
    buyers: { executor: 'per-vu-iterations', vus: BUYERS, iterations: 1, maxDuration: '15m' },
  },
  setupTimeout: '2m',
  teardownTimeout: '2m',
  summaryTrendStats: ['min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
  thresholds: {
    tickets_oversold: ['value==0'],
    tickets_taken: [`value==${TICKETS}`],
    orders_placed: [`count==${TICKETS}`],
    buyers_answered: [`count==${BUYERS}`],
  },
};

/** This virtual person's cookies, by name. */
const cookies = {};

/**
 * A request as it arrives through the hosting ingress (ADR 0004), which ends TLS: it says it came over HTTPS, so the
 * API issues its Secure cookies. k6 would not send those back over HTTP, so they are kept and sent here.
 */
function send(method, path, body = null, { headers = {}, ...params } = {}) {
  const response = http.request(method, `${API}${path}`, body, {
    ...params,
    headers: {
      'X-Forwarded-Proto': 'https',
      Cookie: Object.entries(cookies)
        .map(([name, value]) => `${name}=${value}`)
        .join('; '),
      ...headers,
    },
  });
  for (const [name, [cookie]] of Object.entries(response.cookies || {})) {
    cookies[name] = cookie.value;
  }
  return response;
}

const json = { 'Content-Type': 'application/json' };

const antiforgeryToken = () =>
  send('GET', '/api/antiforgery/token', null, { tags: { name: 'antiforgery' } }).json('token');

/** A mutation as the SPA sends it: with an antiforgery token of whoever is signed in now. */
function post(path, body, params = {}) {
  return send('POST', path, body === null ? null : JSON.stringify(body), {
    ...params,
    headers: { ...json, 'X-XSRF-TOKEN': antiforgeryToken() },
  });
}

function signInAsAdmin() {
  const response = post('/api/account/login', ADMIN);
  if (response.status !== 200) {
    fail(`The Administrator could not sign in: ${response.status} ${response.body}`);
  }
}

/** The instant as São Paulo's clock shows it (UTC-3, no daylight saving), as the Event form takes it. */
const atVenue = (instant) => new Date(instant - 3 * 3600 * 1000).toISOString().slice(0, 19);

export function setup() {
  signInAsAdmin();
  const now = Date.now();
  const opensAt = Math.ceil(now / 1000) * 1000 + WARM_UP_SECONDS * 1000;
  const day = 24 * 3600 * 1000;
  const created = post('/api/admin/events', {
    name: `Abertura de vendas ${new Date(now).toISOString()}`,
    category: 'Shows',
    venue: 'Arena de Carga',
    city: 'São Paulo',
    state: 'SP',
    timeZone: 'America/Sao_Paulo',
    startsAt: atVenue(now + 30 * day),
    endsAt: atVenue(now + 30 * day + 4 * 3600 * 1000),
    salesStartAt: atVenue(opensAt),
    ticketTypes: [{ name: 'Pista', price: 100, capacity: TICKETS }],
  });
  check(created, { 'Event created': (r) => r.status === 201 }) || fail(created.body);
  const eventId = created.json('id');

  // The smallest thing the API takes as a PNG cover: its signature is what it checks.
  const png = new Uint8Array(64);
  png.set([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
  const cover = send(
    'PUT',
    `/api/admin/events/${eventId}/cover`,
    { file: http.file(png.buffer, 'capa.png', 'image/png') },
    { headers: { 'X-XSRF-TOKEN': antiforgeryToken() } },
  );
  check(cover, { 'Cover uploaded': (r) => r.status === 204 }) || fail(cover.body);
  const published = post(`/api/admin/events/${eventId}/publish`, null);
  check(published, { 'Event published': (r) => r.status === 204 }) || fail(published.body);

  const ticketTypeId = send('GET', `/api/events/${eventId}`).json('ticketTypes.0.id');
  return { eventId, ticketTypeId, opensAt };
}

export default function buyer({ eventId, ticketTypeId, opensAt }) {
  // Signs up some time before sales open, then waits for them.
  sleep(Math.random() * WARM_UP_SECONDS * 0.7);
  const id = `${__VU}-${Date.now()}`;
  const signedUp = post(
    '/api/account/register',
    { name: `Comprador ${__VU}`, email: `comprador-${id}@carga.ticketgate.test`, password: 'senha-de-carga' },
    { tags: { name: 'sign-up' } },
  );
  if (!check(signedUp, { 'Buyer signed up': (r) => r.status === 201 })) {
    return;
  }
  const token = antiforgeryToken();
  sleep(Math.max(0, (opensAt - Date.now()) / 1000) + Math.random() * RUSH_SECONDS);

  // One Ticket each. The same key on every attempt: a retry never makes a second Order.
  const body = JSON.stringify({ eventId, items: [{ ticketTypeId, quantity: 1 }] });
  for (let attempt = 1; attempt <= MAX_ATTEMPTS; attempt++) {
    const response = send('POST', '/api/orders', body, {
      headers: { ...json, 'X-XSRF-TOKEN': token, 'Idempotency-Key': id },
      tags: { name: 'order' },
      responseCallback: http.expectedStatuses(200, 201, 409),
      timeout: '60s',
    });
    if (response.status === 201 || response.status === 200) {
      ordersPlaced.add(1);
      buyersAnswered.add(1);
      orderDuration.add(response.timings.duration);
      return;
    }
    if (response.status === 409 && response.json('code') === 'StockUnavailable') {
      soldOutAnswers.add(1);
      buyersAnswered.add(1);
      refusalDuration.add(response.timings.duration);
      return;
    }
    failedAttempts.add(1, { status: String(response.status) });
    sleep(1 + Math.random() * 2);
  }
}

export function teardown({ eventId }) {
  signInAsAdmin();
  const sales = send('GET', `/api/admin/events/${eventId}/sales`).json();
  const taken = sales.sold + sales.reserved;
  ticketsTaken.add(taken);
  ticketsLeft.add(sales.available);
  ticketsOversold.add(Math.max(0, taken - TICKETS));
  check(sales, {
    'Sold + reserved + available is the capacity': () => taken + sales.available === TICKETS,
  });
}
