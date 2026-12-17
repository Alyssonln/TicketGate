import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterAll, afterEach, beforeAll } from 'vitest';
import { resetAntiforgeryToken, setSessionExpiredHandler } from '../api/apiFetch';
import { server } from './server';

beforeAll(() => {
  server.listen({ onUnhandledFrame: 'error' });
});
afterEach(() => {
  cleanup();
  server.resetHandlers();
  resetAntiforgeryToken();
  setSessionExpiredHandler(null);
});
afterAll(() => {
  server.close();
});
