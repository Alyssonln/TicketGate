import { useState } from 'react';
import { useNavigate } from 'react-router';
import {
  useSignInAsDemoAdministrator,
  useStartDemoVisitor,
} from '../../api/generated/demo-account/demo-account';
import { Button } from '../../components/ui/button';
import { useRefreshSession, useSession } from '../account/session';
import { useDemo } from './demo';

/**
 * The demo's permanent notice (DemoMode only), on every page. Nobody signed in yet, it offers the one-click entries:
 * a Visitante of their own, or the demo's Administrator.
 */
export function DemoBanner() {
  const demo = useDemo();
  const session = useSession();

  if (!demo) {
    return null;
  }

  return (
    <aside
      aria-label="Aviso de demonstração"
      className="border-b-2 border-border bg-accent text-accent-foreground"
    >
      <div className="mx-auto flex max-w-6xl flex-wrap items-center gap-x-6 gap-y-2 px-5 py-2 text-sm">
        <p className="font-semibold">
          Demonstração: dados fictícios, pagamentos simulados e tudo reiniciado todo dia às 04:00 (horário de
          Brasília).
        </p>
        {!session.isPending && !session.account && <DemoEntries />}
      </div>
    </aside>
  );
}

/** "Experimentar como Comprador" and "Entrar como Administrador": signed in with one click. */
export function DemoEntries() {
  const navigate = useNavigate();
  const refreshSession = useRefreshSession();
  const startVisitor = useStartDemoVisitor();
  const signInAsAdministrator = useSignInAsDemoAdministrator();
  const [failed, setFailed] = useState(false);
  const busy = startVisitor.isPending || signInAsAdministrator.isPending;

  const enter = async (signIn: () => Promise<{ status: number }>, then: string) => {
    setFailed(false);
    const response = await signIn();
    if (response.status === 200 || response.status === 201) {
      await refreshSession();
      await navigate(then);
      return;
    }
    setFailed(true);
  };

  return (
    <div className="flex flex-wrap items-center gap-2 sm:ml-auto">
      <Button
        size="sm"
        disabled={busy}
        onClick={() => void enter(() => startVisitor.mutateAsync(), '/meus-ingressos')}
      >
        {startVisitor.isPending ? 'Preparando seus ingressos…' : 'Experimentar como Comprador'}
      </Button>
      <Button
        size="sm"
        variant="outline"
        disabled={busy}
        onClick={() => void enter(() => signInAsAdministrator.mutateAsync(), '/admin')}
      >
        Entrar como Administrador
      </Button>
      {failed && (
        <p role="alert" className="w-full font-semibold">
          Não deu para entrar agora. Tente de novo em instantes.
        </p>
      )}
    </div>
  );
}
