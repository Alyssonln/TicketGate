import { zodResolver } from '@hookform/resolvers/zod';
import { useQueryClient } from '@tanstack/react-query';
import { useState, type ChangeEvent, type ReactNode } from 'react';
import { useFieldArray, useForm, type FieldPath } from 'react-hook-form';
import { Link, useNavigate, useParams } from 'react-router';
import {
  getGetAdminEventQueryKey,
  getListAdminEventsQueryKey,
  useCreateAdminEvent,
  useGetAdminEvent,
  usePublishAdminEvent,
  useUnpublishAdminEvent,
  useUpdateAdminEvent,
  useUploadAdminEventCover,
} from '../../api/generated/admin-events/admin-events';
import type { AdminEventDetails, PublicationRequirement } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { Input, Label, NativeSelect, Textarea } from '../../components/ui/input';
import { cn } from '../../lib/cn';
import { categoryList } from '../catalog/categories';
import { okBody } from '../catalog/responses';
import { adminButton } from './adminStyles';
import { statusLabels } from './labels';
import {
  emptyEventForm,
  emptyTicketType,
  eventFormSchema,
  formFromEvent,
  formPath,
  requestFromForm,
  states,
  timeZones,
  type EventFormValues,
} from './eventForm';

const MaxCoverBytes = 2 * 1024 * 1024;
const coverTypes = ['image/jpeg', 'image/png', 'image/webp'];

/** Creates an Event (/admin/eventos/novo) or edits one (/admin/eventos/:id), with its cover and publication. */
export function EventEditorPage() {
  const { id } = useParams();
  const event = useGetAdminEvent(id ?? '', { query: { enabled: Boolean(id), select: okBody } });

  if (!id) {
    return (
      <>
        <BackLink />
        <h1 className="mt-2 text-2xl font-semibold tracking-tight">Novo evento</h1>
        <EventForm initial={emptyEventForm} />
      </>
    );
  }

  if (event.isPending) {
    return <p role="status">Carregando o evento…</p>;
  }

  if (event.isError) {
    return (
      <>
        <BackLink />
        <p role="alert" className="mt-4">
          Evento não encontrado.
        </p>
      </>
    );
  }

  return (
    <>
      <BackLink />
      <div className="mt-2 flex flex-wrap items-center gap-3">
        <h1 className="text-2xl font-semibold tracking-tight">{event.data.name}</h1>
        <span className="rounded-full border border-border px-2.5 py-0.5 text-xs font-medium">
          {statusLabels[event.data.status]}
        </span>
      </div>
      <PublishPanel event={event.data} />
      <CoverPanel event={event.data} />
      <EventForm key={event.data.id} initial={formFromEvent(event.data)} eventId={event.data.id} />
    </>
  );
}

function BackLink() {
  return (
    <Link to="/admin" className="text-sm text-muted-foreground hover:underline">
      ← Eventos
    </Link>
  );
}

function useRefreshEvent(eventId: string) {
  const queryClient = useQueryClient();
  return async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: getGetAdminEventQueryKey(eventId) }),
      queryClient.invalidateQueries({ queryKey: getListAdminEventsQueryKey() }),
    ]);
  };
}

function problemTitle(data: unknown): string | null {
  return typeof data === 'object' && data !== null && 'title' in data && typeof data.title === 'string'
    ? data.title
    : null;
}

function problemErrors(data: unknown): Partial<Record<string, string[]>> {
  return typeof data === 'object' && data !== null && 'errors' in data && data.errors ? data.errors : {};
}

const requirementLabels: Record<PublicationRequirement, string> = {
  TicketType: 'ao menos um tipo de ingresso',
  Cover: 'imagem de capa',
};

function joinAnd(parts: string[]): string {
  return parts.length <= 1 ? parts.join('') : `${parts.slice(0, -1).join(', ')} e ${parts[parts.length - 1]}`;
}

function PublishPanel({ event }: { event: AdminEventDetails }) {
  const publish = usePublishAdminEvent();
  const unpublish = useUnpublishAdminEvent();
  const refresh = useRefreshEvent(event.id);
  const [refusal, setRefusal] = useState<string | null>(null);

  if (event.status === 'Published') {
    const takeOff = async () => {
      setRefusal(null);
      const response = await unpublish.mutateAsync({ id: event.id });
      if (response.status === 204) {
        await refresh();
        return;
      }
      setRefusal(problemTitle(response.data) ?? 'Não foi possível despublicar agora. Tente de novo.');
    };

    return (
      <Panel title="Publicação">
        <p className="text-sm text-muted-foreground">
          O evento está no catálogo. Só dá para despublicar enquanto ninguém tiver feito pedidos.
        </p>
        {refusal && <ErrorBox>{refusal}</ErrorBox>}
        <Button
          size="sm"
          variant="outline"
          className={cn(adminButton, 'mt-3')}
          onClick={() => void takeOff()}
          disabled={unpublish.isPending}
        >
          Despublicar
        </Button>
      </Panel>
    );
  }

  const missing = event.missingForPublication.map((requirement) => requirementLabels[requirement]);

  const submit = async () => {
    setRefusal(null);
    const response = await publish.mutateAsync({ id: event.id });
    if (response.status === 204) {
      await refresh();
      return;
    }
    setRefusal(problemTitle(response.data) ?? 'Não foi possível publicar agora. Tente de novo.');
  };

  return (
    <Panel title="Publicação">
      <p className="text-sm text-muted-foreground">
        {missing.length > 0
          ? `Falta para publicar: ${joinAnd(missing)}.`
          : 'Tudo pronto: ao publicar, o evento aparece no catálogo.'}
      </p>
      {refusal && <ErrorBox>{refusal}</ErrorBox>}
      <Button
        size="sm"
        className={cn(adminButton, 'mt-3')}
        onClick={() => void submit()}
        disabled={publish.isPending}
      >
        Publicar
      </Button>
    </Panel>
  );
}

function CoverPanel({ event }: { event: AdminEventDetails }) {
  const upload = useUploadAdminEventCover();
  const refresh = useRefreshEvent(event.id);
  const [error, setError] = useState<string | null>(null);

  const choose = async (change: ChangeEvent<HTMLInputElement>) => {
    const file = change.target.files?.[0];
    change.target.value = '';
    if (!file) {
      return;
    }
    setError(null);
    if (file.size > MaxCoverBytes) {
      setError('A imagem de capa pode ter no máximo 2 MB.');
      return;
    }
    if (!coverTypes.includes(file.type)) {
      setError('Envie uma imagem JPEG, PNG ou WebP.');
      return;
    }

    const response = await upload.mutateAsync({ id: event.id, data: { file } });
    if (response.status === 204) {
      await refresh();
      return;
    }
    setError(
      problemErrors(response.data).File?.[0] ??
        problemTitle(response.data) ??
        'Não foi possível enviar a imagem. Tente de novo.',
    );
  };

  return (
    <Panel title="Capa">
      <div className="flex flex-wrap items-start gap-4">
        {event.coverImageId ? (
          <img
            src={`/api/images/${event.coverImageId}`}
            alt={`Capa de ${event.name}`}
            className="aspect-video w-64 rounded-button border border-border object-cover"
          />
        ) : (
          <div className="flex aspect-video w-64 items-center justify-center rounded-button border border-dashed border-border text-sm text-muted-foreground">
            Sem capa
          </div>
        )}
        <div className="space-y-2">
          <Label htmlFor="cover">Imagem de capa</Label>
          <Input
            id="cover"
            type="file"
            accept={coverTypes.join(',')}
            onChange={(change) => void choose(change)}
            disabled={upload.isPending}
            aria-describedby="cover-hint"
          />
          <p id="cover-hint" className="text-xs text-muted-foreground">
            JPEG, PNG ou WebP de até 2 MB. Uma nova imagem substitui a anterior.
          </p>
          {error && <ErrorBox>{error}</ErrorBox>}
        </div>
      </div>
    </Panel>
  );
}

function EventForm({ initial, eventId }: { initial: EventFormValues; eventId?: string }) {
  const navigate = useNavigate();
  const create = useCreateAdminEvent();
  const update = useUpdateAdminEvent();
  const refresh = useRefreshEvent(eventId ?? '');
  const [refusal, setRefusal] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const form = useForm<EventFormValues>({ resolver: zodResolver(eventFormSchema), defaultValues: initial });
  const ticketTypes = useFieldArray({ control: form.control, name: 'ticketTypes', keyName: 'key' });
  const errors = form.formState.errors;

  const submit = form.handleSubmit(async (values) => {
    setRefusal(null);
    setSaved(false);
    const data = requestFromForm(values);
    const response = eventId
      ? await update.mutateAsync({ id: eventId, data })
      : await create.mutateAsync({ data });

    if (response.status === 201) {
      await navigate(`/admin/eventos/${response.data.id}`, { replace: true });
      return;
    }
    if (response.status === 204) {
      await refresh();
      setSaved(true);
      return;
    }

    const fieldErrors = Object.entries(problemErrors(response.data));
    if (response.status === 400 && fieldErrors.length > 0) {
      for (const [apiField, messages] of fieldErrors) {
        form.setError(formPath(apiField) as FieldPath<EventFormValues>, { message: messages?.[0] });
      }
      setRefusal('Corrija os campos destacados.');
      return;
    }
    setRefusal(problemTitle(response.data) ?? 'Não foi possível salvar agora. Tente de novo.');
  });

  return (
    <form noValidate onSubmit={(submitEvent) => void submit(submitEvent)} className="mt-6 space-y-6">
      <Panel title="Evento">
        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="name" label="Nome" error={errors.name?.message} className="sm:col-span-2">
            <Input id="name" {...form.register('name')} />
          </Field>
          <Field
            id="description"
            label="Descrição"
            error={errors.description?.message}
            className="sm:col-span-2"
          >
            <Textarea id="description" {...form.register('description')} />
          </Field>
          <Field id="category" label="Categoria" error={errors.category?.message}>
            <NativeSelect id="category" {...form.register('category')}>
              {categoryList.map(([category, info]) => (
                <option key={category} value={category}>
                  {info.label}
                </option>
              ))}
            </NativeSelect>
          </Field>
          <Field id="purchaseLimit" label="Limite por comprador" error={errors.purchaseLimit?.message}>
            <Input id="purchaseLimit" inputMode="numeric" {...form.register('purchaseLimit')} />
          </Field>
        </div>
      </Panel>

      <Panel title="Local e horário">
        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="venue" label="Local" error={errors.venue?.message}>
            <Input id="venue" {...form.register('venue')} />
          </Field>
          <Field id="city" label="Cidade" error={errors.city?.message}>
            <Input id="city" {...form.register('city')} />
          </Field>
          <Field id="state" label="UF" error={errors.state?.message}>
            <NativeSelect id="state" {...form.register('state')}>
              {states.map((state) => (
                <option key={state}>{state}</option>
              ))}
            </NativeSelect>
          </Field>
          <Field
            id="timeZone"
            label="Fuso horário"
            hint="Datas e horas abaixo são digitadas no horário do local."
            error={errors.timeZone?.message}
          >
            <NativeSelect id="timeZone" {...form.register('timeZone')}>
              {timeZones.map((timeZone) => (
                <option key={timeZone.id} value={timeZone.id}>
                  {timeZone.label}
                </option>
              ))}
            </NativeSelect>
          </Field>
          <Field id="startsAt" label="Início" error={errors.startsAt?.message}>
            <Input id="startsAt" type="datetime-local" {...form.register('startsAt')} />
          </Field>
          <Field id="endsAt" label="Término" error={errors.endsAt?.message}>
            <Input id="endsAt" type="datetime-local" {...form.register('endsAt')} />
          </Field>
          <Field
            id="salesStartAt"
            label="Início das vendas"
            hint="Vazio: assim que o evento for publicado."
            error={errors.salesStartAt?.message}
          >
            <Input id="salesStartAt" type="datetime-local" {...form.register('salesStartAt')} />
          </Field>
          <Field
            id="salesEndAt"
            label="Fim das vendas"
            hint="Vazio: no início do evento. Pode ir até o término."
            error={errors.salesEndAt?.message}
          >
            <Input id="salesEndAt" type="datetime-local" {...form.register('salesEndAt')} />
          </Field>
        </div>
      </Panel>

      <Panel title="Tipos de ingresso">
        {ticketTypes.fields.length === 0 && (
          <p className="text-sm text-muted-foreground">Nenhum tipo de ingresso ainda.</p>
        )}
        {(errors.ticketTypes?.root?.message ?? errors.ticketTypes?.message) ? (
          <p className="text-sm font-medium text-destructive">
            {errors.ticketTypes.root?.message ?? errors.ticketTypes.message}
          </p>
        ) : null}
        <div className="space-y-3">
          {ticketTypes.fields.map((field, index) => {
            const fieldErrors = errors.ticketTypes?.[index];
            const prefix = `ticketTypes-${String(index)}`;
            return (
              <fieldset
                key={field.key}
                className="grid gap-3 rounded-button border border-border p-3 sm:grid-cols-[2fr_1fr_1fr_auto]"
              >
                <legend className="sr-only">{`Tipo de ingresso ${String(index + 1)}`}</legend>
                <Field
                  id={`${prefix}-name`}
                  label="Nome do tipo"
                  error={fieldErrors?.name?.message ?? fieldErrors?.id?.message}
                >
                  <Input id={`${prefix}-name`} {...form.register(ticketTypeField(index, 'name'))} />
                </Field>
                <Field id={`${prefix}-price`} label="Preço (R$)" error={fieldErrors?.price?.message}>
                  <Input
                    id={`${prefix}-price`}
                    inputMode="decimal"
                    {...form.register(ticketTypeField(index, 'price'))}
                  />
                </Field>
                <Field id={`${prefix}-capacity`} label="Capacidade" error={fieldErrors?.capacity?.message}>
                  <Input
                    id={`${prefix}-capacity`}
                    inputMode="numeric"
                    {...form.register(ticketTypeField(index, 'capacity'))}
                  />
                </Field>
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  className={cn(adminButton, 'self-end')}
                  onClick={() => {
                    ticketTypes.remove(index);
                  }}
                >
                  Remover
                </Button>
              </fieldset>
            );
          })}
        </div>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className={cn(adminButton, 'mt-3 border')}
          onClick={() => {
            ticketTypes.append({ ...emptyTicketType });
          }}
        >
          Adicionar tipo de ingresso
        </Button>
      </Panel>

      {refusal && <ErrorBox>{refusal}</ErrorBox>}
      {saved && (
        <p role="status" className="text-sm text-muted-foreground">
          Alterações salvas.
        </p>
      )}
      <Button type="submit" className={adminButton} disabled={form.formState.isSubmitting}>
        {eventId ? 'Salvar alterações' : 'Salvar rascunho'}
      </Button>
    </form>
  );
}

function Panel({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="mt-6 rounded-card border border-border p-4">
      <h2 className="mb-3 font-semibold">{title}</h2>
      {children}
    </section>
  );
}

function Field({
  id,
  label,
  hint,
  error,
  className,
  children,
}: {
  id: string;
  label: string;
  hint?: string;
  error?: string;
  className?: string;
  children: ReactNode;
}) {
  return (
    <div className={cn('space-y-1.5', className)}>
      <Label htmlFor={id}>{label}</Label>
      {children}
      {hint && <p className="text-xs text-muted-foreground">{hint}</p>}
      {error && <p className="text-sm font-medium text-destructive">{error}</p>}
    </div>
  );
}

function ErrorBox({ children }: { children: ReactNode }) {
  return (
    <p role="alert" className="mt-3 rounded-button border border-destructive p-3 text-sm text-destructive">
      {children}
    </p>
  );
}

/** The form path of one field of the Ticket Type at this position, e.g. "ticketTypes.0.price". */
function ticketTypeField(index: number, key: 'name' | 'price' | 'capacity') {
  // eslint-disable-next-line @typescript-eslint/restrict-template-expressions -- the typed path needs the number
  return `ticketTypes.${index}.${key}` as const;
}
