import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, type RenderResult } from '@testing-library/react';
import type { ReactElement } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router';

interface RenderOptions {
  /** The URL the app starts at, e.g. "/?categoria=shows". */
  route?: string;
  /** The route pattern the UI is mounted at, e.g. "/eventos/:id". */
  path?: string;
}

/**
 * Renders UI the way the app does (fresh React Query cache, a router), minus retries so failures show at once.
 */
export function renderWithProviders(
  ui: ReactElement,
  { route = '/', path = '*' }: RenderOptions = {},
): RenderResult {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[route]}>
        <Routes>
          <Route path={path} element={ui} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}
