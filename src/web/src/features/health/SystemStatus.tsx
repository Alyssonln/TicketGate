import { useGetHealth } from '../../api/generated/health/health';
import { GetHealthResponse } from '../../api/generated/health/health.zod';

const timeFormat = new Intl.DateTimeFormat('pt-BR', { timeStyle: 'medium' });

/** Shows whether the API and its database are up, as reported by GET /api/health. */
export function SystemStatus() {
  // 200 and 503 both carry a report (503 only means a component is down). Anything else, such as an
  // empty 502 from a proxy while the API restarts, fails validation and counts as "API down".
  const health = useGetHealth({
    query: { select: (response) => GetHealthResponse.safeParse(response.data) },
  });

  if (health.isPending) {
    return <p role="status">Verificando o sistema…</p>;
  }

  if (health.isError || !health.data.success) {
    return (
      <ul aria-label="Status do sistema">
        <li>API: fora do ar</li>
      </ul>
    );
  }

  const report = health.data.data;
  return (
    <ul aria-label="Status do sistema">
      <li>API: online</li>
      <li>Banco de dados: {report.database === 'Healthy' ? 'online' : 'indisponível'}</li>
      <li>
        Verificado às <time dateTime={report.checkedAt}>{timeFormat.format(new Date(report.checkedAt))}</time>
      </li>
    </ul>
  );
}
