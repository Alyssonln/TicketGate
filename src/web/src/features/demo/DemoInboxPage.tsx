import { useState } from 'react';
import { useListDemoInbox } from '../../api/generated/demo/demo';
import type { DemoEmail } from '../../api/generated/model';

const queuedAt = new Intl.DateTimeFormat('pt-BR', { dateStyle: 'short', timeStyle: 'short' });

/**
 * "E-mails recebidos (demo)": the e-mails the platform queued for the signed-in Buyer, as they would arrive. The demo
 * sends none; each is shown in a sandboxed frame (no scripts, no access to this page).
 */
export function DemoInboxPage() {
  const inbox = useListDemoInbox({
    query: { select: (response): DemoEmail[] | null => (response.status === 200 ? response.data : null) },
  });
  const [openId, setOpenId] = useState<string | null>(null);

  if (inbox.isPending) {
    return (
      <p role="status" className="mx-auto max-w-6xl px-5 py-10">
        Carregando seus e-mails…
      </p>
    );
  }

  const emails = inbox.data ?? [];
  const open = emails.find((email) => email.id === openId) ?? emails.at(0);

  return (
    <main className="mx-auto max-w-6xl px-5 py-10">
      <h1 className="font-display-caps text-4xl">
        E-mails <span className="highlight">recebidos</span> (demo)
      </h1>
      <p className="mt-2 text-sm opacity-80">
        Na demonstração nenhum e-mail sai de verdade: aqui estão os que você receberia.
      </p>
      {emails.length === 0 ? (
        <p className="mt-8">Nenhum e-mail ainda. Faça um pedido e ele aparece aqui.</p>
      ) : (
        <div className="mt-8 grid gap-6 md:grid-cols-[18rem_1fr]">
          <ul aria-label="E-mails" className="grid content-start gap-2">
            {emails.map((email) => (
              <li key={email.id}>
                <button
                  type="button"
                  aria-current={email.id === open?.id}
                  onClick={() => {
                    setOpenId(email.id);
                  }}
                  className="w-full rounded-button border-2 border-border bg-card p-3 text-left text-sm aria-[current=true]:bg-accent"
                >
                  <span className="block font-semibold">{email.subject}</span>
                  <span className="block text-xs opacity-70">
                    {queuedAt.format(new Date(email.queuedAt))}
                  </span>
                </button>
              </li>
            ))}
          </ul>
          {open && (
            <section aria-label={open.subject} className="rounded-card border-2 border-border bg-card">
              <p className="border-b-2 border-border px-4 py-2 text-xs">
                Para: <span className="font-mono">{open.to}</span>
              </p>
              <iframe title={open.subject} sandbox="" srcDoc={open.html} className="h-[42rem] w-full" />
            </section>
          )}
        </div>
      )}
    </main>
  );
}
