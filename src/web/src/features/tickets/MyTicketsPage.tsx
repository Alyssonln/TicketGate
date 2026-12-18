import { useMutation, useQueryClient } from '@tanstack/react-query';
import { QRCodeSVG } from 'qrcode.react';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link } from 'react-router';
import {
  getListMyTicketsQueryKey,
  regenerateTicketQr,
  requestTicketCancellation,
  setTicketHolder,
  useListMyTickets,
} from '../../api/generated/tickets/tickets';
import type { TicketStatus, TicketView } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogTitle,
} from '../../components/ui/dialog';
import { FormField } from '../account/FormField';
import { formatBrl, formatEventDate, formatEventTime } from '../catalog/format';
import { okBody } from '../catalog/responses';

const statusLabels: Record<TicketStatus, string> = {
  Valid: 'Válido',
  CheckedIn: 'Utilizado',
  CancellationRequested: 'Cancelamento pendente',
  Cancelled: 'Cancelado',
};

/** "Meus ingressos": every Ticket of the Buyer, each with its own QR while it is valid. */
export function MyTicketsPage() {
  const tickets = useListMyTickets({ query: { select: okBody } });

  return (
    <main className="mx-auto max-w-6xl px-5 py-10">
      <h1 className="font-display-caps text-4xl">Meus ingressos</h1>
      {tickets.isPending ? (
        <p role="status" className="mt-4">
          Carregando seus ingressos…
        </p>
      ) : tickets.isError ? (
        <p role="alert" className="mt-4">
          Não foi possível carregar seus ingressos. Atualize a página em instantes.
        </p>
      ) : tickets.data.length === 0 ? (
        <>
          <p className="mt-4 text-muted-foreground">
            Você ainda não tem ingressos. Eles aparecem aqui assim que o pagamento é confirmado.
          </p>
          <Button asChild className="mt-6">
            <Link to="/">Ver eventos</Link>
          </Button>
        </>
      ) : (
        <ul className="mt-6 grid gap-6 md:grid-cols-2">
          {tickets.data.map((ticket) => (
            <li key={ticket.id}>
              <TicketCard ticket={ticket} />
            </li>
          ))}
        </ul>
      )}
    </main>
  );
}

/** "Utilizado em 20/03/2027 às 21:42", at the venue's time zone; the bare status otherwise. */
function statusText(ticket: TicketView): string {
  const checkedInAt = ticket.checkedInAt;
  if (ticket.status === 'CheckedIn' && checkedInAt) {
    const at = (options: Intl.DateTimeFormatOptions) =>
      new Intl.DateTimeFormat('pt-BR', { ...options, timeZone: ticket.timeZone }).format(
        new Date(checkedInAt),
      );
    return `Utilizado em ${at({ day: '2-digit', month: '2-digit', year: 'numeric' })} às ${at({ hour: '2-digit', minute: '2-digit' })}`;
  }
  return statusLabels[ticket.status];
}

function TicketCard({ ticket }: { ticket: TicketView }) {
  const headingId = `ingresso-${ticket.id}`;
  const [notice, setNotice] = useState<string | null>(null);
  // When the page opened: the API refuses a change after the Event starts anyway.
  const [openedAt] = useState(() => Date.now());
  const valid = ticket.status === 'Valid';
  const canChangeHolder = valid && openedAt < new Date(ticket.eventStartsAt).getTime();

  return (
    <article
      aria-labelledby={headingId}
      className="flex flex-col gap-4 rounded-card border-2 border-border bg-card p-6 sm:flex-row"
    >
      <div className="flex-1">
        <h2 id={headingId} className="font-display-caps text-xl">
          {ticket.eventName}
        </h2>
        <p className="text-sm">
          {`${formatEventDate(ticket.eventStartsAt, ticket.timeZone)} · ${formatEventTime(ticket.eventStartsAt, ticket.timeZone)}`}
        </p>
        <p className="text-sm text-muted-foreground">{`${ticket.venue} · ${ticket.city} - ${ticket.state}`}</p>
        <p className="mt-3 font-semibold">{ticket.ticketTypeName}</p>
        <p className="font-mono text-sm">{`Pedido ${ticket.orderCode}`}</p>
        <p className="mt-3 inline-block rounded-button border-2 border-border px-2 py-0.5 text-sm font-semibold">
          {statusText(ticket)}
        </p>
        <CancellationNote ticket={ticket} />
        <Holder ticket={ticket} editable={canChangeHolder} />
        {canChangeHolder && <RequestCancellation ticketId={ticket.id} />}
        {notice && (
          <p role="status" className="mt-3 text-sm font-semibold">
            {notice}
          </p>
        )}
      </div>
      {valid && ticket.qrCode && (
        <div className="flex shrink-0 flex-col items-center gap-3 self-center">
          <QRCodeSVG value={ticket.qrCode} size={160} role="img" aria-label="QR code do ingresso" />
          <p
            className="font-mono text-xs"
            title="Código do ingresso: digite na porta se a câmera não ler o QR"
          >
            {ticket.qrCode}
          </p>
          <RegenerateQr
            ticketId={ticket.id}
            onDone={() => {
              setNotice('Novo QR gerado. O anterior não vale mais.');
            }}
          />
        </div>
      )}
    </article>
  );
}

function holderText(ticket: TicketView): string {
  if (!ticket.holderName && !ticket.holderCpf) {
    return 'Titular não definido';
  }
  return ['Titular: ' + (ticket.holderName ?? 'sem nome'), ticket.holderCpf && `CPF ${ticket.holderCpf}`]
    .filter(Boolean)
    .join(' · ');
}

type HolderErrors = { name?: string; cpf?: string; form?: string };

interface HolderForm {
  name: string;
  cpf: string;
  removeCpf: boolean;
}

/** Who will use the Ticket, and (until the Event starts) a form to say so. */
function Holder({ ticket, editable }: { ticket: TicketView; editable: boolean }) {
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [errors, setErrors] = useState<HolderErrors>({});
  const save = useMutation({
    mutationFn: (body: { name: string; cpf: string | null }) => setTicketHolder(ticket.id, body),
    onSuccess: async (response) => {
      if (response.status === 200) {
        setEditing(false);
        setErrors({});
        await queryClient.invalidateQueries({ queryKey: getListMyTicketsQueryKey() });
      } else if (response.status === 400) {
        const fieldErrors = response.data.errors ?? {};
        const first = (field: string) =>
          Object.hasOwn(fieldErrors, field) ? fieldErrors[field][0] : undefined;
        setErrors({ name: first('Name'), cpf: first('Cpf') });
      } else {
        setErrors({ form: response.data.title ?? 'Não foi possível salvar o titular.' });
      }
    },
    onError: () => {
      setErrors({ form: 'Não foi possível salvar o titular. Tente de novo em instantes.' });
    },
  });

  const form = useForm<HolderForm>();
  // The API never sends the CPF back unmasked: a blank field keeps it (null), "Remover o CPF" sends an empty one.
  const submit = form.handleSubmit(({ name, cpf, removeCpf }) => {
    save.mutate({ name, cpf: removeCpf ? '' : cpf.trim() || null });
  });

  if (!editing) {
    return (
      <div className="mt-3 text-sm">
        <p>{holderText(ticket)}</p>
        {editable && (
          <Button
            variant="outline"
            size="sm"
            className="mt-2"
            onClick={() => {
              form.reset({ name: ticket.holderName ?? '', cpf: '', removeCpf: false });
              setEditing(true);
            }}
          >
            {ticket.holderName || ticket.holderCpf ? 'Alterar titular' : 'Definir titular'}
          </Button>
        )}
      </div>
    );
  }

  return (
    <form
      onSubmit={(event) => void submit(event)}
      noValidate
      className="mt-3 space-y-3"
      aria-label="Titular do ingresso"
    >
      <FormField
        id={`titular-nome-${ticket.id}`}
        {...form.register('name')}
        label="Nome do titular"
        maxLength={100}
        autoComplete="name"
        error={errors.name}
      />
      <FormField
        id={`titular-cpf-${ticket.id}`}
        {...form.register('cpf')}
        label="CPF do titular"
        inputMode="numeric"
        placeholder="000.000.000-00"
        maxLength={14}
        error={errors.cpf}
      />
      {ticket.holderCpf ? (
        <>
          <p className="text-xs text-muted-foreground">{`CPF atual: ${ticket.holderCpf}. Deixe em branco para mantê-lo.`}</p>
          <label className="flex items-center gap-2 text-sm">
            <input type="checkbox" {...form.register('removeCpf')} />
            Remover o CPF
          </label>
        </>
      ) : (
        <p className="text-xs text-muted-foreground">Ambos são opcionais. O CPF fica sempre mascarado.</p>
      )}
      {errors.form && (
        <p role="alert" className="text-sm font-semibold text-destructive">
          {errors.form}
        </p>
      )}
      <div className="flex gap-2">
        <Button type="submit" size="sm" disabled={save.isPending}>
          Salvar titular
        </Button>
        <Button
          type="button"
          variant="ghost"
          size="sm"
          onClick={() => {
            setEditing(false);
            setErrors({});
          }}
        >
          Cancelar
        </Button>
      </div>
    </form>
  );
}

/** Swaps a QR that may have leaked for a new one, after the Buyer confirms. */
function RegenerateQr({ ticketId, onDone }: { ticketId: string; onDone: () => void }) {
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [failed, setFailed] = useState(false);
  const regenerate = useMutation({
    mutationFn: () => regenerateTicketQr(ticketId),
    onSuccess: async (response) => {
      if (response.status !== 200) {
        setFailed(true);
        return;
      }
      setOpen(false);
      onDone();
      await queryClient.invalidateQueries({ queryKey: getListMyTicketsQueryKey() });
    },
    onError: () => {
      setFailed(true);
    },
  });

  return (
    <>
      <Button
        variant="outline"
        size="sm"
        onClick={() => {
          setFailed(false);
          setOpen(true);
        }}
      >
        Gerar novo QR
      </Button>
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent>
          <DialogTitle>Gerar novo QR?</DialogTitle>
          <DialogDescription>
            Use se achar que o QR vazou. O QR atual deixa de funcionar na hora, inclusive prints e cópias.
          </DialogDescription>
          {failed && (
            <p role="alert" className="mt-3 text-sm font-semibold text-destructive">
              Não foi possível gerar um novo QR. Tente de novo em instantes.
            </p>
          )}
          <div className="mt-6 flex justify-end gap-2">
            <DialogClose asChild>
              <Button variant="ghost">Manter o atual</Button>
            </DialogClose>
            <Button
              disabled={regenerate.isPending}
              onClick={() => {
                regenerate.mutate();
              }}
            >
              Gerar novo QR
            </Button>
          </div>
        </DialogContent>
      </Dialog>
    </>
  );
}

/** Where the Ticket's cancellation stands: waiting, refused and why, or its price on its way back. */
function CancellationNote({ ticket }: { ticket: TicketView }) {
  const { cancellation, refund } = ticket;
  if (refund) {
    const amount = formatBrl(refund.amount);
    return (
      <p className="mt-2 text-sm">
        {refund.status === 'Completed'
          ? `${amount} devolvidos via Pix.`
          : refund.status === 'Failed'
            ? `Não foi possível devolver ${amount}. Fale com a gente pelo e-mail do pedido.`
            : `Devolução de ${amount} em andamento.`}
      </p>
    );
  }

  if (ticket.status === 'CancellationRequested') {
    return (
      <p className="mt-2 text-sm text-muted-foreground">
        Aguardando a análise do administrador. Enquanto isso, o ingresso não pode ser usado.
      </p>
    );
  }

  if (ticket.status === 'Valid' && cancellation?.status === 'Refused') {
    return <p className="mt-2 text-sm">{`Cancelamento recusado: ${cancellation.refusalReason ?? ''}`}</p>;
  }

  return null;
}

/** Asks to cancel a Valid Ticket, with an optional reason, after the Buyer confirms. */
function RequestCancellation({ ticketId }: { ticketId: string }) {
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState('');
  const [failure, setFailure] = useState<string | null>(null);
  const request = useMutation({
    mutationFn: () => requestTicketCancellation(ticketId, { reason: reason.trim() || null }),
    onSuccess: async (response) => {
      if (response.status !== 200) {
        setFailure(
          response.status === 409
            ? 'Este ingresso não pode mais ser cancelado: o evento já começou ou ele mudou de situação.'
            : 'Não foi possível solicitar o cancelamento. Tente de novo em instantes.',
        );
        return;
      }
      setOpen(false);
      await queryClient.invalidateQueries({ queryKey: getListMyTicketsQueryKey() });
    },
    onError: () => {
      setFailure('Não foi possível solicitar o cancelamento. Tente de novo em instantes.');
    },
  });

  return (
    <>
      <Button
        variant="ghost"
        size="sm"
        className="mt-3 px-0 underline"
        onClick={() => {
          setFailure(null);
          setOpen(true);
        }}
      >
        Solicitar cancelamento
      </Button>
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent>
          <DialogTitle>Solicitar o cancelamento?</DialogTitle>
          <DialogDescription>
            Um administrador analisa o pedido. Aprovado, o ingresso é cancelado e o valor dele volta para você
            via Pix. Até a decisão, o ingresso não pode ser usado.
          </DialogDescription>
          <label className="mt-4 grid gap-1 text-sm font-semibold">
            Motivo (opcional)
            <textarea
              className="min-h-20 rounded-button border-2 border-border bg-card p-2 font-normal"
              maxLength={500}
              value={reason}
              onChange={(event) => {
                setReason(event.target.value);
              }}
            />
          </label>
          {failure && (
            <p role="alert" className="mt-3 text-sm font-semibold text-destructive">
              {failure}
            </p>
          )}
          <div className="mt-6 flex justify-end gap-2">
            <DialogClose asChild>
              <Button variant="ghost">Manter o ingresso</Button>
            </DialogClose>
            <Button
              disabled={request.isPending}
              onClick={() => {
                request.mutate();
              }}
            >
              Solicitar cancelamento
            </Button>
          </div>
        </DialogContent>
      </Dialog>
    </>
  );
}
