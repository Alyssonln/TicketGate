# Desenvolvimento

## Como rodar

Pré-requisitos: [.NET 10 SDK](https://dotnet.microsoft.com/download) (ou mais novo), [Node.js 24+](https://nodejs.org), [pnpm](https://pnpm.io/installation) e Docker (ou Podman) rodando.

```sh
dotnet run --project src/TicketGate.AppHost
```

O AppHost do Aspire sobe o PostgreSQL, aplica as migrations (MigrationService) e o seed de desenvolvimento (12 Eventos com datas relativas a hoje e fotos da Unsplash, e 50 Compradores fictícios gerados com Bogus cujas compras são todo o vendido; ligado por `Seed:Demo=true`), sobe a API, a SPA (Vite), o Gateway Pix Simulado (com banco próprio, `fakepix`) e o Mailpit e abre o dashboard do Aspire, onde aparecem os endereços de cada recurso. Com a [Aspire CLI](https://aspire.dev) instalada, `aspire run` na raiz faz o mesmo.

- **SPA:** endpoint do recurso `web`. O Vite faz proxy de `/api` para a API, então navegador, SPA e API ficam na mesma origem (exigido pela autenticação por cookie, [ADR 0003](adr/0003-cookie-auth-instead-of-jwt.md)). Em produção, a própria API serve o build da SPA.
- **API:** endpoint do recurso `api`. Documentação interativa (Scalar) em `/docs` e documento OpenAPI em `/openapi/v1.json`.
- **Administrador de desenvolvimento:** `admin@ticketgate.local`, senha `admin-ticketgate` (parâmetro `admin-password` do AppHost; troque com `dotnet user-secrets set Parameters:admin-password <valor> --project src/TicketGate.AppHost`). Administradores só existem via seed; o cadastro público cria Compradores.
- **Gateway Pix Simulado:** recurso `fakepix-gateway`. A API o chama (configuração `PixGateway`) para emitir a Cobrança de cada Pedido. Imita um provedor Pix (subconjunto da API Pix do BACEN: `PUT`/`GET`/`PATCH /cob/{txid}`, com a chave do parâmetro `fakepix-api-key` no cabeçalho `X-Api-Key`) e gera BR Codes reais com recebedor fictício ("TICKETGATE DEMO"). O **Banco Simulado** fica em `/simulador/{txid}`: mostra a Cobrança e tem o botão Pagar; `POST /simulador/cob/{txid}/pagar` faz o mesmo para testes. Cada pagamento vira um webhook no formato BACEN para `/api/webhooks/pix` da API, assinado com HMAC-SHA256 sobre timestamp e corpo (parâmetro `pix-webhook-secret`) e reenviado com backoff exponencial (até 6 tentativas) até receber 2xx; a API marca o Pedido como pago, emite os Ingressos e avisa o checkout em tempo real (SignalR em `/api/hubs/orders`, com polling de reserva). Um Pix que chega depois de o Pedido expirar ou ser cancelado é devolvido inteiro: a API pede a Devolução (`PUT`/`GET /pix/{e2eid}/devolucao/{id}`, `EM_PROCESSAMENTO` e, após `FakePix:RefundProcessingTime`, `DEVOLVIDO`), e o Gateway avisa a conclusão pelo mesmo webhook, com o Pix trazendo `devolucoes`. No dev, a API varre a cada 30 s os Pedidos vencidos (`Orders:ExpirySweep`) e as Devoluções pendentes (`Refunds:Sweep`).
- **Demonstração (`DemoMode`, parâmetro `demo-mode` do AppHost, ligado no dev):** banner permanente, entrada em um clique como **Visitante** (um Comprador só seu, criado na hora com Ingressos válidos, um com Titular, Ingressos com Check-in num Evento passado, uma Solicitação de Cancelamento pendente, uma aprovada com Devolução concluída e um Pedido expirado) ou como o Administrador de demo, botão "Simular pagamento (demo)" no checkout, que abre o Banco Simulado, e a página "E-mails recebidos (demo)", que lê o outbox. O reset diário (`Seed:Reset=true` junto de `Seed:Demo=true` no MigrationService) apaga tudo, Visitantes inclusive, e reaplica o seed; em produção, um Job agendado faz isso às 04:00 (horário de Brasília).
- **E-mails:** o Comprador recebe e-mail quando o Pedido é criado, pago ou expira, quando uma Devolução é concluída e quando uma Solicitação de Cancelamento é decidida. Cada um é gravado num outbox (tabela `OutboxEmails`, já renderizado a partir de componentes Razor em pt-BR, sem QR, com link para "Meus ingressos") na mesma transação do fato de negócio; depois do commit, a API o envia via SMTP (MailKit) com retentativa e backoff (`Emails:Delivery`), sem desfazer o negócio se o envio falhar. No dev, tudo cai no **Mailpit** (recurso `mailpit`; a caixa de entrada fica no endpoint `http`). Fora do dev o envio fica desligado: a demo pública não manda e-mails.
- **Ingressos:** o QR de cada Ingresso carrega um token derivado por HMAC de uma chave fora do banco (parâmetro `ticket-token-key`; não troque depois de emitir Ingressos); o banco guarda só o SHA-256 do token.

Rodando localmente, o Sunset Eletrônico fica aberto por cerca de 29 horas depois do primeiro início, porque os dados de exemplo só são criados em um banco vazio. Para recomeçar em outro dia, pare o AppHost e apague o contêiner `postgres-…` e o volume `ticketgate.apphost-…-postgres-data` do Docker (isso apaga todos os dados locais).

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

## Testes e geração de código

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
