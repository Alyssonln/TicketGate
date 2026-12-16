import { setupServer } from 'msw/node';

/**
 * MSW server for tests: each test declares the API responses it needs. Prefer Orval's generated
 * handlers (they only answer the success status); use raw `http.*` handlers for error statuses.
 */
export const server = setupServer();
