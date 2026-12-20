import { screen, waitFor } from '@testing-library/react';
import { delay, http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { getGetHealthMockHandler, getGetHealthResponseMock } from '../../api/generated/health/health.msw';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { SystemStatus } from '../health/SystemStatus';
import { ColdStart } from './ColdStart';

const page = (
  <>
    <SystemStatus />
    <ColdStart />
  </>
);

describe('ColdStart', () => {
  it('says the server is waking up while its first answer takes long, and leaves once it comes', async () => {
    let answer = () => {};
    const awake = new Promise<void>((resolve) => {
      answer = resolve;
    });
    server.use(
      http.get('*/api/health', async () => {
        await awake;
        return HttpResponse.json(getGetHealthResponseMock({ status: 'Healthy', database: 'Healthy' }));
      }),
    );

    renderWithProviders(page);

    expect(await screen.findByText(/o servidor…/, undefined, { timeout: 4500 })).toBeInTheDocument();

    answer();

    expect(await screen.findByText('API: online')).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.queryByText(/o servidor…/)).not.toBeInTheDocument();
    });
  });

  it('stays out of the way when the server answers quickly', async () => {
    server.use(
      getGetHealthMockHandler({ status: 'Healthy', database: 'Healthy', checkedAt: '2026-12-20T12:00:00Z' }),
    );

    renderWithProviders(page);
    expect(await screen.findByText('API: online')).toBeInTheDocument();
    await delay(3200);

    expect(screen.queryByText(/o servidor…/)).not.toBeInTheDocument();
  });
});
