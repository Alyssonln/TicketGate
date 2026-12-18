import type { EventStatus, OrderStatus, TicketStatus, TimelineKind } from '../../api/generated/model';

export const statusLabels: Record<EventStatus, string> = { Draft: 'Rascunho', Published: 'Publicado' };

export const orderStatusLabels: Record<OrderStatus, string> = {
  AwaitingPayment: 'Aguardando pagamento',
  Paid: 'Pago',
  Expired: 'Expirado',
  Cancelled: 'Cancelado',
};

export const ticketStatusLabels: Record<TicketStatus, string> = {
  Valid: 'Válido',
  CheckedIn: 'Utilizado',
  CancellationRequested: 'Cancelamento pendente',
  Cancelled: 'Cancelado',
};

export const timelineLabels: Record<TimelineKind, string> = {
  OrderPlaced: 'Pedido criado',
  ChargeIssued: 'Cobrança Pix emitida',
  PixReceived: 'Pix recebido (webhook)',
  PixReconciled: 'Pix recuperado (reconciliação)',
  Paid: 'Pago',
  TicketsIssued: 'Ingressos emitidos',
  DuplicatePixIgnored: 'Webhook repetido ignorado',
  Expired: 'Reserva expirada',
  Cancelled: 'Pedido cancelado',
  RefundRequested: 'Devolução solicitada',
  RefundCompleted: 'Devolução concluída',
  AdminAction: 'Ação de administrador',
};

/** Operational instants (when something happened) in the browser's time zone: "16/12/2026 09:03:30". */
export function formatInstant(instant: string): string {
  return new Intl.DateTimeFormat('pt-BR', { dateStyle: 'short', timeStyle: 'medium' }).format(
    new Date(instant),
  );
}

/** A calendar day as the API sends it ("2026-12-16"), shown as "16/12". */
export function formatDay(date: string): string {
  const [, month, day] = date.split('-');
  return `${day}/${month}`;
}
