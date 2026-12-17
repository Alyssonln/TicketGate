import * as z from 'zod';
import type { AdminEventDetails, EventCategory, EventFormRequest } from '../../api/generated/model';

/** The IANA zones the API accepts (Brazil's), with the names the Administrator reads. */
export const timeZones = [
  { id: 'America/Noronha', label: 'Fernando de Noronha (UTC−2)' },
  { id: 'America/Sao_Paulo', label: 'São Paulo, Brasília, Rio (UTC−3)' },
  { id: 'America/Bahia', label: 'Salvador (UTC−3)' },
  { id: 'America/Fortaleza', label: 'Fortaleza (UTC−3)' },
  { id: 'America/Recife', label: 'Recife (UTC−3)' },
  { id: 'America/Maceio', label: 'Maceió (UTC−3)' },
  { id: 'America/Belem', label: 'Belém (UTC−3)' },
  { id: 'America/Araguaina', label: 'Araguaína (UTC−3)' },
  { id: 'America/Santarem', label: 'Santarém (UTC−3)' },
  { id: 'America/Campo_Grande', label: 'Campo Grande (UTC−4)' },
  { id: 'America/Cuiaba', label: 'Cuiabá (UTC−4)' },
  { id: 'America/Porto_Velho', label: 'Porto Velho (UTC−4)' },
  { id: 'America/Boa_Vista', label: 'Boa Vista (UTC−4)' },
  { id: 'America/Manaus', label: 'Manaus (UTC−4)' },
  { id: 'America/Eirunepe', label: 'Eirunepé (UTC−5)' },
  { id: 'America/Rio_Branco', label: 'Rio Branco (UTC−5)' },
] as const;

export const states = [
  'AC',
  'AL',
  'AP',
  'AM',
  'BA',
  'CE',
  'DF',
  'ES',
  'GO',
  'MA',
  'MT',
  'MS',
  'MG',
  'PA',
  'PB',
  'PR',
  'PE',
  'PI',
  'RJ',
  'RN',
  'RS',
  'RO',
  'RR',
  'SC',
  'SP',
  'SE',
  'TO',
] as const;

const price = /^\d+([.,]\d{1,2})?$/;

const ticketTypeSchema = z.object({
  id: z.string().nullable(),
  name: z.string().trim().min(1, 'Dê um nome ao tipo de ingresso.').max(100),
  price: z.string().trim().regex(price, 'Informe um preço como 180 ou 180,50.'),
  capacity: z
    .string()
    .trim()
    .regex(/^[1-9]\d*$/, 'Informe uma capacidade de pelo menos 1.'),
});

/**
 * The form holds what the inputs hold: strings. Dates are `datetime-local` values ("2027-03-20T21:00"),
 * typed at the venue, so comparing them as strings compares the times.
 */
export const eventFormSchema = z
  .object({
    name: z.string().trim().min(1, 'Informe o nome do evento.').max(200),
    description: z.string().max(5000),
    category: z.enum(['Shows', 'Sports', 'TheaterAndComedy']),
    venue: z.string().trim().min(1, 'Informe o local.').max(200),
    city: z.string().trim().min(1, 'Informe a cidade.').max(100),
    state: z.enum(states, 'Escolha a UF.'),
    timeZone: z.string().min(1, 'Escolha o fuso horário do local.'),
    startsAt: z.string().min(1, 'Informe o início.'),
    endsAt: z.string().min(1, 'Informe o término.'),
    salesStartAt: z.string(),
    salesEndAt: z.string(),
    purchaseLimit: z.string().regex(/^[1-9]\d*$/, 'O limite precisa ser de pelo menos 1 ingresso.'),
    ticketTypes: z.array(ticketTypeSchema),
  })
  .superRefine((form, context) => {
    if (form.startsAt && form.endsAt && form.endsAt <= form.startsAt) {
      context.addIssue({
        code: 'custom',
        path: ['endsAt'],
        message: 'O término precisa ser depois do início.',
      });
    }
    if (form.salesEndAt && form.endsAt && form.salesEndAt > form.endsAt) {
      context.addIssue({
        code: 'custom',
        path: ['salesEndAt'],
        message: 'As vendas podem ir no máximo até o término do evento.',
      });
    }
    const salesEnd = form.salesEndAt || form.startsAt;
    if (form.salesStartAt && salesEnd && form.salesStartAt >= salesEnd) {
      context.addIssue({
        code: 'custom',
        path: ['salesStartAt'],
        message: 'O início das vendas precisa ser antes do fim das vendas.',
      });
    }
  });

export type EventFormValues = z.infer<typeof eventFormSchema>;
export type TicketTypeValues = EventFormValues['ticketTypes'][number];

export const emptyTicketType: TicketTypeValues = { id: null, name: '', price: '', capacity: '' };

export const emptyEventForm: EventFormValues = {
  name: '',
  description: '',
  category: 'Shows' satisfies EventCategory,
  venue: '',
  city: '',
  state: 'SP',
  timeZone: 'America/Sao_Paulo',
  startsAt: '',
  endsAt: '',
  salesStartAt: '',
  salesEndAt: '',
  purchaseLimit: '6',
  ticketTypes: [],
};

/** "2027-03-20T21:00:00" (the API) → "2027-03-20T21:00" (a datetime-local input). */
const toInput = (local: string | null) => (local ? local.slice(0, 16) : '');

/** "2027-03-20T21:00" → "2027-03-20T21:00:00": still a wall-clock time, without an offset. */
const toApi = (local: string) => (local ? `${local}:00` : null);

export function formFromEvent(event: AdminEventDetails): EventFormValues {
  return {
    name: event.name,
    description: event.description,
    category: event.category,
    venue: event.venue,
    city: event.city,
    state: event.state as EventFormValues['state'],
    timeZone: event.timeZone,
    startsAt: toInput(event.startsAt),
    endsAt: toInput(event.endsAt),
    salesStartAt: toInput(event.salesStartAt),
    // The default (sales end when the Event starts) stays implicit, so moving the start moves it too.
    salesEndAt: event.salesEndAt === event.startsAt ? '' : toInput(event.salesEndAt),
    purchaseLimit: String(event.purchaseLimit),
    ticketTypes: event.ticketTypes.map((ticketType) => ({
      id: ticketType.id,
      name: ticketType.name,
      price: String(ticketType.price).replace('.', ','),
      capacity: String(ticketType.capacity),
    })),
  };
}

export function requestFromForm(form: EventFormValues): EventFormRequest {
  return {
    name: form.name.trim(),
    description: form.description,
    category: form.category,
    venue: form.venue.trim(),
    city: form.city.trim(),
    state: form.state,
    timeZone: form.timeZone,
    startsAt: toApi(form.startsAt) ?? '',
    endsAt: toApi(form.endsAt) ?? '',
    salesStartAt: toApi(form.salesStartAt),
    salesEndAt: toApi(form.salesEndAt),
    purchaseLimit: Number(form.purchaseLimit),
    ticketTypes: form.ticketTypes.map((ticketType) => ({
      id: ticketType.id,
      name: ticketType.name.trim(),
      price: Number(ticketType.price.replace(',', '.')),
      capacity: Number(ticketType.capacity),
    })),
  };
}

/**
 * The API names fields like its C# properties ("EndsAt", "TicketTypes[0].Price"); the form, like its values
 * ("endsAt", "ticketTypes.0.price").
 */
export function formPath(apiField: string): string {
  return apiField
    .replace(/\[(\d+)\]/g, '.$1')
    .split('.')
    .map((segment) => segment.charAt(0).toLowerCase() + segment.slice(1))
    .join('.');
}
