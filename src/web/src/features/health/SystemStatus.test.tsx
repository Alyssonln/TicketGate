import { screen } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { getGetHealthMockHandler, getGetHealthResponseMock } from '../../api/generated/health/health.msw';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { SystemStatus } from './SystemStatus';

describe('SystemStatus', () => {
  it('shows the API and the database as online when the API reports healthy', async () => {
    server.use(
      getGetHealthMockHandler({ status: 'Healthy', database: 'Healthy', checkedAt: '2026-12-16T12:00:00Z' }),
    );

    renderWithProviders(<SystemStatus />);

    expect(await screen.findByText('Banco de dados: online')).toBeInTheDocument();
    expect(screen.getByText('API: online')).toBeInTheDocument();
  });

  it('shows the database as unavailable when the API answers 503', async () => {
    server.use(
      http.get('*/api/health', () =>
        HttpResponse.json(getGetHealthResponseMock({ status: 'Unhealthy', database: 'Unhealthy' }), {
          status: 503,
        }),
      ),
    );

    renderWithProviders(<SystemStatus />);

    expect(await screen.findByText('Banco de dados: indisponível')).toBeInTheDocument();
    expect(screen.getByText('API: online')).toBeInTheDocument();
  });

  it('says the API is unreachable when the request fails', async () => {
    server.use(http.get('*/api/health', () => HttpResponse.error()));

    renderWithProviders(<SystemStatus />);

    expect(await screen.findByText('API: fora do ar')).toBeInTheDocument();
  });

  it('says the API is unreachable when something in front of it answers without a report', async () => {
    // e.g. the Vite proxy answers an empty 502 while the API is (re)starting.
    server.use(http.get('*/api/health', () => new HttpResponse(null, { status: 502 })));

    renderWithProviders(<SystemStatus />);

    expect(await screen.findByText('API: fora do ar')).toBeInTheDocument();
  });
});
