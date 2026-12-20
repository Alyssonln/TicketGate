// Draws a run of sales-opening.js: how many Buyers had got an Order, and how many "sold out", by each instant since the
// first click. Usage: node tests/load/chart.mjs <k6 csv> <svg to write>. No dependencies.

import { readFileSync, writeFileSync } from 'node:fs';

const [csvPath, svgPath] = process.argv.slice(2);
if (!csvPath || !svgPath) {
  console.error('Usage: node tests/load/chart.mjs <k6 csv> <svg to write>');
  process.exit(1);
}

// --- The run. `timestamp` (ms) is when each answer arrived. The script's own metrics tell an Order from a "sold out";
// every attempt to place one, failed ones included, says when the first click was.
const [header, ...lines] = readFileSync(csvPath, 'utf8').trim().split('\n');
const column = Object.fromEntries(header.split(',').map((name, index) => [name.trim(), index]));
const samples = lines.map((line) => line.split(','));
const opened = samples
  .filter((row) => row[column.metric_name] === 'http_req_duration' && row[column.name] === 'order')
  .reduce((first, row) => Math.min(first, Number(row[column.timestamp]) - Number(row[column.metric_value])), Infinity);
const secondsOf = (metric) =>
  samples
    .filter((row) => row[column.metric_name] === metric)
    .map((row) => (Number(row[column.timestamp]) - opened) / 1000)
    .sort((a, b) => a - b);
const orders = secondsOf('order_duration');
const refusals = secondsOf('refusal_duration');
const last = Math.max(orders.at(-1) ?? 0, refusals.at(-1) ?? 0);

// --- The chart. Nearly everything happens early: the axis stops at 40 s and the caption says what came later.
const shown = Math.min(40, Math.ceil(last / 5) * 5);
const top = Math.ceil(Math.max(orders.length, refusals.length) / 500) * 500;
const size = { width: 760, height: 400 };
const plot = { left: 56, right: 600, top: 84, bottom: 324 };
const x = (seconds) => plot.left + ((plot.right - plot.left) * seconds) / shown;
const y = (count) => plot.bottom - ((plot.bottom - plot.top) * count) / top;
const number = new Intl.NumberFormat('pt-BR');
const ink = { surface: '#ffffff', text: '#191919', muted: '#666666', grid: '#e6e6e6' };

/** Cumulative steps, at most one per 100 ms. */
function path(seconds) {
  let d = `M${x(0).toFixed(1)} ${y(0)}`;
  const visible = seconds.filter((second) => second <= shown);
  for (let i = 0; i < visible.length; i++) {
    const tick = Math.floor(visible[i] * 10);
    if (i + 1 < visible.length && Math.floor(visible[i + 1] * 10) === tick) continue;
    d += `H${x(visible[i]).toFixed(1)}V${y(i + 1).toFixed(1)}`;
  }
  return `${d}H${x(shown)}`;
}

const series = [
  { name: 'Pedidos criados', color: '#257de0', seconds: orders },
  { name: 'Avisos de esgotado', color: '#f47230', seconds: refusals },
];
const later = refusals.filter((second) => second > shown).length;
const text = (tx, ty, content, extra = '') => `<text x="${tx}" y="${ty}" ${extra}>${content}</text>`;
const yTicks = Array.from({ length: top / 500 + 1 }, (_, i) => i * 500);
const xTicks = Array.from({ length: shown / 10 + 1 }, (_, i) => i * 10);
const buyers = number.format(orders.length + refusals.length);

const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${size.width} ${size.height}" role="img" aria-labelledby="t d" font-family="system-ui, 'Segoe UI', sans-serif" font-size="12" fill="${ink.muted}">
<title id="t">Abertura de vendas: ${buyers} Compradores, ${number.format(orders.length)} Ingressos</title>
<desc id="d">Respostas acumuladas desde a abertura. Os Pedidos criados param em ${number.format(orders.length)}, aos ${number.format(Math.round(orders.at(-1)))} segundos; os avisos de esgotado chegam a ${number.format(refusals.length)}.</desc>
<rect width="${size.width}" height="${size.height}" fill="${ink.surface}"/>
${text(16, 28, `Os Pedidos param exatamente nos ${number.format(orders.length)} Ingressos`, `font-size="17" font-weight="600" fill="${ink.text}"`)}
${text(16, 50, `${buyers} Compradores na abertura das vendas · respostas acumuladas`)}
${yTicks.map((tick) => `<line x1="${plot.left}" x2="${plot.right}" y1="${y(tick)}" y2="${y(tick)}" stroke="${ink.grid}"/>${text(plot.left - 8, y(tick) + 4, number.format(tick), 'text-anchor="end"')}`).join('\n')}
${xTicks.map((tick) => text(x(tick), plot.bottom + 20, `${tick} s`, 'text-anchor="middle"')).join('\n')}
${text((plot.left + plot.right) / 2, plot.bottom + 40, 'Tempo desde o primeiro clique', 'text-anchor="middle"')}
${series.map(({ color, seconds }) => `<path d="${path(seconds)}" fill="none" stroke="${color}" stroke-width="2" stroke-linejoin="round"/>`).join('\n')}
${series
  .map(({ name, color, seconds }) => {
    const reached = seconds.filter((second) => second <= shown).length;
    const at = y(reached);
    return `<circle cx="${plot.right}" cy="${at.toFixed(1)}" r="4" fill="${color}" stroke="${ink.surface}" stroke-width="2"/>${text(plot.right + 12, at - 2, number.format(reached), `font-size="15" font-weight="600" fill="${ink.text}"`)}${text(plot.right + 12, at + 14, name)}`;
  })
  .join('\n')}
${text(16, size.height - 12, later > 0 ? `Depois dos ${shown} s: mais ${number.format(later)} de esgotado, o último aos ${number.format(Math.round(last))} s.` : `Última resposta aos ${number.format(Math.round(last))} s.`)}
</svg>
`;
writeFileSync(svgPath, svg);
console.log({ orders: orders.length, refusals: refusals.length, lastOrderAt: orders.at(-1), lastAnswerAt: last, later });
