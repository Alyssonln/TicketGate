import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterAll, afterEach, beforeAll, vi } from 'vitest';
import { resetAntiforgeryToken, setSessionExpiredHandler } from '../api/apiFetch';
import { server } from './server';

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
