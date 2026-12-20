# Publicação

Cada push no `main` que passa nos testes é publicado pelo GitHub Actions no Azure Container Apps, com o banco no Neon:

1. A SPA é compilada para dentro da API, e as quatro imagens (API, Gateway, migrations e varreduras) vão para o GitHub Container Registry.
2. O workflow entra na Azure por OIDC, sem senha da Azure guardada, e aplica [infra/main.bicep](../infra/main.bicep).
3. As migrations rodam num Job. Só se ele terminar bem a nova versão entra no ar.

Em produção, um Job varre Pedidos vencidos e Devoluções a cada 15 min, e outro reinicia a demonstração às 04:00 (horário de Brasília). Traces (amostrados) e logs vão para o Application Insights; para seguir um Pedido, busque pelo código, pelo `txid` ou pelo `endToEndId`.

**Cotas gratuitas** (conferidas em 20/12/2026):

| Serviço | Grátis por mês | Como a demo fica dentro |
|---|---|---|
| [Container Apps](https://learn.microsoft.com/azure/container-apps/billing) | 180.000 vCPU-s, 360.000 GiB-s, 2 milhões de requisições | escala a zero, no máximo 1 réplica de 0,25 vCPU por app |
| [Log Analytics](https://learn.microsoft.com/azure/azure-monitor/logs/daily-cap) | 5 GB | coleta para ao chegar a 0,15 GB no dia |
| [Neon Free](https://neon.com/docs/introduction/plans) | 100 CU-h, 1 GB de dados, 5 GB de tráfego | dorme entre as varreduras; se a cota acabar, para em vez de cobrar |
| [GitHub Container Registry](https://docs.github.com/en/billing/concepts/product-billing/github-packages) | sem limite para pacotes públicos | o pacote é público |

O Container Apps não tem limite de gasto próprio. Por isso um Job ([infra/guard.sh](../infra/guard.sh)) soma, a cada 4 horas, quanto as apps usaram no mês. Aos 120.000 vCPU-s ou 1,6 milhão de requisições ele as desliga, antes de existir cobrança, e as religa no mês seguinte.

**Configurar uma vez**, com a [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) e a [GitHub CLI](https://cli.github.com) autenticadas (`az login`, `gh auth login`):

1. No projeto do Neon, crie os bancos `ticketgate` e `fakepix`.
2. Rode `infra/setup.ps1`. Ele cria o grupo de recursos e as identidades do deploy e da trava de consumo, gera as chaves e pede a connection string do Neon, que vai direto para os secrets do GitHub.
