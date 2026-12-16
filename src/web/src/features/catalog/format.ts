/**
 * Formatting for the catalog. An Event's own times are always shown at the venue (its IANA time zone),
 * with an explicit label, whoever is looking: "21:00 (horário de Manaus)".
 */

const timeZoneLabels: Record<string, string> = {
  'America/Noronha': 'horário de Fernando de Noronha',
  'America/Sao_Paulo': 'horário de Brasília',
  'America/Bahia': 'horário de Brasília',
  'America/Fortaleza': 'horário de Brasília',
  'America/Recife': 'horário de Brasília',
  'America/Maceio': 'horário de Brasília',
  'America/Belem': 'horário de Brasília',
  'America/Araguaina': 'horário de Brasília',
  'America/Santarem': 'horário de Brasília',
  'America/Campo_Grande': 'horário de Campo Grande',
  'America/Cuiaba': 'horário de Cuiabá',
  'America/Porto_Velho': 'horário de Porto Velho',
  'America/Boa_Vista': 'horário de Boa Vista',
  'America/Manaus': 'horário de Manaus',
  'America/Eirunepe': 'horário do Acre',
  'America/Rio_Branco': 'horário do Acre',
};

/** "horário de Brasília", "horário de Manaus"… (the API only accepts Brazilian zones). */
export function timeZoneLabel(timeZone: string): string {
  return timeZoneLabels[timeZone] ?? `horário de ${timeZone}`;
}

const currency = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });

export function formatBrl(amount: number): string {
  return currency.format(amount);
}

function parts(instant: string, timeZone: string, options: Intl.DateTimeFormatOptions) {
  const values = new Intl.DateTimeFormat('pt-BR', { ...options, timeZone }).formatToParts(new Date(instant));
  return (type: Intl.DateTimeFormatPartTypes) => values.find((part) => part.type === type)?.value ?? '';
}

const withoutDot = (text: string) => text.replace('.', '').toUpperCase();

/** The date block of a list row: { weekday: "SÁB", day: "20", month: "MAR" } at the venue. */
export function dateBlock(instant: string, timeZone: string) {
  const part = parts(instant, timeZone, { weekday: 'short', day: '2-digit', month: 'short' });
  return { weekday: withoutDot(part('weekday')), day: part('day'), month: withoutDot(part('month')) };
}

/** "21:00 (horário de Brasília)". */
export function formatEventTime(instant: string, timeZone: string): string {
  const time = new Intl.DateTimeFormat('pt-BR', { hour: '2-digit', minute: '2-digit', timeZone }).format(
    new Date(instant),
  );
  return `${time} (${timeZoneLabel(timeZone)})`;
}

/** "sábado, 20 de março de 2027". */
export function formatEventDate(instant: string, timeZone: string): string {
  return new Intl.DateTimeFormat('pt-BR', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    timeZone,
  }).format(new Date(instant));
}

/** "10/02 às 12:00" at the venue. */
export function formatDayAndTime(instant: string, timeZone: string): string {
  const part = parts(instant, timeZone, {
    day: '2-digit',
    month: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
  });
  return `${part('day')}/${part('month')} às ${part('hour')}:${part('minute')}`;
}
