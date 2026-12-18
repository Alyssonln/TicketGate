import { useEffect, useRef, useState, type SubmitEvent } from 'react';
import { useListAdminEvents } from '../../api/generated/admin-events/admin-events';
import { useCheckInTicket } from '../../api/generated/admin-check-in/admin-check-in';
import type { AdminEventListItem, CheckInRefusal, CheckInResult } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { Input } from '../../components/ui/input';
import { cn } from '../../lib/cn';
import { okBody } from '../catalog/responses';
import { adminButton } from './adminStyles';

/** The browser's own QR reader, where it has one (Chrome on Android and macOS, for instance). */
interface BarcodeDetectorLike {
  detect: (source: HTMLVideoElement) => Promise<{ rawValue: string }[]>;
}
type BarcodeDetectorConstructor = new (options: { formats: string[] }) => BarcodeDetectorLike;

function barcodeDetector(): BarcodeDetectorConstructor | null {
  const candidate = (globalThis as { BarcodeDetector?: BarcodeDetectorConstructor }).BarcodeDetector;
  return candidate ?? null;
}

/**
 * A time at the door, by the venue's clock (where the door is, whatever the device says): "20/03 às 21:42", or just
 * "21:42" when <paramref name="todayOnly"/> and it is today there.
 */
function formatAtVenue(instant: string, timeZone: string, todayOnly = false): string {
  const part = (options: Intl.DateTimeFormatOptions, date = new Date(instant)) =>
    new Intl.DateTimeFormat('pt-BR', { ...options, timeZone }).format(date);
  const day = { day: '2-digit', month: '2-digit' } as const;
  const time = part({ hour: '2-digit', minute: '2-digit' });
  return todayOnly && part(day) === part(day, new Date()) ? time : `${part(day)} às ${time}`;
}

/** "Check-in abre às 18:00" today, "Check-in abre em 20/03 às 18:00" on another day. */
function opensText(when: string): string {
  return when.includes(' às ') ? `Check-in abre em ${when}` : `Check-in abre às ${when}`;
}

function refusalText(result: CheckInResult, timeZone: string): string {
  const texts: Record<NonNullable<CheckInRefusal>, string> = {
    NotFound: 'Ingresso não encontrado',
    OtherEvent: 'Ingresso de outro evento',
    AlreadyUsed: result.checkedInAt
      ? `Já utilizado em ${formatAtVenue(result.checkedInAt, timeZone)}`
      : 'Ingresso já utilizado',
    Cancelled: 'Ingresso cancelado',
    CancellationPending: 'Cancelamento pendente',
    NotOpenYet: result.opensAt
      ? opensText(formatAtVenue(result.opensAt, timeZone, true))
      : 'Check-in ainda não abriu',
    EventEnded: 'Evento encerrado',
  };
  return result.refusal ? texts[result.refusal] : 'Entrada recusada';
}

/**
 * The door: pick the Event, then scan QRs with the camera (where the browser can read them) or type the code. Each
 * scan answers at once: a big green confirmation with the Ticket Type and the Holder, or why it is refused.
 */
export function CheckInPage() {
  const events = useListAdminEvents({ query: { select: okBody } });
  const published = events.data?.filter((event) => event.status === 'Published') ?? [];
  const [eventId, setEventId] = useState('');
  const event = published.find((candidate) => candidate.id === eventId);

  return (
    <>
      <h1 className="text-2xl font-semibold tracking-tight">Check-in</h1>
      <label className="mt-6 grid max-w-md gap-1 text-sm">
        <span className="font-medium">Evento</span>
        <select
          className="h-9 rounded-button border border-input bg-background px-2"
          value={eventId}
          onChange={(change) => {
            setEventId(change.target.value);
          }}
        >
          <option value="">Escolha o evento</option>
          {published.map((candidate) => (
            <option key={candidate.id} value={candidate.id}>
              {candidate.name}
            </option>
          ))}
        </select>
      </label>
      {event ? (
        <Door key={event.id} event={event} />
      ) : (
        <p className="mt-4 text-sm text-muted-foreground">
          Escolha o evento para começar a ler os ingressos.
        </p>
      )}
    </>
  );
}

function Door({ event }: { event: AdminEventListItem }) {
  const checkIn = useCheckInTicket();
  const [code, setCode] = useState('');
  const [result, setResult] = useState<CheckInResult | null>(null);
  const [failure, setFailure] = useState<string | null>(null);

  async function scan(scanned: string) {
    const trimmed = scanned.trim();
    if (trimmed === '' || checkIn.isPending) {
      return;
    }
    setFailure(null);
    try {
      const response = await checkIn.mutateAsync({ data: { eventId: event.id, code: trimmed } });
      if (response.status === 200) {
        setResult(response.data);
        setCode('');
        return;
      }
    } catch {
      // Told below, like an unexpected answer.
    }
    setResult(null);
    setFailure('Não foi possível validar agora. Tente de novo.');
  }

  function submit(submitEvent: SubmitEvent<HTMLFormElement>) {
    submitEvent.preventDefault();
    void scan(code);
  }

  return (
    <div className="mt-6 grid gap-6 md:grid-cols-2">
      <div className="space-y-4">
        <Camera onCode={(scanned) => void scan(scanned)} />
        <form onSubmit={submit} className="flex flex-wrap items-end gap-3 text-sm">
          <label className="grid gap-1">
            <span className="font-medium">Código do ingresso</span>
            <Input
              className="h-9 w-72 font-mono"
              value={code}
              autoComplete="off"
              onChange={(change) => {
                setCode(change.target.value);
              }}
            />
          </label>
          <Button type="submit" size="sm" className={adminButton} disabled={checkIn.isPending}>
            Validar
          </Button>
        </form>
        {failure && (
          <p role="alert" className="text-sm font-medium text-destructive">
            {failure}
          </p>
        )}
      </div>
      <div role="status" aria-label="Resultado da leitura" aria-live="assertive">
        {result && <Outcome result={result} timeZone={event.timeZone} />}
      </div>
    </div>
  );
}

function Outcome({ result, timeZone }: { result: CheckInResult; timeZone: string }) {
  return (
    <div
      className={cn(
        'rounded-card border-2 p-6 text-center',
        result.accepted ? 'border-green-700 bg-green-600 text-white' : 'border-red-800 bg-red-700 text-white',
      )}
    >
      <p className="text-3xl font-bold">{result.accepted ? 'Entrada liberada' : 'Entrada recusada'}</p>
      {!result.accepted && <p className="mt-2 text-xl font-semibold">{refusalText(result, timeZone)}</p>}
      {result.ticketTypeName && <p className="mt-4 text-2xl font-semibold">{result.ticketTypeName}</p>}
      {result.accepted && (
        <p className="mt-1 text-lg">
          {result.holderName ? `Titular: ${result.holderName}` : 'Titular não informado'}
        </p>
      )}
    </div>
  );
}

/** Reads QRs with the device's camera where the browser can; otherwise says so (the typed code always works). */
function Camera({ onCode }: { onCode: (code: string) => void }) {
  const Detector = barcodeDetector();
  const videoRef = useRef<HTMLVideoElement>(null);
  const [on, setOn] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const onCodeRef = useRef(onCode);

  useEffect(() => {
    onCodeRef.current = onCode;
  }, [onCode]);

  useEffect(() => {
    if (!on || !Detector) {
      return;
    }

    let stream: MediaStream | null = null;
    let stopped = false;
    let last = '';
    let forget: ReturnType<typeof setTimeout> | undefined;
    const detector = new Detector({ formats: ['qr_code'] });

    const loop = async () => {
      const video = videoRef.current;
      while (!stopped && video) {
        try {
          const found = (await detector.detect(video)).at(0);
          // The same QR stays in front of the camera for a while: read it once.
          if (found && found.rawValue !== last) {
            last = found.rawValue;
            onCodeRef.current(found.rawValue);
            clearTimeout(forget);
            forget = setTimeout(() => {
              last = '';
            }, 3000);
          }
        } catch {
          // A frame that could not be read: try the next one.
        }
        await new Promise((resolve) => setTimeout(resolve, 250));
      }
    };

    navigator.mediaDevices
      .getUserMedia({ video: { facingMode: 'environment' } })
      .then(async (media) => {
        stream = media;
        if (stopped || !videoRef.current) {
          media.getTracks().forEach((track) => {
            track.stop();
          });
          return;
        }
        videoRef.current.srcObject = media;
        await videoRef.current.play();
        await loop();
      })
      .catch(() => {
        // Stopped while it was opening: nothing went wrong.
        if (stopped) {
          return;
        }
        setError('Não foi possível abrir a câmera. Confira a permissão do navegador ou digite o código.');
        setOn(false);
      });

    return () => {
      stopped = true;
      clearTimeout(forget);
      stream?.getTracks().forEach((track) => {
        track.stop();
      });
    };
  }, [on, Detector]);

  if (!Detector) {
    return (
      <p className="text-sm text-muted-foreground">
        Este navegador não lê QR pela câmera: digite o código que aparece abaixo do QR, ou use o Chrome no
        celular.
      </p>
    );
  }

  return (
    <div className="space-y-2">
      {on && <video ref={videoRef} muted playsInline className="aspect-video w-full rounded-card bg-black" />}
      <Button
        size="sm"
        variant="outline"
        className={adminButton}
        onClick={() => {
          setError(null);
          setOn((current) => !current);
        }}
      >
        {on ? 'Parar a câmera' : 'Ler QR com a câmera'}
      </Button>
      {error && (
        <p role="alert" className="text-sm font-medium text-destructive">
          {error}
        </p>
      )}
    </div>
  );
}
