import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';
import type { Location } from 'react-router';
import { getGetMeQueryKey, useGetMe } from '../../api/generated/me/me';
import type { Account } from '../../api/generated/model';

/**
 * Who is signed in, from GET /api/me (401 means nobody). The session itself is an HttpOnly cookie
 * the SPA never sees (ADR 0003).
 */
export function useSession() {
  const me = useGetMe({
    query: {
      select: (response): Account | null => (response.status === 200 ? response.data : null),
      staleTime: 60_000,
    },
  });
  return { isPending: me.isPending, account: me.data ?? null };
}

/** After signing in, up or out: ask the API again who is signed in. */
export function useRefreshSession() {
  const queryClient = useQueryClient();
  return useCallback(() => queryClient.invalidateQueries({ queryKey: getGetMeQueryKey() }), [queryClient]);
}

export function isAdmin(account: Account | null): boolean {
  return account?.roles.includes('Admin') ?? false;
}

/** "/entrar?voltar=/meus-ingressos": sign in, then come back here. */
export function signInPath(from: Pick<Location, 'pathname' | 'search'>): string {
  return `/entrar?voltar=${encodeURIComponent(from.pathname + from.search)}`;
}

/** Where to go after signing in: only a path of this site (never "//other.site" or "https://…"). */
export function safeReturnPath(value: string | null): string {
  return value?.startsWith('/') && !value.startsWith('//') && !value.startsWith('/\\') ? value : '/';
}
