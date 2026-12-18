import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import {
  approveCancellation,
  getListPendingCancellationsQueryKey,
  refuseCancellation,
  useListPendingCancellations,
} from '../../api/generated/admin-cancellations/admin-cancellations';
import type { PendingCancellation } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { formatBrl, formatEventDate } from '../catalog/format';
import { okBody } from '../catalog/responses';
import { adminButton } from './adminStyles';
import { DecisionDialog } from './DecisionDialog';
import { formatInstant } from './labels';

/** The queue of Solicitações de Cancelamento, oldest first: approve (cancel and refund) or refuse with a reason. */
export function AdminCancellationsPage() {
  const requests = useListPendingCancellations({ query: { select: okBody } });

  return (
    <>
      <h1 className="text-2xl font-semibold tracking-tight">Cancelamentos</h1>
      <p className="mt-1 text-sm text-muted-foreground">
        Solicitações pendentes, das mais antigas para as mais novas. As que ainda estiverem aqui quando o
        evento começar são recusadas automaticamente.
      </p>
      <section className="mt-6 rounded-card border border-border">
        {requests.isPending && (
          <p role="status" className="p-4">
            Carregando solicitações…
          </p>
        )}
        {requests.isError && (
          <p role="alert" className="p-4">
            Não foi possível carregar as solicitações.
          </p>
        )}
        {requests.isSuccess &&
          (requests.data.length === 0 ? (
            <p className="p-4 text-muted-foreground">Nenhuma solicitação pendente.</p>
          ) : (
            <table className="w-full text-left text-sm">
              <thead className="text-muted-foreground">
                <tr>
                  <th className="px-4 py-2 font-medium">Ingresso</th>
                  <th className="px-4 py-2 font-medium">Comprador</th>
                  <th className="px-4 py-2 font-medium">Motivo</th>
                  <th className="px-4 py-2 font-medium">Pedida em</th>
                  <th className="px-4 py-2 font-medium">
                    <span className="sr-only">Decisão</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {requests.data.map((request) => (
                  <RequestRow key={request.id} request={request} />
                ))}
              </tbody>
            </table>
          ))}
      </section>
    </>
  );
}

function RequestRow({ request }: { request: PendingCancellation }) {
  const queryClient = useQueryClient();
  const [deciding, setDeciding] = useState<'approve' | 'refuse' | null>(null);
  const [failure, setFailure] = useState<string | null>(null);
  const decide = useMutation({
    mutationFn: (reason: string) =>
      deciding === 'approve' ? approveCancellation(request.id) : refuseCancellation(request.id, { reason }),
    onSuccess: async (response) => {
      if (response.status !== 204) {
        setFailure(
          response.status === 409
            ? 'Esta solicitação já foi decidida ou o evento já começou.'
            : 'Não foi possível registrar a decisão. Tente de novo.',
        );
        await queryClient.invalidateQueries({ queryKey: getListPendingCancellationsQueryKey() });
        return;
      }
      setDeciding(null);
      await queryClient.invalidateQueries({ queryKey: getListPendingCancellationsQueryKey() });
    },
    onError: () => {
      setFailure('Não foi possível registrar a decisão. Tente de novo.');
    },
  });

  function open(decision: 'approve' | 'refuse') {
    setFailure(null);
    setDeciding(decision);
  }

  return (
    <tr className="border-t border-border align-top">
      <td className="px-4 py-2">
        <span className="font-medium">{request.eventName}</span>
        <span className="block text-xs text-muted-foreground">
          {`${formatEventDate(request.eventStartsAt, request.timeZone)} · ${request.ticketTypeName} · ${formatBrl(request.unitPrice)}`}
        </span>
        <span className="block font-mono text-xs">{request.orderCode}</span>
      </td>
      <td className="px-4 py-2">
        {request.buyerName}
        <span className="block text-xs text-muted-foreground">{request.buyerEmail}</span>
        {request.holderName && (
          <span className="block text-xs text-muted-foreground">{`Titular: ${request.holderName}`}</span>
        )}
      </td>
      <td className="px-4 py-2">
        {request.reason ?? <span className="text-muted-foreground">Não informado</span>}
      </td>
      <td className="px-4 py-2 tabular-nums">{formatInstant(request.requestedAt)}</td>
      <td className="px-4 py-2">
        <div className="flex justify-end gap-2">
          <Button
            size="sm"
            className={adminButton}
            onClick={() => {
              open('approve');
            }}
          >
            Aprovar
          </Button>
          <Button
            size="sm"
            variant="outline"
            className={adminButton}
            onClick={() => {
              open('refuse');
            }}
          >
            Recusar
          </Button>
        </div>
        <DecisionDialog
          open={deciding === 'approve'}
          onOpenChange={(next) => {
            setDeciding(next ? 'approve' : null);
          }}
          title="Aprovar o cancelamento?"
          description={`O ingresso é cancelado, a unidade volta à venda e ${formatBrl(request.unitPrice)} voltam para ${request.buyerName} via Pix.`}
          confirmLabel="Aprovar e devolver"
          pending={decide.isPending}
          failure={failure}
          onConfirm={(reason) => {
            decide.mutate(reason);
          }}
        />
        <DecisionDialog
          open={deciding === 'refuse'}
          onOpenChange={(next) => {
            setDeciding(next ? 'refuse' : null);
          }}
          title="Recusar o cancelamento?"
          description="O ingresso volta a valer, com o QR de antes. O comprador vê o motivo."
          confirmLabel="Recusar"
          reasonLabel="Motivo (o comprador vê)"
          pending={decide.isPending}
          failure={failure}
          onConfirm={(reason) => {
            decide.mutate(reason);
          }}
        />
      </td>
    </tr>
  );
}
