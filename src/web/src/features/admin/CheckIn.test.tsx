import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import type { AdminEventListItem, CheckInResult } from '../../api/generated/model';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { anAdmin, serveSession } from '../../test/sessionFixtures';

const aurora: AdminEventListItem = {
  id: 'e1',
  name: 'Festival Aurora',
  category: 'Shows',
  status: 'Published',
  city: 'São Paulo',
  state: 'SP',
  timeZone: 'America/Sao_Paulo',
  startsAt: '2027-03-21T00:00:00Z',
};

const draft: AdminEventListItem = { ...aurora, id: 'e2', name: 'Rascunho', status: 'Draft' };

/** The door answers each scan with the given result, and records what was scanned. */
function serveDoor(result: CheckInResult) {
  const scanned: unknown[] = [];
  server.use(
    http.get('*/api/admin/events', () => HttpResponse.json([aurora, draft])),
    http.post('*/api/admin/checkin', async ({ request }) => {
      scanned.push(await request.json());
      return HttpResponse.json(result);
    }),
  );
  return scanned;
}

async function typeCode(code: string) {
  renderWithProviders(<App />, { route: '/admin/checkin' });
  await screen.findByRole('option', { name: 'Festival Aurora' });
  await userEvent.selectOptions(screen.getByLabelText('Evento'), 'e1');
  await userEvent.type(screen.getByLabelText('Código do ingresso'), code);
  await userEvent.click(screen.getByRole('button', { name: 'Validar' }));
}

describe('check-in at the door', () => {
  it('lets a valid ticket in with a big green confirmation, its type and holder', async () => {
    serveSession(anAdmin());
    const scanned = serveDoor({
      accepted: true,
      refusal: null,
      ticketTypeName: 'Pista',
      holderName: 'Bruno Lima',
      checkedInAt: '2027-03-21T00:42:00Z',
      opensAt: null,
    });

    await typeCode('  q3Vt7mXo1hLk2Zr9bNcA0w ');

    const result = await screen.findByRole('status', { name: 'Resultado da leitura' });
    expect(result).toHaveTextContent('Entrada liberada');
    expect(result).toHaveTextContent('Pista');
    expect(result).toHaveTextContent('Bruno Lima');
    expect(scanned).toEqual([{ eventId: 'e1', code: 'q3Vt7mXo1hLk2Zr9bNcA0w' }]);
    expect(screen.getByLabelText('Código do ingresso')).toHaveValue('');
  });

  it('says when a used ticket was used, in the time of the venue', async () => {
    serveSession(anAdmin());
    serveDoor({
      accepted: false,
      refusal: 'AlreadyUsed',
      ticketTypeName: 'Pista',
      holderName: null,
      checkedInAt: '2027-03-21T00:42:00Z',
      opensAt: null,
    });

    await typeCode('q3Vt7mXo1hLk2Zr9bNcA0w');

    const result = await screen.findByRole('status', { name: 'Resultado da leitura' });
    expect(result).toHaveTextContent('Entrada recusada');
    expect(result).toHaveTextContent('Já utilizado em 20/03 às 21:42');
  });

  it.each([
    ['NotFound', 'Ingresso não encontrado'],
    ['OtherEvent', 'Ingresso de outro evento'],
    ['Cancelled', 'Ingresso cancelado'],
    ['CancellationPending', 'Cancelamento pendente'],
    ['EventEnded', 'Evento encerrado'],
  ] as const)('explains the refusal %s', async (refusal, text) => {
    serveSession(anAdmin());
    serveDoor({
      accepted: false,
      refusal,
      ticketTypeName: null,
      holderName: null,
      checkedInAt: null,
      opensAt: null,
    });

    await typeCode('abc');

    expect(await screen.findByRole('status', { name: 'Resultado da leitura' })).toHaveTextContent(text);
  });

  it('says when the door opens', async () => {
    serveSession(anAdmin());
    serveDoor({
      accepted: false,
      refusal: 'NotOpenYet',
      ticketTypeName: 'Pista',
      holderName: null,
      checkedInAt: null,
      opensAt: '2027-03-20T21:00:00Z',
    });

    await typeCode('abc');

    expect(await screen.findByRole('status', { name: 'Resultado da leitura' })).toHaveTextContent(
      'Check-in abre em 20/03 às 18:00',
    );
  });

  it('offers only published events, and the typed code when the camera cannot read', async () => {
    serveSession(anAdmin());
    serveDoor({
      accepted: true,
      refusal: null,
      ticketTypeName: null,
      holderName: null,
      checkedInAt: null,
      opensAt: null,
    });

    renderWithProviders(<App />, { route: '/admin/checkin' });

    const select = await screen.findByLabelText('Evento');
    expect(await screen.findByRole('option', { name: 'Festival Aurora' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'Rascunho' })).not.toBeInTheDocument();
    await userEvent.selectOptions(select, 'e1');
    expect(screen.getByText(/Este navegador não lê QR pela câmera/)).toBeInTheDocument();
  });
});
