# Hospedagem a custo zero: Container Apps com escala a zero e Neon Free

A demo pública precisa ter **custo zero**. Por isso ela roda no Azure Container Apps (plano Consumption) com **escala a zero** e usa o banco do Neon Postgres Free. Esse requisito molda a arquitetura de três formas:
- nada pode depender de um processo sempre ligado;
- o trabalho periódico (expirar Reservas e acompanhar Devoluções pendentes a cada 5 min, e o reset diário da demo) roda como **Container Apps Jobs** agendados;
- as imagens de capa ficam no próprio Postgres, porque o Blob Storage é cobrado.

Ver [Onde a demo pública roda e como o CI/CD publica?](https://github.com/Alyssonln/TicketGate/issues/20).

## Considered Options

- **Container Apps com réplica mínima 1:** mantém os `BackgroundService`s ligados, mas custa alguns dólares por mês.
- **Google Cloud Run com Neon:** tem cota gratuita equivalente, mas perde a publicação nativa do Aspire.
- **VM Always Free da Oracle com Docker Compose:** fica sempre ligada e não tem partida a frio. Foi descartada porque a cota de ARM foi reduzida em 2026, há relatos de instâncias grátis desativadas e a manutenção do servidor seria nossa.
- **VPS paga:** viola o requisito de custo zero.

## Consequences

- **Expiração:** a lógica é um caso de uso único. Em produção, ele roda num Job a cada 5 min; no dev, num `BackgroundService`. O estoque de uma Reserva expirada pode levar até ~5 min a mais para voltar, e por isso leituras e ações tratam o Pedido vencido como expirado sem esperar a varredura.
- **Webhooks:** as retentativas do Gateway Pix Simulado só acontecem enquanto ele está acordado. A reconciliação antes de expirar (`GET /cob/{txid}`) é a rede de segurança.
- **Devoluções:** a varredura de Devoluções (caso de uso, como a expiração) pede de novo ao Gateway as que ele não recebeu e conclui as que ele já devolveu sem o webhook chegar (`GET /pix/{e2eid}/devolucao/{id}`).
- **E-mails:** o outbox é gravado na transação do fato de negócio e entregue por um caso de uso (`SendPendingEmails`) que, no dev, um `BackgroundService` roda a cada poucos segundos rumo ao Mailpit. A demo pública não envia nada (`Emails:Delivery:Enabled` desligado): as mensagens ficam no outbox, sem envio, e é dali que a página "E-mails recebidos (demo)" as lê. Se um provedor de e-mail real entrar um dia, o envio vira mais um Job agendado, como as varreduras.
- **Partida a frio:** leva alguns segundos na primeira visita, e a SPA mostra uma tela de "carregando".
- **Imagens:** ficam em `bytea` atrás de `IImageStorage`. Trocar para Blob Storage depois é só trocar a implementação.
- **Cotas:** as cotas gratuitas mudam com o tempo. Reconfirme os valores antes de cada mudança relevante de carga.
