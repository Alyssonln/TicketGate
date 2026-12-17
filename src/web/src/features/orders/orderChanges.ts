import { type HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

/**
 * Real-time news of the signed-in Buyer's Orders, from the API's SignalR hub (same origin, so the session cookie
 * authenticates it). The hub only says which Order changed; the page reads it again. If the connection cannot be
 * made, nothing breaks: the checkout also polls.
 */

type Listener = (orderId: string) => void;

const HubUrl = '/api/hubs/orders';
const listeners = new Set<Listener>();
let connection: HubConnection | null = null;

function connect(): HubConnection {
  const hub = new HubConnectionBuilder()
    .withUrl(HubUrl)
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();
  hub.on('OrderChanged', (orderId: string) => {
    for (const listener of listeners) {
      listener(orderId);
    }
  });
  hub.start().catch(() => {
    // No real time (offline, proxy without WebSockets…): polling keeps the page right.
  });
  return hub;
}

/** Calls `listener` with the id of each of the Buyer's Orders that changes; returns how to stop. */
export function subscribeToOrderChanges(listener: Listener): () => void {
  listeners.add(listener);
  connection ??= connect();
  return () => {
    listeners.delete(listener);
    if (listeners.size === 0 && connection) {
      void connection.stop();
      connection = null;
    }
  };
}
