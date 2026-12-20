# TicketGate

[![CI](https://github.com/Alyssonln/TicketGate/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Alyssonln/TicketGate/actions/workflows/ci.yml)

Plataforma web de venda de ingressos para eventos, com pagamento via Pix (gateway simulado), reserva temporária de estoque e Check-in por QR code.

### ▶ [Abrir a demonstração](https://ticketgate.kindbay-dc49519f.brazilsouth.azurecontainerapps.io)

Sem cadastro: entre com um clique como Comprador ou como Administrador. É um projeto de portfólio: os dados são fictícios e nenhum dinheiro é movimentado.

![Página inicial do TicketGate: carrossel "Em alta" com as fotos dos Eventos e a lista dos próximos](docs/images/catalog.jpg)

| Checkout com Pix | Painel do Administrador |
|---|---|
| ![Checkout: contagem regressiva da Reserva, QR code do Pix e resumo do Pedido](docs/images/checkout.jpg) | ![Painel: vendidos, reservados, disponíveis e receita de um Evento, por tipo de ingresso e por dia](docs/images/admin.jpg) |

## O que vale olhar aqui

- **Nunca vende a mais.** 2.000 Compradores disputaram 500 Ingressos e exatamente 500 foram reservados ([resultado](#teste-de-carga)).
- **Aguenta um Pix que se comporta mal.** Webhook duplicado, fora de ordem, atrasado ou perdido, e Pix pago depois do prazo: o Pedido termina certo, e o que não deveria ter sido pago é devolvido.
- **Ingresso de uso único.** O banco guarda só o hash do QR; de dois Check-ins simultâneos, só um é aceito.
- **Testado de ponta a ponta.** Um navegador de verdade compra, paga, recebe o Ingresso e faz o Check-in, contra a stack inteira, em cada pull request.

**Backend:** .NET 10 / C#, ASP.NET Core, EF Core + PostgreSQL, SignalR, .NET Aspire. **Frontend:** React 19 / TypeScript, Vite, TanStack Query, Tailwind CSS, client gerado do OpenAPI com Orval.

## Demonstração

> O servidor dorme quando ninguém está usando. A primeira abertura e a primeira compra podem levar alguns segundos a mais.

O aviso no topo da página tem duas entradas de um clique:

| Entrada | O que você encontra |
|---|---|
| **Experimentar como Comprador** | uma conta só sua, já com Ingressos, um Check-in passado, cancelamentos e uma Devolução |
| **Entrar como Administrador** | o painel: Eventos, vendas, Pedidos com linha do tempo, cancelamentos e Check-in |

Um roteiro de 2 minutos:

1. Entre como Comprador, abra o **Sunset Eletrônico** (o Evento que está acontecendo agora) e compre 1 Ingresso.
2. Clique em **Simular pagamento (demo)** e pague no Banco Simulado. Experimente o *modo caos*, por exemplo o webhook duplicado. O checkout se atualiza sozinho.
3. Em **Meus ingressos**, copie o código abaixo do QR.
4. Em uma janela anônima, entre como Administrador, vá em **Check-in**, escolha o Evento e faça o Check-in do código duas vezes: a primeira é aceita, a segunda é recusada.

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

Tudo rodou em um notebook só, então os tempos servem para comparar versões do código, não para prever a produção. **O teste achou um problema real:** na primeira rodada a mediana foi de 26,3 s, porque API e gateway abriam mais conexões do que o PostgreSQL aceita. Limitadas, caiu para 5,7 s.

[Como o teste funciona, como ler os números e como repetir](tests/load/README.md).

## Publicação

Cada push no `main` que passa nos testes vai ao ar sozinho: o GitHub Actions gera as imagens, entra na Azure por OIDC (sem senha guardada), roda as migrations e só então publica a versão nova no Container Apps, com o banco no Neon. Tudo fica nas cotas gratuitas, e uma trava desliga a demo antes de existir cobrança.

[Detalhes, cotas e configuração](docs/deployment.md).

## Como rodar

Pré-requisitos: [.NET 10 SDK](https://dotnet.microsoft.com/download) (ou mais novo), [Node.js 24+](https://nodejs.org), [pnpm](https://pnpm.io/installation) e Docker (ou Podman) rodando.

```sh
dotnet run --project src/TicketGate.AppHost
```

Um comando sobe tudo (banco, API, SPA, Gateway e e-mails de teste) e abre o dashboard do Aspire, com o endereço de cada parte.

[Guia de desenvolvimento](docs/development.md): o que cada parte faz, a estrutura do código, os testes e a geração do client.
