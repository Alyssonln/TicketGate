import { useGetDemoSettings } from '../../api/generated/demo/demo';
import type { DemoSettings } from '../../api/generated/model';

/** The demo's settings when this is the demo (DemoMode); null otherwise, or while unknown. */
export function useDemo(): DemoSettings | null {
  const settings = useGetDemoSettings({
    query: {
      select: (response): DemoSettings | null => (response.data.enabled ? response.data : null),
      staleTime: Infinity,
    },
  });
  return settings.data ?? null;
}

/** The Fake Bank's page that pays this Order's Charge (its txid is the Order's id in hex). */
export function fakeBankPaymentUrl(fakeBankUrl: string, orderId: string): string {
  const base = fakeBankUrl.endsWith('/') ? fakeBankUrl : `${fakeBankUrl}/`;
  return new URL(`simulador/${orderId.replaceAll('-', '')}`, base).toString();
}
