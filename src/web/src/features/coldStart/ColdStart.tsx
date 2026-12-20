import { useIsFetching, useIsMutating, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';

/** An answer slower than this is not the network: the server was asleep. */
const SlowAfterMs = 3000;

/**
 * The demo's servers sleep while nobody uses them (ADR 0004), and the first answer after that takes a few seconds.
 * Says so instead of leaving the page looking broken: the whole screen while nothing has loaded yet, a corner of it
 * when the page is already there.
 */
export function ColdStart() {
  const fetching = useIsFetching();
  const mutating = useIsMutating();

  // Mounted while anything is in flight, so each wait starts its own count.
  return fetching + mutating > 0 ? <SlowAnswer /> : null;
}

function SlowAnswer() {
  const queryClient = useQueryClient();
  const [slow, setSlow] = useState(false);
  const [firstLoad, setFirstLoad] = useState(false);

  useEffect(() => {
    const timer = setTimeout(() => {
      const anythingLoaded = queryClient
        .getQueryCache()
        .getAll()
        .some((query) => query.state.status === 'success');
      setFirstLoad(!anythingLoaded);
      setSlow(true);
    }, SlowAfterMs);
    return () => {
      clearTimeout(timer);
    };
  }, [queryClient]);

  if (!slow) {
    return null;
  }

  return (
    <div
      role="status"
      className={
        firstLoad
          ? 'fixed inset-0 z-50 flex items-center justify-center bg-background p-5'
          : 'fixed right-5 bottom-5 left-5 z-50 sm:left-auto sm:max-w-sm'
      }
    >
      <div className="rounded-card border-2 border-border bg-card p-6">
        <p className="font-display-caps text-2xl">
          <span className="highlight">Acordando</span> o servidor…
        </p>
        <p className="mt-2 text-sm text-muted-foreground">
          Ele dorme quando ninguém está usando. A primeira resposta pode levar alguns segundos.
        </p>
      </div>
    </div>
  );
}
