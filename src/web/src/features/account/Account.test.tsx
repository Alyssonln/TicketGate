import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import { getListAdminEventsMockHandler } from '../../api/generated/admin-events/admin-events.msw';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { aBuyer, anAdmin, serveLogin, serveRegister, serveSession } from '../../test/sessionFixtures';

async function signIn(email: string, password: string) {
  await userEvent.type(await screen.findByLabelText('E-mail'), email);
  await userEvent.type(screen.getByLabelText('Senha'), password);
  await userEvent.click(screen.getByRole('button', { name: 'Entrar' }));
}

describe('signing in', () => {
  it('returns the buyer to the page that asked for the sign-in', async () => {
    const session = serveSession(null);
    serveLogin(session, aBuyer());

    renderWithProviders(<App />, { route: '/entrar?voltar=%2Fmeus-ingressos' });
    await signIn('ana@example.com', 'senha-segura');

    expect(await screen.findByRole('heading', { name: 'Meus ingressos' })).toBeInTheDocument();
    expect(session.requests).toEqual([
      { url: '/api/account/login', body: { email: 'ana@example.com', password: 'senha-segura' } },
    ]);
  });

  it('sends an anonymous visitor of a protected page to sign in, then back', async () => {
    const session = serveSession(null);
    serveLogin(session, aBuyer());

    renderWithProviders(<App />, { route: '/meus-ingressos' });

    expect(await screen.findByRole('heading', { name: 'Entrar' })).toBeInTheDocument();
    await signIn('ana@example.com', 'senha-segura');
    expect(await screen.findByRole('heading', { name: 'Meus ingressos' })).toBeInTheDocument();
  });

  it.each([
    [401, 'E-mail ou senha incorretos.', 'E-mail ou senha incorretos.'],
    [
      423,
      'Muitas tentativas erradas. Sua conta foi bloqueada por alguns minutos.',
      'Muitas tentativas erradas. Sua conta foi bloqueada por alguns minutos.',
    ],
    [429, '', 'Muitas tentativas. Aguarde um minuto e tente de novo.'],
  ])('explains a refused sign-in (%i)', async (status, title, message) => {
    const session = serveSession(null);
    serveLogin(session, { status, title });

    renderWithProviders(<App />, { route: '/entrar' });
    await signIn('ana@example.com', 'senha-errada');

    expect(await screen.findByRole('alert')).toHaveTextContent(message);
  });

  it('checks the form before sending it', async () => {
    const session = serveSession(null);
    serveLogin(session, aBuyer());

    renderWithProviders(<App />, { route: '/entrar' });
    await userEvent.click(await screen.findByRole('button', { name: 'Entrar' }));

    expect(await screen.findByText('Informe um e-mail válido.')).toBeInTheDocument();
    expect(screen.getByText('Informe sua senha.')).toBeInTheDocument();
    expect(session.requests).toEqual([]);
  });

  it('offers to create an account, keeping where to go back to', async () => {
    serveSession(null);

    renderWithProviders(<App />, { route: '/entrar?voltar=%2Fmeus-ingressos' });

    expect(await screen.findByRole('link', { name: 'Criar conta' })).toHaveAttribute(
      'href',
      '/cadastro?voltar=%2Fmeus-ingressos',
    );
  });
});

describe('signing up', () => {
  async function fillSignUp(name: string, email: string, password: string) {
    await userEvent.type(await screen.findByLabelText('Nome'), name);
    await userEvent.type(screen.getByLabelText('E-mail'), email);
    await userEvent.type(screen.getByLabelText('Senha'), password);
    await userEvent.click(screen.getByRole('button', { name: 'Criar conta' }));
  }

  it('creates the account, signs in and goes back', async () => {
    const session = serveSession(null);
    serveRegister(session, aBuyer({ name: 'Ana Souza' }));

    renderWithProviders(<App />, { route: '/cadastro?voltar=%2Fmeus-ingressos' });
    await fillSignUp('Ana Souza', 'ana@example.com', 'senha-segura');

    expect(await screen.findByRole('heading', { name: 'Meus ingressos' })).toBeInTheDocument();
    expect(screen.getByText('Olá, Ana')).toBeInTheDocument();
    expect(session.requests).toEqual([
      {
        url: '/api/account/register',
        body: { name: 'Ana Souza', email: 'ana@example.com', password: 'senha-segura' },
      },
    ]);
  });

  it('asks for a password of at least 8 characters before sending', async () => {
    const session = serveSession(null);
    serveRegister(session, aBuyer());

    renderWithProviders(<App />, { route: '/cadastro' });
    await fillSignUp('Ana Souza', 'ana@example.com', 'curta');

    expect(await screen.findByText('A senha precisa ter pelo menos 8 caracteres.')).toBeInTheDocument();
    expect(session.requests).toEqual([]);
  });

  it('says when the e-mail already has an account', async () => {
    const session = serveSession(null);
    serveRegister(session, { status: 409, title: 'Já existe uma conta com este e-mail.' });

    renderWithProviders(<App />, { route: '/cadastro' });
    await fillSignUp('Ana Souza', 'ana@example.com', 'senha-segura');

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Já existe uma conta com este e-mail.');
    expect(within(alert).getByRole('link', { name: 'Entrar' })).toHaveAttribute('href', '/entrar');
  });
});

describe('the header', () => {
  it('offers to sign in to an anonymous visitor', async () => {
    serveSession(null);

    renderWithProviders(<App />, { route: '/entrar' });

    const header = await screen.findByRole('banner');
    expect(await within(header).findByRole('link', { name: 'Entrar' })).toHaveAttribute('href', '/entrar');
  });

  it('greets a signed-in buyer, who can sign out', async () => {
    serveSession(aBuyer({ name: 'Ana Souza' }));

    renderWithProviders(<App />, { route: '/meus-ingressos' });
    const header = await screen.findByRole('banner');
    expect(await within(header).findByText('Olá, Ana')).toBeInTheDocument();
    expect(within(header).queryByRole('link', { name: 'Painel' })).not.toBeInTheDocument();

    await userEvent.click(within(header).getByRole('button', { name: 'Sair' }));

    expect(await within(header).findByRole('link', { name: 'Entrar' })).toBeInTheDocument();
  });

  it('shows the administrator the way to the panel', async () => {
    serveSession(anAdmin());

    renderWithProviders(<App />, { route: '/meus-ingressos' });

    const header = await screen.findByRole('banner');
    expect(await within(header).findByRole('link', { name: 'Painel' })).toHaveAttribute('href', '/admin');
  });
});

describe('the admin area', () => {
  it('is restricted to administrators', async () => {
    serveSession(aBuyer());

    renderWithProviders(<App />, { route: '/admin' });

    expect(await screen.findByRole('heading', { name: 'Acesso restrito' })).toBeInTheDocument();
  });

  it('shows the administrator every event, drafts included', async () => {
    serveSession(anAdmin());
    server.use(
      getListAdminEventsMockHandler([
        {
          id: '00000000-0000-7000-8000-0000000000e1',
          name: 'Festival Aurora',
          category: 'Shows',
          status: 'Published',
          city: 'São Paulo',
          state: 'SP',
          timeZone: 'America/Sao_Paulo',
          startsAt: '2027-03-21T00:00:00Z',
        },
        {
          id: '00000000-0000-7000-8000-0000000000e2',
          name: 'Riso Solto',
          category: 'TheaterAndComedy',
          status: 'Draft',
          city: 'Salvador',
          state: 'BA',
          timeZone: 'America/Bahia',
          startsAt: '2027-05-02T22:00:00Z',
        },
      ]),
    );

    renderWithProviders(<App />, { route: '/admin' });

    expect(await screen.findByRole('heading', { name: 'Painel do Administrador' })).toBeInTheDocument();
    const rows = await screen.findAllByRole('row');
    expect(rows.map((row) => row.textContent)).toEqual([
      expect.stringContaining('Evento') as string,
      expect.stringContaining('Festival Aurora') as string,
      expect.stringContaining('Riso Solto') as string,
    ]);
    expect(within(rows[2]).getByText('Rascunho')).toBeInTheDocument();
  });

  it('takes an administrator whose session expired to sign in, then back', async () => {
    const session = serveSession(anAdmin());
    serveLogin(session, anAdmin());
    server.use(http.get('*/api/admin/events', () => HttpResponse.json({ status: 401 }, { status: 401 })));

    renderWithProviders(<App />, { route: '/admin' });

    expect(await screen.findByRole('heading', { name: 'Entrar' })).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'Criar conta' })).toHaveAttribute(
      'href',
      '/cadastro?voltar=%2Fadmin',
    );
  });
});
