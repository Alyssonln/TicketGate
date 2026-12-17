import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useLocation, useNavigate } from 'react-router';
import { getGetEventQueryKey } from '../../api/generated/events/events';
import { placeOrder } from '../../api/generated/orders/orders';
import type { TicketTypeAvailability } from '../../api/generated/model';
import { signInPath, useSession } from '../account/session';

interface RemainingStock {
  ticketTypeId: string;
  name: string;
  available: number;
}

/** What the API says when it refuses an Order, as the Buyer should read it. */
function refusalMessage(status: number, data: unknown, quantity: number): string {
  const problem = (typeof data === 'object' && data !== null ? data : {}) as {
    title?: string;
    code?: string;
    remaining?: RemainingStock[];
  };

  if (problem.code === 'StockUnavailable') {
    const short = problem.remaining?.find((stock) => stock.available < quantity);
    if (short) {
      const left = short.available === 0 ? 'esgotou' : `restam só ${String(short.available)}`;
      return `${short.name} acabou de ser reservado por outra pessoa: ${left}. Escolha outra opção ou reduza a quantidade.`;
    }
  }

  if (status === 401) {
    return 'Sua sessão acabou. Entre de novo para comprar.';
  }

  return problem.title ?? 'Não foi possível criar o pedido agora. Tente de novo em instantes.';
}

/**
 * Placing an Order from an Event's page, then opening its checkout. A Buyer who is not signed in signs in
 * first and comes back. One idempotency key per visit and quantity, so a double click never orders twice.
 */
export function usePlaceOrder(eventId: string, quantity: number | null) {
  const session = useSession();
  const navigate = useNavigate();
  const location = useLocation();
  const queryClient = useQueryClient();
  const [refusal, setRefusal] = useState<string | null>(null);
  // One key per quantity: a retry of the same choice is the same request.
  const attempt = useRef<{ quantity: number; key: string } | null>(null);

  const order = useMutation({
    mutationFn: ({
      ticketType,
      count,
      key,
    }: {
      ticketType: TicketTypeAvailability;
      count: number;
      key: string;
    }) =>
      placeOrder(
        { eventId, items: [{ ticketTypeId: ticketType.id, quantity: count }] },
        { headers: { 'Idempotency-Key': key } },
      ),
  });

  const buy = async (ticketType: TicketTypeAvailability) => {
    if (quantity === null) {
      return;
    }
    if (!session.account) {
      await navigate(signInPath(location));
      return;
    }

    setRefusal(null);
    if (attempt.current?.quantity !== quantity) {
      attempt.current = { quantity, key: crypto.randomUUID() };
    }
    const response = await order.mutateAsync({ ticketType, count: quantity, key: attempt.current.key });
    if (response.status === 200 || response.status === 201) {
      await navigate(`/pedidos/${response.data.id}`);
      return;
    }

    setRefusal(refusalMessage(response.status, response.data, quantity));
    // What is left changed: show it.
    await queryClient.invalidateQueries({ queryKey: getGetEventQueryKey(eventId) });
  };

  return { buy, buying: order.isPending, refusal };
}
