import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  getListCatalogCitiesMockHandler,
  getListEventsMockHandler,
  getListTrendingEventsMockHandler,
} from '../../api/generated/events/events.msw';
import type { EventSummary } from '../../api/generated/model';
import { anEventSummary, rowOf } from '../../test/catalogFixtures';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { HomePage } from './HomePage';

function serveCatalog({
  upcoming = [],
  trending = [],
  cities = [],
}: {
  upcoming?: EventSummary[];
  trending?: EventSummary[];
  cities?: string[];
}) {
  server.use(
    getListEventsMockHandler(upcoming),
    getListTrendingEventsMockHandler(trending),
    getListCatalogCitiesMockHandler(cities),
  );
}

async function upcomingEvent(name: string) {
  const list = await screen.findByRole('list', { name: 'Próximos eventos' });
  return rowOf(within(list).getByText(name));
}

describe('HomePage', () => {
  it('lists upcoming events with a date block, the time at the venue and the lowest price', async () => {
    serveCatalog({
      upcoming: [
        anEventSummary({
          name: 'Noite de Jazz',
          venue: 'Teatro do Rio Negro',
          city: 'Manaus',
          state: 'AM',
          timeZone: 'America/Manaus',
          // Fri, 9 Apr 2027, 20:00 in Manaus (UTC-4).
          startsAt: '2027-04-10T00:00:00Z',
          lowestPrice: 120,
        }),
      ],
    });

    renderWithProviders(<HomePage />);

    const event = await upcomingEvent('Noite de Jazz');
    expect(within(event).getByText('SEX')).toBeInTheDocument();
    expect(within(event).getByText('09')).toBeInTheDocument();
    expect(within(event).getByText('ABR')).toBeInTheDocument();
    expect(
      within(event).getByText('20:00 (horário de Manaus) · Teatro do Rio Negro, Manaus - AM'),
    ).toBeInTheDocument();
    expect(within(event).getByText('a partir de R$ 120,00')).toBeInTheDocument();
    expect(within(event).getByRole('link', { name: 'Ingressos para Noite de Jazz' })).toHaveAttribute(
      'href',
      expect.stringMatching(/^\/eventos\//) as string,
    );
  });

  it('shows when sales open, when they are over, when it is sold out and when few tickets are left', async () => {
    serveCatalog({
      upcoming: [
        anEventSummary({
          name: 'Riso Solto',
          salesStatus: 'NotYetOpen',
          // 10 Feb 2027, 12:00 in São Paulo.
          salesStartAt: '2027-02-10T15:00:00Z',
        }),
        anEventSummary({ name: 'Comédia na Orla', salesStatus: 'Closed' }),
        anEventSummary({ name: 'Rock na Praça', salesStatus: 'SoldOut', availableTickets: 0 }),
        anEventSummary({ name: 'Noite de Jazz', salesStatus: 'Open', availableTickets: 4 }),
        anEventSummary({ name: 'Festival Aurora', salesStatus: 'Open', availableTickets: 6 }),
      ],
    });

    renderWithProviders(<HomePage />);

    expect(
      within(await upcomingEvent('Riso Solto')).getByText('Vendas abrem em 10/02 às 12:00'),
    ).toBeInTheDocument();
    expect(within(await upcomingEvent('Comédia na Orla')).getByText('Vendas encerradas')).toBeInTheDocument();
    expect(within(await upcomingEvent('Rock na Praça')).getByText('Esgotado')).toBeInTheDocument();
    for (const closed of ['Riso Solto', 'Comédia na Orla', 'Rock na Praça']) {
      expect(
        within(await upcomingEvent(closed)).queryByRole('link', { name: /^Ingressos/ }),
      ).not.toBeInTheDocument();
    }
    expect(within(await upcomingEvent('Noite de Jazz')).getByText('🔥 Restam só 4')).toBeInTheDocument();
    expect(within(await upcomingEvent('Festival Aurora')).queryByText(/Restam só/)).not.toBeInTheDocument();
  });

  it('says so when no event matches', async () => {
    serveCatalog({ upcoming: [] });

    renderWithProviders(<HomePage />);

    expect(await screen.findByText('Nenhum evento encontrado.')).toBeInTheDocument();
  });
  it('shows the trending events and the cities with events', async () => {
    serveCatalog({
      trending: [
        anEventSummary({ name: 'Clássico do Nordeste', city: 'Recife', lowestPrice: 60 }),
        anEventSummary({ name: 'Festival Aurora' }),
      ],
      cities: ['Manaus', 'Recife'],
    });

    renderWithProviders(<HomePage />);

    const trending = await screen.findByRole('list', { name: 'Em alta' });
    const classico = rowOf(within(trending).getByText('Clássico do Nordeste'));
    expect(within(classico).getByText('a partir de R$ 60,00')).toBeInTheDocument();
    expect(within(trending).getByText('Festival Aurora')).toBeInTheDocument();
    const stripe = await screen.findByRole('list', { name: 'Cidades com eventos' });
    expect(
      within(stripe)
        .getAllByRole('listitem')
        .map((item) => item.textContent),
    ).toEqual(['✦ Manaus', '✦ Recife']);
  });

  describe('filters', () => {
    afterEach(() => {
      vi.useRealTimers();
    });

    function captureListRequests() {
      const requests: URLSearchParams[] = [];
      server.use(
        getListEventsMockHandler(({ request }) => {
          requests.push(new URL(request.url).searchParams);
          return [];
        }),
        getListTrendingEventsMockHandler([]),
        getListCatalogCitiesMockHandler(['Manaus', 'Recife']),
      );
      return () => requests.at(-1);
    }

    it('searches by what the buyer types', async () => {
      const lastRequest = captureListRequests();
      renderWithProviders(<HomePage />);

      await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar eventos' }), 'jazz');
      await userEvent.click(screen.getByRole('button', { name: 'Buscar' }));

      await waitFor(() => {
        expect(lastRequest()?.get('search')).toBe('jazz');
      });
    });

    it('filters by category with the tabs', async () => {
      const lastRequest = captureListRequests();
      renderWithProviders(<HomePage />);

      await userEvent.click(screen.getByRole('tab', { name: 'Esportes' }));

      await waitFor(() => {
        expect(lastRequest()?.get('category')).toBe('Sports');
      });
      expect(screen.getByRole('tab', { name: 'Esportes' })).toHaveAttribute('aria-selected', 'true');
    });

    it('filters by city', async () => {
      const lastRequest = captureListRequests();
      renderWithProviders(<HomePage />);

      await screen.findByRole('option', { name: 'Recife' });
      await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Cidade' }), 'Recife');

      await waitFor(() => {
        expect(lastRequest()?.get('city')).toBe('Recife');
      });
    });

    it('filters by date ranges counted from today', async () => {
      // Thursday, 14 Jan 2027.
      vi.useFakeTimers({ toFake: ['Date'], now: new Date(2027, 0, 14, 10, 0) });
      const lastRequest = captureListRequests();
      renderWithProviders(<HomePage />);
      const date = screen.getByRole('combobox', { name: 'Data' });

      await userEvent.selectOptions(date, 'Hoje');
      await waitFor(() => {
        expect([lastRequest()?.get('from'), lastRequest()?.get('to')]).toEqual(['2027-01-14', '2027-01-14']);
      });

      await userEvent.selectOptions(date, 'Este fim de semana');
      await waitFor(() => {
        expect([lastRequest()?.get('from'), lastRequest()?.get('to')]).toEqual(['2027-01-16', '2027-01-17']);
      });

      await userEvent.selectOptions(date, 'Próximos 7 dias');
      await waitFor(() => {
        expect([lastRequest()?.get('from'), lastRequest()?.get('to')]).toEqual(['2027-01-14', '2027-01-20']);
      });
    });

    it('starts from the filters in the address', async () => {
      const lastRequest = captureListRequests();
      renderWithProviders(<HomePage />, { route: '/?q=aurora&categoria=teatro-e-comedia&cidade=Manaus' });

      await waitFor(() => {
        expect(Object.fromEntries(lastRequest() ?? [])).toEqual({
          search: 'aurora',
          category: 'TheaterAndComedy',
          city: 'Manaus',
        });
      });
      expect(screen.getByRole('searchbox', { name: 'Buscar eventos' })).toHaveValue('aurora');
    });
  });
});
