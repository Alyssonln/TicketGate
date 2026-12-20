# Hospedagem a custo zero: Container Apps com escala a zero e Neon Free

A demo pública precisa ter **custo zero**. Por isso ela roda no Azure Container Apps (plano Consumption) com **escala a zero** e usa o banco do Neon Postgres Free. Esse requisito molda a arquitetura de três formas:
- nada pode depender de um processo sempre ligado;
- o trabalho periódico (expirar Reservas e acompanhar Devoluções pendentes a cada 15 min, e o reset diário da demo) roda como **Container Apps Jobs** agendados;
- as imagens de capa ficam no próprio Postgres, porque o Blob Storage é cobrado.

Ver [Onde a demo pública roda e como o CI/CD publica?](https://github.com/Alyssonln/TicketGate/issues/20).

## Considered Options

- **Container Apps com réplica mínima 1:** mantém os `BackgroundService`s ligados, mas custa alguns dólares por mês.
- **Google Cloud Run com Neon:** tem cota gratuita equivalente, mas perde a publicação nativa do Aspire.
- **VM Always Free da Oracle com Docker Compose:** fica sempre ligada e não tem partida a frio. Foi descartada porque a cota de ARM foi reduzida em 2026, há relatos de instâncias grátis desativadas e a manutenção do servidor seria nossa.
- **VPS paga:** viola o requisito de custo zero.

## Consequences

- **Expiração:** a lógica é um caso de uso único. Em produção, ele roda num Job a cada 15 min (`TicketGate.SweepJob`); no dev, num `BackgroundService`. O estoque de uma Reserva expirada pode levar até ~15 min a mais para voltar, e por isso leituras e ações tratam o Pedido vencido como expirado sem esperar a varredura.
- **Por que 15 min, e não 5:** o Neon só dorme depois de 5 min sem uso. Uma varredura a cada 5 min o manteria sempre acordado, e 0,25 CU o mês inteiro são ~182 CU-h, acima das 100 gratuitas. A cada 15 min são ~65 CU-h, e sobra para as visitas.
- **Chaves da sessão:** cada partida é uma máquina nova. As chaves que protegem os cookies ficam no banco (`Sessions:KeysInDatabase`); sem isso, todos seriam desconectados a cada partida. O reset da demo as preserva.
- **Uma réplica no máximo:** limita o gasto possível e dispensa um backplane para o SignalR.
- **Trava de consumo:** a cota é mensal e o excedente é cobrado, sem limite de gasto. Um Job soma a cada 4 horas os minutos em que as apps ficaram acordadas e as desliga com 2/3 da cota usados; o resto fica para os Jobs. Um orçamento da Azure só reagiria depois da cobrança, e um agendamento no GitHub Actions é desativado após 60 dias sem atividade no repositório.
- **Publicação sem `azd`:** o `azd` com Aspire cria um Azure Container Registry. As imagens vão para o GitHub Container Registry, gratuito para pacotes públicos, e a infraestrutura é um Bicep próprio (`infra/`).
- **Webhooks:** as retentativas do Gateway Pix Simulado só acontecem enquanto ele está acordado. A reconciliação antes de expirar (`GET /cob/{txid}`) é a rede de segurança.
- **Devoluções:** a varredura de Devoluções (caso de uso, como a expiração) pede de novo ao Gateway as que ele não recebeu e conclui as que ele já devolveu sem o webhook chegar (`GET /pix/{e2eid}/devolucao/{id}`).
- **E-mails:** o outbox é gravado na transação do fato de negócio e entregue por um caso de uso (`SendPendingEmails`) que, no dev, um `BackgroundService` roda a cada poucos segundos rumo ao Mailpit. A demo pública não envia nada (`Emails:Delivery:Enabled` desligado): as mensagens ficam no outbox, sem envio, e é dali que a página "E-mails recebidos (demo)" as lê. Se um provedor de e-mail real entrar um dia, o envio vira mais um Job agendado, como as varreduras.
- **Partida a frio:** leva alguns segundos na primeira visita. A SPA avisa que o servidor está acordando quando uma resposta demora mais de 3 s. Como é a própria API que serve a SPA, o navegador espera em branco até ela acordar; o aviso cobre o que vem depois (o banco, o Gateway) e quem já estava com a página aberta.
- **Imagens:** ficam em `bytea` atrás de `IImageStorage`. Trocar para Blob Storage depois é só trocar a implementação.
- **Cotas:** as cotas gratuitas mudam com o tempo. Reconfirme os valores antes de cada mudança relevante de carga.
