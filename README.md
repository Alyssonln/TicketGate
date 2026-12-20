# TicketGate

Plataforma web de venda de ingressos para eventos, com pagamento via Pix (gateway simulado), reserva temporária de estoque e Check-in por QR code. É um projeto de portfólio: os dados são fictícios e nenhum dinheiro é movimentado.

**O que vale olhar aqui**

- **Nunca vende a mais.** 2.000 Compradores disputaram 500 Ingressos e exatamente 500 foram reservados ([resultado](#teste-de-carga)).
- **Aguenta um Pix que se comporta mal.** Webhook duplicado, fora de ordem, atrasado ou perdido, e Pix pago depois do prazo: o Pedido termina certo, e o que não deveria ter sido pago é devolvido.
- **Ingresso de uso único.** O banco guarda só o hash do QR; de dois Check-ins simultâneos, só um é aceito.
- **Testado de ponta a ponta.** Um navegador de verdade compra, paga, recebe o Ingresso e faz o Check-in, contra a stack inteira, em cada pull request.

**Backend:** .NET 10 / C#, ASP.NET Core, EF Core + PostgreSQL, SignalR, .NET Aspire. **Frontend:** React 19 / TypeScript, Vite, TanStack Query, Tailwind CSS, client gerado do OpenAPI com Orval.

## Demonstração

**[Abrir a demonstração](https://ticketgate.kindbay-dc49519f.brazilsouth.azurecontainerapps.io)**

O servidor dorme quando ninguém está usando: a primeira visita pode levar alguns segundos em branco. A mesma demonstração também [roda localmente](#como-rodar) com um comando.

Não é preciso se cadastrar. O aviso no topo da página tem duas entradas de um clique:

| Entrada | O que você encontra |
|---|---|
| **Experimentar como Comprador** | uma conta só sua, já com Ingressos, um Check-in passado, cancelamentos e uma Devolução |
| **Entrar como Administrador** | o painel: Eventos, vendas, Pedidos com linha do tempo, cancelamentos e Check-in |

Um roteiro de 2 minutos:

1. Entre como Comprador, abra o **Sunset Eletrônico** (o Evento que está acontecendo agora) e compre 1 Ingresso.
2. Clique em **Simular pagamento (demo)** e pague no Banco Simulado. Experimente o *modo caos*, por exemplo o webhook duplicado. O checkout se atualiza sozinho.
3. Em **Meus ingressos**, copie o código abaixo do QR.
4. Em uma janela anônima, entre como Administrador, vá em **Check-in**, escolha o Evento e faça o Check-in do código duas vezes: a primeira é aceita, a segunda é recusada.

Rodando localmente, o Sunset Eletrônico fica aberto por cerca de 5 horas depois do primeiro início, porque os dados de exemplo só são criados em um banco vazio. Para recomeçar em outro dia, pare o AppHost e apague o contêiner `postgres-…` e o volume `ticketgate.apphost-…-postgres-data` do Docker (isso apaga todos os dados locais).

## Arquitetura

```mermaid
flowchart LR
    Comprador([Comprador]) --> SPA
    Admin([Administrador]) --> SPA
    Comprador -- paga --> Banco
    subgraph plataforma [Plataforma]
        SPA[SPA React] -- "mesma origem, cookie" --> API[API ASP.NET Core]
        API -- SignalR --> SPA
        API --> DB[(PostgreSQL<br/>ticketgate)]
    end
    subgraph gateway [Gateway Pix Simulado]
        Banco[Banco Simulado] --- Pix[API Pix, formato BACEN]
        Pix --> PixDB[(PostgreSQL<br/>fakepix)]
    end
    API -- "Cobrança, Devolução" --> Pix
    Pix -- "webhook assinado (HMAC)" --> API
    API -- "outbox, só no dev" --> Mailpit[Mailpit]
```

O gateway é outro sistema, com banco próprio: a plataforma só fala com ele por HTTP, como falaria com um provedor real. Dentro da API, as dependências apontam para o domínio (`Api → Infrastructure → Application → Domain`), e um teste de arquitetura garante isso.

| Decisão | Por quê |
|---|---|
| [Clean Architecture sem mediator](docs/adr/0001-clean-architecture.md) | casos de uso explícitos, sem biblioteca no meio |
| [PostgreSQL com SQL condicional](docs/adr/0002-postgresql.md) | o banco decide quem leva o último Ingresso |
| [Cookie em vez de JWT](docs/adr/0003-cookie-auth-instead-of-jwt.md) | SPA e API na mesma origem, sem token no JavaScript |
| [Hospedagem a custo zero](docs/adr/0004-zero-cost-hosting-scale-to-zero.md) | nada depende de um processo sempre ligado |

O vocabulário do domínio (Pedido, Reserva, Cobrança, Devolução…) está no [GLOSSARY.md](GLOSSARY.md).

## Teste de carga

Uma abertura de vendas: 2.000 Compradores já cadastrados pedem 1 Ingresso cada, nos primeiros 5 segundos, de um Evento com 500.

![Respostas acumuladas desde a abertura: os Pedidos criados param em 500 aos 8 segundos; os avisos de esgotado chegam a 1.499 aos 40 segundos](docs/load/sales-opening.svg)

| | |
|---|---|
| Ingressos reservados | **500 de 500**, nenhum a mais |
| Compradores com resposta | **2.000 de 2.000** (500 Pedidos, 1.500 avisos de esgotado) |
| Último Pedido criado | 8,2 s depois do primeiro clique |
| Tempo para criar um Pedido, com a Cobrança Pix | mediana 5,7 s · p95 6,9 s · p99 7,0 s |
| Erros da API | nenhum |

Como ler estes números:

- **Tudo rodou em um notebook só** (Intel i5-10300H, 4 núcleos, 16 GB, Windows 10): k6, API, gateway, PostgreSQL em contêiner e SPA. Os tempos servem para comparar versões do código, não para prever a produção.
- **Parte dos Compradores demorou para conseguir conectar**, e essa espera não entra nos tempos da tabela: é a cauda do gráfico. 74 tentativas passaram de 30 s sem conexão e foram repetidas; outras 40 conectaram só depois de 10 s. Todas terminaram em "esgotado"; os 500 Pedidos conectaram na hora.
- **O teste achou um problema real.** Na primeira rodada a mediana foi de 26,3 s: API e gateway abriam até 100 conexões cada em um PostgreSQL que aceita 100. Com 40 para cada um, caiu para 5,7 s. Nas duas rodadas foram reservados exatamente 500.

Medido em 19/12/2026; a tabela e o gráfico são da segunda rodada, já com a correção. Para repetir: [tests/load](tests/load/README.md).

## Publicação

Cada push no `main` que passa nos testes é publicado pelo GitHub Actions no Azure Container Apps, com o banco no Neon:

1. A SPA é compilada para dentro da API, e as quatro imagens (API, Gateway, migrations e varreduras) vão para o GitHub Container Registry.
2. O workflow entra na Azure por OIDC, sem senha da Azure guardada, e aplica [infra/main.bicep](infra/main.bicep).
3. As migrations rodam num Job. Só se ele terminar bem a nova versão entra no ar.

Em produção, um Job varre Pedidos vencidos e Devoluções a cada 15 min, e outro reinicia a demonstração às 04:00 (horário de Brasília). Traces (amostrados) e logs vão para o Application Insights; para seguir um Pedido, busque pelo código, pelo `txid` ou pelo `endToEndId`.

**Cotas gratuitas** (conferidas em 20/12/2026):

| Serviço | Grátis por mês | Como a demo fica dentro |
|---|---|---|
| [Container Apps](https://learn.microsoft.com/azure/container-apps/billing) | 180.000 vCPU-s, 360.000 GiB-s, 2 milhões de requisições | escala a zero, no máximo 1 réplica de 0,25 vCPU por app |
| [Log Analytics](https://learn.microsoft.com/azure/azure-monitor/logs/daily-cap) | 5 GB | coleta para ao chegar a 0,15 GB no dia |
| [Neon Free](https://neon.com/docs/introduction/plans) | 100 CU-h, 1 GB de dados, 5 GB de tráfego | dorme entre as varreduras; se a cota acabar, para em vez de cobrar |
| [GitHub Container Registry](https://docs.github.com/en/billing/concepts/product-billing/github-packages) | sem limite para pacotes públicos | o pacote é público |

O Container Apps não tem limite de gasto próprio. Por isso um Job ([infra/guard.sh](infra/guard.sh)) soma, a cada 4 horas, quanto as apps usaram no mês. Aos 120.000 vCPU-s ou 1,6 milhão de requisições ele as desliga, antes de existir cobrança, e as religa no mês seguinte.

**Configurar uma vez**, com a [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) e a [GitHub CLI](https://cli.github.com) autenticadas (`az login`, `gh auth login`):

1. No projeto do Neon, crie os bancos `ticketgate` e `fakepix`.
2. Rode `infra/setup.ps1`. Ele cria o grupo de recursos e as identidades do deploy e da trava de consumo, gera as chaves e pede a connection string do Neon, que vai direto para os secrets do GitHub.

## Como rodar

Pré-requisitos: [.NET 10 SDK](https://dotnet.microsoft.com/download) (ou mais novo), [Node.js 24+](https://nodejs.org), [pnpm](https://pnpm.io/installation) e Docker (ou Podman) rodando.

```sh
dotnet run --project src/TicketGate.AppHost
```

O AppHost do Aspire sobe o PostgreSQL, aplica as migrations (MigrationService) e o seed de desenvolvimento (12 Eventos com datas relativas a hoje e fotos da Unsplash, e 50 Compradores fictícios gerados com Bogus cujas compras são todo o vendido; ligado por `Seed:Demo=true`), sobe a API, a SPA (Vite), o Gateway Pix Simulado (com banco próprio, `fakepix`) e o Mailpit e abre o dashboard do Aspire, onde aparecem os endereços de cada recurso. Com a [Aspire CLI](https://aspire.dev) instalada, `aspire run` na raiz faz o mesmo.

- **SPA:** endpoint do recurso `web`. O Vite faz proxy de `/api` para a API, então navegador, SPA e API ficam na mesma origem (exigido pela autenticação por cookie, [ADR 0003](docs/adr/0003-cookie-auth-instead-of-jwt.md)). Em produção, a própria API serve o build da SPA.
- **API:** endpoint do recurso `api`. Documentação interativa (Scalar) em `/docs` e documento OpenAPI em `/openapi/v1.json`.
- **Administrador de desenvolvimento:** `admin@ticketgate.local`, senha `admin-ticketgate` (parâmetro `admin-password` do AppHost; troque com `dotnet user-secrets set Parameters:admin-password <valor> --project src/TicketGate.AppHost`). Administradores só existem via seed; o cadastro público cria Compradores.
- **Gateway Pix Simulado:** recurso `fakepix-gateway`. A API o chama (configuração `PixGateway`) para emitir a Cobrança de cada Pedido. Imita um provedor Pix (subconjunto da API Pix do BACEN: `PUT`/`GET`/`PATCH /cob/{txid}`, com a chave do parâmetro `fakepix-api-key` no cabeçalho `X-Api-Key`) e gera BR Codes reais com recebedor fictício ("TICKETGATE DEMO"). O **Banco Simulado** fica em `/simulador/{txid}`: mostra a Cobrança e tem o botão Pagar; `POST /simulador/cob/{txid}/pagar` faz o mesmo para testes. Cada pagamento vira um webhook no formato BACEN para `/api/webhooks/pix` da API, assinado com HMAC-SHA256 sobre timestamp e corpo (parâmetro `pix-webhook-secret`) e reenviado com backoff exponencial (até 6 tentativas) até receber 2xx; a API marca o Pedido como pago, emite os Ingressos e avisa o checkout em tempo real (SignalR em `/api/hubs/orders`, com polling de reserva). Um Pix que chega depois de o Pedido expirar ou ser cancelado é devolvido inteiro: a API pede a Devolução (`PUT`/`GET /pix/{e2eid}/devolucao/{id}`, `EM_PROCESSAMENTO` e, após `FakePix:RefundProcessingTime`, `DEVOLVIDO`), e o Gateway avisa a conclusão pelo mesmo webhook, com o Pix trazendo `devolucoes`. No dev, a API varre a cada 30 s os Pedidos vencidos (`Orders:ExpirySweep`) e as Devoluções pendentes (`Refunds:Sweep`).
- **Demonstração (`DemoMode`, parâmetro `demo-mode` do AppHost, ligado no dev):** banner permanente, entrada em um clique como **Visitante** (um Comprador só seu, criado na hora com Ingressos válidos, um com Titular, Ingressos com Check-in num Evento passado, uma Solicitação de Cancelamento pendente, uma aprovada com Devolução concluída e um Pedido expirado) ou como o Administrador de demo, botão "Simular pagamento (demo)" no checkout, que abre o Banco Simulado, e a página "E-mails recebidos (demo)", que lê o outbox. O reset diário (`Seed:Reset=true` junto de `Seed:Demo=true` no MigrationService) apaga tudo, Visitantes inclusive, e reaplica o seed; em produção, um Job agendado faz isso às 04:00 (horário de Brasília).
- **E-mails:** o Comprador recebe e-mail quando o Pedido é criado, pago ou expira, quando uma Devolução é concluída e quando uma Solicitação de Cancelamento é decidida. Cada um é gravado num outbox (tabela `OutboxEmails`, já renderizado a partir de componentes Razor em pt-BR, sem QR, com link para "Meus ingressos") na mesma transação do fato de negócio; depois do commit, a API o envia via SMTP (MailKit) com retentativa e backoff (`Emails:Delivery`), sem desfazer o negócio se o envio falhar. No dev, tudo cai no **Mailpit** (recurso `mailpit`; a caixa de entrada fica no endpoint `http`). Fora do dev o envio fica desligado: a demo pública não manda e-mails.
- **Ingressos:** o QR de cada Ingresso carrega um token derivado por HMAC de uma chave fora do banco (parâmetro `ticket-token-key`; não troque depois de emitir Ingressos); o banco guarda só o SHA-256 do token.

## Estrutura

```
src/
  TicketGate.Domain            regras de negócio, sem dependências
  TicketGate.Application       casos de uso (handlers) e portas
  TicketGate.Infrastructure    EF Core/PostgreSQL e adaptadores das portas
  TicketGate.Api               controllers, OpenAPI, ProblemDetails; serve a SPA
  TicketGate.MigrationService  aplica as migrations do EF Core e termina
  TicketGate.SweepJob          roda as varreduras uma vez e termina (Job agendado em produção)
  TicketGate.FakePixGateway    Gateway Pix Simulado: Cobranças (API Pix do BACEN) e Banco Simulado; Minimal API
  TicketGate.AppHost           orquestração Aspire (dev)
  TicketGate.ServiceDefaults   telemetria, health checks e resiliência compartilhados
  web/                         SPA React
infra/                         Bicep, script de deploy e configuração inicial da Azure
tests/
  TicketGate.Domain.UnitTests      invariantes do domínio (xUnit + Shouldly)
  TicketGate.Api.IntegrationTests  API real + PostgreSQL (Testcontainers) + Respawn
  TicketGate.ArchitectureTests     regras da Clean Architecture (NetArchTest)
  TicketGate.FakePixGateway.Tests  contrato da API do gateway + BR Code (PostgreSQL via Testcontainers)
  TicketGate.EndToEndTests         a stack inteira do AppHost, por HTTP e no navegador (Playwright)
  load/                            teste de carga da abertura de vendas (k6), rodado à mão
```

## Desenvolvimento

```sh
dotnet build TicketGate.slnx     # também regenera src/web/openapi/ticketgate-api.json
dotnet test --solution TicketGate.slnx   # precisa do Docker e do pnpm
```

Os testes de navegador instalam o Chromium do Playwright na primeira vez. Quando um falha, o trace fica em `playwright-traces`, na pasta de saída do projeto (no CI, nos artefatos da execução); abra em [trace.playwright.dev](https://trace.playwright.dev).

```sh
cd src/web
pnpm install
pnpm generate:api   # regenera o client (tipos, hooks, schemas Zod e handlers MSW) a partir do OpenAPI
pnpm lint && pnpm typecheck && pnpm test
```

Depois de mudar um contrato da API: `dotnet build` e `pnpm generate:api`, e faça commit dos dois resultados. O CI falha se algum deles estiver desatualizado.

Migrations: `dotnet ef migrations add <Nome> --project src/TicketGate.Infrastructure --output-dir Persistence/Migrations` (a ferramenta está no manifesto: `dotnet tool restore`).
O gateway tem as suas, aplicadas por ele mesmo ao subir: `dotnet ef migrations add <Nome> --project src/TicketGate.FakePixGateway --output-dir Persistence/Migrations`.
