# Teste de carga: abertura de vendas

[`sales-opening.js`](sales-opening.js) (k6) cria um Evento com poucos Ingressos e venda marcada para daqui a 3 minutos. Cada Comprador virtual se cadastra antes, espera a abertura e pede 1 Ingresso nos primeiros 5 segundos. No fim, o script pergunta à plataforma quantos Ingressos estão reservados e **falha se passar da capacidade**, se sobrar algum ou se algum Comprador ficar sem resposta. Ninguém paga: o que se mede é a disputa pelo estoque.

Roda à mão, fora do CI: o resultado depende da máquina.

## Como rodar

Da raiz do repositório, com o Docker rodando. Suba a stack em Release, com `LoadTest=true`: banco descartável (o de desenvolvimento não é tocado) e sem o limite de cadastros por endereço, já que todos os Compradores saem do mesmo.

```sh
dotnet build src/TicketGate.AppHost -c Release
dotnet src/TicketGate.AppHost/bin/Release/net10.0/TicketGate.AppHost.dll --LoadTest=true --environment=Development --ASPNETCORE_URLS=http://localhost:15259 --ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL=http://localhost:19075 --ASPIRE_ALLOW_UNSECURED_TRANSPORT=true
```

> Não use `dotnet run -c Release` aqui: com a Aspire CLI instalada, ele executa o binário de Debug.

Quando `http://localhost:5147/health` responder, em outro terminal:

```sh
mkdir load-results
docker run --rm -v "./tests/load:/load:ro" -v "./load-results:/out" -e K6_CSV_TIME_FORMAT=unix_milli grafana/k6:2.4.0 run --out csv=/out/run.csv /load/sales-opening.js
node tests/load/chart.mjs load-results/run.csv docs/load/sales-opening.svg
```

No Linux, acrescente `--network host --user "$(id -u):$(id -g)" -e API_URL=http://localhost:5147` ao `docker run` (não testado).

| Variável | Padrão | O que muda |
|---|---|---|
| `BUYERS` | 2000 | Compradores virtuais |
| `TICKETS` | 500 | Ingressos à venda |
| `WARM_UP_SECONDS` | 180 | tempo para todos se cadastrarem antes da abertura |
| `RUSH_SECONDS` | 5 | intervalo em que os Compradores clicam |
| `API_URL` | `http://host.docker.internal:5147` | onde está a API |

Para um ensaio rápido: `-e BUYERS=20 -e TICKETS=8 -e WARM_UP_SECONDS=15`.

## O resultado publicado

Como ler estes números:

- **Tudo rodou em um notebook só** (Intel i5-10300H, 4 núcleos, 16 GB, Windows 10): k6, API, gateway, PostgreSQL em contêiner e SPA. Os tempos servem para comparar versões do código, não para prever a produção.
- **Parte dos Compradores demorou para conseguir conectar**, e essa espera não entra nos tempos da tabela: é a cauda do gráfico. 74 tentativas passaram de 30 s sem conexão e foram repetidas; outras 40 conectaram só depois de 10 s. Todas terminaram em "esgotado"; os 500 Pedidos conectaram na hora.
- **O teste achou um problema real.** Na primeira rodada a mediana foi de 26,3 s: API e gateway abriam até 100 conexões cada em um PostgreSQL que aceita 100. Com 40 para cada um, caiu para 5,7 s. Nas duas rodadas foram reservados exatamente 500.

Medido em 19/12/2026; a tabela e o gráfico são da segunda rodada, já com a correção.
