import '@testing-library/jest-dom/vitest';
import { cleanup, configure } from '@testing-library/react';
import { afterAll, afterEach, beforeAll, vi } from 'vitest';
import { resetAntiforgeryToken, setSessionExpiredHandler } from '../api/apiFetch';
import { server } from './server';

// The admin panel loads on demand (a lazy import); with test files running in parallel, the first test of a file
// can need more than the default second for it to arrive.
configure({ asyncUtilTimeout: 3000 });

// No hub to connect to in tests: the real-time channel only records who listens (see orderChanges.ts).
vi.mock('../features/orders/orderChanges', () => ({
  subscribeToOrderChanges: vi.fn(() => () => undefined),
}));

beforeAll(() => {
  server.listen({ onUnhandledFrame: 'error' });
});
afterEach(() => {
  cleanup();
  server.resetHandlers();
  resetAntiforgeryToken();
  vi.unstubAllGlobals();
  setSessionExpiredHandler(null);
});
afterAll(() => {
  server.close();
});
