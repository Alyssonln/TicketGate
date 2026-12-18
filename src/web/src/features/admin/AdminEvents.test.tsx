import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import type { AdminEventDetails } from '../../api/generated/model';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { anAdmin, serveSession } from '../../test/sessionFixtures';
import { nativeUploads } from '../../test/uploads';

const eventId = '00000000-0000-7000-8000-0000000000e1';

function aDraft(overrides: Partial<AdminEventDetails> = {}): AdminEventDetails {
  return {
    id: eventId,
    name: 'Festival Aurora',
    description: 'Line-up: Ana Vitória',
    category: 'Shows',
    venue: 'Arena Pacaembu',
    city: 'São Paulo',
    state: 'SP',
    timeZone: 'America/Sao_Paulo',
    startsAt: '2027-03-20T21:00:00',
    endsAt: '2027-03-20T23:00:00',
    salesStartAt: null,
    salesEndAt: '2027-03-20T21:00:00',
    purchaseLimit: 6,
    status: 'Draft',
    coverImageId: null,
    missingForPublication: ['Cover'],
    ticketTypes: [
      {
        id: '00000000-0000-7000-8000-0000000000t1',
        name: 'Pista',
        price: 180,
        capacity: 100,
        available: 100,
      },
    ],
    ...overrides,
  };
}

/** A fake Admin API for one Event, recording what the panel sends. */
function serveAdminEvent(initial: AdminEventDetails | null) {
  const state = { event: initial, sent: [] as { method: string; url: string; body: unknown }[] };
  server.use(
    http.get('*/api/admin/events', () => HttpResponse.json(state.event ? [state.event] : [])),
    http.post('*/api/admin/events', async ({ request }) => {
      state.sent.push({ method: 'POST', url: '/api/admin/events', body: await request.json() });
      state.event = aDraft({ ticketTypes: [], missingForPublication: ['TicketType', 'Cover'] });
      return HttpResponse.json({ id: eventId }, { status: 201 });
    }),
    http.get(`*/api/admin/events/${eventId}`, () => HttpResponse.json(state.event)),
    http.put(`*/api/admin/events/${eventId}`, async ({ request }) => {
      state.sent.push({ method: 'PUT', url: `/api/admin/events/${eventId}`, body: await request.json() });
      return new HttpResponse(null, { status: 204 });
    }),
    http.put(`*/api/admin/events/${eventId}/cover`, ({ request }) => {
      state.sent.push({
        method: 'PUT',
        url: `/api/admin/events/${eventId}/cover`,
        body: request.headers.get('content-type')?.split(';')[0],
      });
      state.event = {
        ...(state.event ?? aDraft()),
        coverImageId: '00000000-0000-7000-8000-0000000000c1',
        missingForPublication: [],
      };
      return new HttpResponse(null, { status: 204 });
    }),
    http.post(`*/api/admin/events/${eventId}/publish`, () => {
      const event = state.event ?? aDraft();
      if (event.missingForPublication.length > 0) {
        return HttpResponse.json(
          { status: 422, title: 'Para publicar, falta: a imagem de capa.' },
          { status: 422 },
        );
      }
      state.event = { ...event, status: 'Published' };
      return new HttpResponse(null, { status: 204 });
    }),
  );
  return state;
}

async function fillIn(label: string, value: string) {
  const input = screen.getByLabelText(label);
  await userEvent.clear(input);
  await userEvent.type(input, value);
}

describe('the admin event editor', () => {
  it('creates a draft with its ticket types, times typed at the venue', async () => {
    serveSession(anAdmin());
    const api = serveAdminEvent(null);

    renderWithProviders(<App />, { route: '/admin/eventos/novo' });

    await screen.findByRole('heading', { name: 'Novo evento' });
    await fillIn('Nome', 'Festival Aurora');
    await fillIn('Local', 'Arena Pacaembu');
    await fillIn('Cidade', 'Manaus');
    await userEvent.selectOptions(screen.getByLabelText('UF'), 'AM');
    await userEvent.selectOptions(screen.getByLabelText('Fuso horário'), 'America/Manaus');
    await fillIn('Início', '2027-03-20T21:00');
    await fillIn('Término', '2027-03-20T23:00');
    await userEvent.click(screen.getByRole('button', { name: 'Adicionar tipo de ingresso' }));
    const ticketType = screen.getByRole('group', { name: 'Tipo de ingresso 1' });
    await userEvent.type(within(ticketType).getByLabelText('Nome do tipo'), 'Pista');
    await userEvent.type(within(ticketType).getByLabelText('Preço (R$)'), '180,50');
    await userEvent.type(within(ticketType).getByLabelText('Capacidade'), '100');
    await userEvent.click(screen.getByRole('button', { name: 'Salvar rascunho' }));

    expect(await screen.findByRole('heading', { name: 'Festival Aurora' })).toBeInTheDocument();
    expect(api.sent).toEqual([
      {
        method: 'POST',
        url: '/api/admin/events',
        body: {
          name: 'Festival Aurora',
          description: '',
          category: 'Shows',
          venue: 'Arena Pacaembu',
          city: 'Manaus',
          state: 'AM',
          timeZone: 'America/Manaus',
          startsAt: '2027-03-20T21:00:00',
          endsAt: '2027-03-20T23:00:00',
          salesStartAt: null,
          salesEndAt: null,
          purchaseLimit: 6,
          ticketTypes: [{ id: null, name: 'Pista', price: 180.5, capacity: 100 }],
        },
      },
    ]);
  });

  it('refuses an end before the start without calling the API', async () => {
    serveSession(anAdmin());
    const api = serveAdminEvent(aDraft());

    renderWithProviders(<App />, { route: `/admin/eventos/${eventId}` });

    await screen.findByDisplayValue('Festival Aurora');
    await fillIn('Término', '2027-03-20T20:00');
    await userEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));

    expect(await screen.findByText('O término precisa ser depois do início.')).toBeInTheDocument();
    expect(api.sent).toEqual([]);
  });

  it('shows the error the API found on the field at fault', async () => {
    serveSession(anAdmin());
    serveAdminEvent(aDraft());
    server.use(
      http.put(`*/api/admin/events/${eventId}`, () =>
        HttpResponse.json(
          { status: 400, title: 'Erro', errors: { 'TicketTypes[0].Price': ['Informe um preço em reais.'] } },
          { status: 400 },
        ),
      ),
    );

    renderWithProviders(<App />, { route: `/admin/eventos/${eventId}` });

    await screen.findByDisplayValue('Festival Aurora');
    await userEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));

    const ticketType = screen.getByRole('group', { name: 'Tipo de ingresso 1' });
    expect(await within(ticketType).findByText('Informe um preço em reais.')).toBeInTheDocument();
  });

  it('says what is missing, then publishes once the cover is uploaded', async () => {
    serveSession(anAdmin());
    const api = serveAdminEvent(aDraft());

    renderWithProviders(<App />, { route: `/admin/eventos/${eventId}` });

    expect(await screen.findByText('Falta para publicar: imagem de capa.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Publicar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Para publicar, falta: a imagem de capa.');

    const file = await nativeUploads();
    await userEvent.upload(
      screen.getByLabelText('Imagem de capa'),
      file(new Uint8Array([0x89, 0x50, 0x4e, 0x47]), 'capa.png', 'image/png'),
    );
    expect(await screen.findByRole('img', { name: 'Capa de Festival Aurora' })).toHaveAttribute(
      'src',
      '/api/images/00000000-0000-7000-8000-0000000000c1',
    );

    await userEvent.click(screen.getByRole('button', { name: 'Publicar' }));

    expect(await screen.findByText('Publicado')).toBeInTheDocument();
    expect(api.sent).toEqual([
      { method: 'PUT', url: `/api/admin/events/${eventId}/cover`, body: 'multipart/form-data' },
    ]);
  });

  it('refuses a cover over 2 MB before uploading it', async () => {
    serveSession(anAdmin());
    const api = serveAdminEvent(aDraft());

    renderWithProviders(<App />, { route: `/admin/eventos/${eventId}` });

    const tooLarge = new File([new Uint8Array(2 * 1024 * 1024 + 1)], 'capa.png', { type: 'image/png' });
    await userEvent.upload(await screen.findByLabelText('Imagem de capa'), tooLarge);

    expect(await screen.findByText('A imagem de capa pode ter no máximo 2 MB.')).toBeInTheDocument();
    expect(api.sent).toEqual([]);
  });

  it('unpublishes an event nobody ordered from, and says why when someone has', async () => {
    serveSession(anAdmin());
    const api = serveAdminEvent(
      aDraft({ status: 'Published', coverImageId: 'c1', missingForPublication: [] }),
    );
    let ordered = true;
    server.use(
      http.post(`*/api/admin/events/${eventId}/unpublish`, () => {
        if (ordered) {
          return HttpResponse.json(
            {
              status: 409,
              title: 'O evento já tem pedidos e não pode ser despublicado.',
              code: 'EventHasOrders',
            },
            { status: 409 },
          );
        }
        api.event = { ...(api.event ?? aDraft()), status: 'Draft' };
        return new HttpResponse(null, { status: 204 });
      }),
    );

    renderWithProviders(<App />, { route: `/admin/eventos/${eventId}` });

    await userEvent.click(await screen.findByRole('button', { name: 'Despublicar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'O evento já tem pedidos e não pode ser despublicado.',
    );

    ordered = false;
    await userEvent.click(screen.getByRole('button', { name: 'Despublicar' }));

    expect(await screen.findByRole('button', { name: 'Publicar' })).toBeInTheDocument();
  });
});
