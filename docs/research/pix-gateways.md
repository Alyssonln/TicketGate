# Pesquisa: como gateways Pix reais modelam Cobrança, QR, expiração e webhook

> Issue de origem: #2. Objetivo: tornar o **Gateway Pix Simulado** (`FakePixGateway`) fiel ao comportamento real.
> Pesquisa feita em 2026-12-16. Fontes primárias: especificação OpenAPI da **API Pix do BACEN** (v2.10.0), **Manual de Padrões para Iniciação do Pix** (v2.10.0), **Manual do BR Code** do BCB, e documentação oficial de **Efí**, **Mercado Pago** e **Asaas**.

## Resumo

- O padrão de mercado é o da **API Pix do BACEN**: a cobrança imediata (`cob`) é criada com `PUT /cob/{txid}` (o recebedor escolhe o `txid`, o que torna a criação idempotente) ou `POST /cob` (o PSP gera o `txid`). Ela tem `calendario.expiracao` em **segundos** (padrão **86400**) e status `ATIVA` → `CONCLUIDA` | `REMOVIDA_PELO_USUARIO_RECEBEDOR` | `REMOVIDA_PELO_PSP`.
- **Expirar não é um status** na API do BACEN: a cobrança continua `ATIVA` e a expiração é calculada a partir de `criacao + expiracao`. Gateways "de varejo" (Mercado Pago, Asaas) expõem estados próprios, mais amigáveis.
- O QR / copia-e-cola é um **BR Code** (TLV no padrão EMV MPM) com CRC16-CCITT. No QR **dinâmico** ele carrega só uma **URL**. O valor e o `txid` reais vêm do payload JSON assinado (JWS) servido por essa URL.
- O webhook do BACEN é um `POST {webhookUrl}/pix` com corpo `{"pix": [...]}` (pode **agrupar** vários Pix), autenticado por **mTLS**. Mercado Pago usa assinatura **HMAC-SHA256** no header `x-signature`; Asaas usa um **token estático** no header `asaas-access-token`.
- Todos fazem **retentativas** com backoff quando a resposta não é 2xx/200. Portanto a entrega é **pelo menos uma vez**, e o receptor precisa deduplicar (por `endToEndId` ou id do evento).

---

## 1. Cobrança imediata (`cob`): API Pix do BACEN

Endpoints (tag `Cob`, OpenAPI do BACEN):

| Operação | Endpoint | Observação |
|---|---|---|
| Criar com `txid` do recebedor | `PUT /cob/{txid}` → `201` | escopo OAuth `cob.write` |
| Criar com `txid` gerado pelo PSP | `POST /cob` → `201` | "neste caso, o txid deve ser definido pelo PSP" |
| Revisar | `PATCH /cob/{txid}` → `200` | "A revisão deve ser incrementada em 1" |
| Consultar | `GET /cob/{txid}` (`?revisao=` opcional) | escopo `cob.read` |

Fonte: [bacen/pix-api `openapi.yaml`](https://github.com/bacen/pix-api/blob/master/openapi.yaml), paths `/cob/{txid}` e `/cob`.

**`txid`:** padrão `[a-zA-Z0-9]{26,35}` na criação. É "criado exclusivamente pelo usuário recebedor" e "único por CPF/CNPJ do usuário recebedor", e cabe ao PSP validar essa regra (schema `TxId`). Em um Pix recebido o padrão é mais frouxo, `[a-zA-Z0-9]{1,35}` (schema `Pix`).

**Exemplo de resposta** (`cobResponse1`, resumido):

```json
{
  "calendario": { "criacao": "2020-09-09T20:15:00.358Z", "expiracao": 3600 },
  "txid": "7978c0c97ea847e78e8849634473c1f1",
  "revisao": 0,
  "loc": { "id": 789, "location": "pix.example.com/qr/9d36b84fc70b478fb95c12729b90ca25", "tipoCob": "cob" },
  "location": "pix.example.com/qr/9d36b84fc70b478fb95c12729b90ca25",
  "status": "ATIVA",
  "devedor": { "cnpj": "12345678000195", "nome": "Empresa de Serviços SA" },
  "valor": { "original": "37.00", "modalidadeAlteracao": 1 },
  "chave": "...",
  "pixCopiaECola": "000201...6304XXXX"
}
```

- Valores monetários são **strings** com 2 casas (`\d{1,10}\.\d{2}`), não números.
- `revisao` começa em 0 e só é incrementada por `PATCH`/`PUT` ([Manual de Padrões, §2.7.1](https://www.bcb.gov.br/content/estabilidadefinanceira/pix/Regulamento_Pix/II_ManualdePadroesparaIniciacaodoPix.pdf)).

### Expiração

Schema `CobExpiracao`: `expiracao` é o "Tempo de vida da cobrança, especificado em segundos a partir da data de criação (Calendario.criacao)", com `default: 86400` (24 h). Se `expiracao <= 0` a criação é rejeitada (erro `CobOperacaoInvalida`).

Provedores:
- **Mercado Pago:** padrão de **24 h**, configurável entre **30 min e 30 dias** (`date_of_expiration` em `/v1/payments`; `expiration_time` ISO 8601 em `/v1/orders`) ([MP: integrar Pix](https://www.mercadopago.com.br/developers/pt/docs/checkout-api-payments/integration-configuration/integrate-pix)).
- **Asaas:** o QR dinâmico (`GET /v3/payments/{id}/pixQrCode` → `encodedImage`, `payload`, `expirationDate`) expira **12 meses após o vencimento** da cobrança e "pode ser pago apenas uma vez" ([Asaas: QR Code Pix](https://docs.asaas.com/reference/obter-qr-code-para-pagamentos-via-pix)).

### Estados (`CobStatus`)

Do schema `CobStatus`:

| Status | Significado |
|---|---|
| `ATIVA` | gerada, ainda não paga nem removida |
| `CONCLUIDA` | já paga, "não pode acolher outro pagamento" |
| `REMOVIDA_PELO_USUARIO_RECEBEDOR` | o recebedor pediu remoção (via `PATCH` com `status`) |
| `REMOVIDA_PELO_PSP` | o PSP removeu |

Ponto importante: é o "Estado do **registro** da cobrança. Não se confunde com o estado da cobrança em si, ou seja, não guarda relação com o fato de a cobrança encontrar-se vencida ou **expirada**". Uma `cob` expirada continua `ATIVA` na API. Só a URL do payload pode passar a responder com um HTTP adequado: "payloads que representem cobranças já concluídas, expiradas ou removidas podem retornar um HTTP status que apresente semântica adequada", por exemplo `410 Gone` ou `404` (Manual de Padrões, §2.7.3).

Regras de transição (erros `CobOperacaoInvalida`): não se altera uma cobrança que não esteja `ATIVA`, e não se pode mudar para `REMOVIDA_PELO_USUARIO_RECEBEDOR` junto com outras alterações.

Estados de varejo, para comparação:
- **Mercado Pago `/v1/payments`:** após criar, `status: "pending"` com `status_detail: "pending_waiting_transfer"`. Na API de Orders aparece `action_required` / `waiting_transfer`, e pagamentos não pagos podem ser cancelados nesse estado.
- **Asaas:** eventos de webhook como `PAYMENT_CREATED`, `PAYMENT_CONFIRMED` e `PAYMENT_RECEIVED` ([Asaas: webhooks](https://docs.asaas.com/docs/about-webhooks)).

---

## 2. BR Code / Pix Copia e Cola (EMV MPM)

O "copia e cola" é **a mesma string** codificada no QR. É uma sequência TLV (`ID` de 2 dígitos + `tamanho` de 2 dígitos + `valor`) do padrão EMV QRCPS-MPM ([Manual do BR Code](https://www.bcb.gov.br/content/config/Documents/BR_Code_MANUAL_Version_2_May_2020.pdf); Manual de Padrões, §2.6–2.7).

| ID | Campo | Valor no Pix |
|---|---|---|
| `00` | Payload Format Indicator | `01` |
| `01` | Point of Initiation Method | `12` = dinâmico, "não deve ser utilizado mais de uma vez" (omitido no estático) |
| `26` | Merchant Account Information | sub `00` GUI = `br.gov.bcb.pix`; **estático**: sub `01` = chave Pix; **dinâmico**: sub `25` = URL do payload (sem `https://`) |
| `52` | Merchant Category Code | `0000` |
| `53` | Moeda | `986` (BRL) |
| `54` | Valor | opcional (ex.: `100.50`) |
| `58` | País | `BR` |
| `59` | Nome do recebedor | até 25 caracteres (o pagador mostra o nome do DICT, não este) |
| `60` | Cidade | até 15 caracteres |
| `62` | Additional Data | sub `05` (txid / Reference Label) = `***` quando não informado |
| `63` | CRC16 | 4 dígitos hex, CRC16-CCITT (polinômio `0x1021`, inicial `0xFFFF`), calculado sobre toda a string **incluindo** `6304` |

Exemplo **dinâmico** do Manual de Padrões (§2.7.2):

```
00020101021226700014br.gov.bcb.pix2548pix.example.com/8b3da2f39a4140d1a91abd93113bd4415204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***630464E4
```

Regras do QR dinâmico (Manual de Padrões, §2.7):
- "Os campos Valor e Identificador da Transação (txid) **não devem ser preenchidos** no QR Code dinâmico. Se preenchidos, seu conteúdo deve ser ignorado". Valem os campos do payload JSON obtido pela URL.
- O PSP pagador acessa `https://{location}` via HTTPS e recebe um **JWS** (`application/jose`) assinado pelo PSP recebedor. O payload contém `revisao`, `calendario.{criacao,apresentacao,expiracao}`, `devedor`, `valor.original`, `chave`, `txid`, `solicitacaoPagador`, `infoAdicionais` e `status`.

Verificação feita: implementei o CRC16-CCITT-FALSE e conferi os exemplos oficiais. O estático `...6304` → `1D3D` e o dinâmico → `64E4` batem com o manual, e o exemplo `pixCopiaECola` da OpenAPI → `7741` também bate. Um gerador de BR Code de verdade é, portanto, trivial de implementar.

Provedores devolvem a mesma string com nomes diferentes: `pixCopiaECola` (BACEN/Efí), `point_of_interaction.transaction_data.qr_code` + `qr_code_base64` + `ticket_url` (Mercado Pago), `payload` + `encodedImage` (Asaas).

---

## 3. Webhook

### BACEN / Efí (padrão API Pix)

- Configuração: `PUT /webhook/{chave}` com `{"webhookUrl": "..."}` (escopo `webhook.write`). Só são notificados "Pix associados a um txid".
- Callback: **`POST {webhookUrl}/pix`**. O sufixo `/pix` é adicionado automaticamente. A Efí permite evitá-lo com `?ignorar=` na URL ([Efí: webhooks](https://dev.efipay.com.br/docs/api-pix/webhooks)).
- Corpo (`WebhookPixBody`): um **array** `pix`. "É possível agrupar Pix associados a uma mesma chave para economizar acionamentos múltiplos". O callback também é disparado quando uma devolução atinge `DEVOLVIDO` ou `NAO_REALIZADO`.

```json
{
  "pix": [
    {
      "endToEndId": "E12345678202009091221kkkkkkkkkkk",
      "txid": "c3e0e7a4e7f1469a9f782d3d4999343c",
      "chave": "2c3c7441-b91e-4982-3c25-6105581e18ae",
      "valor": "110.00",
      "horario": "2020-09-09T20:15:00.358Z",
      "infoPagador": "0123456789"
    }
  ]
}
```

- O webhook **não traz o status da cobrança**, apenas o Pix recebido (`endToEndId` é o id único da transação no SPI). A conciliação é feita por `txid`.
- **Autenticação:** "Este serviço está protegido por uma camada de autenticação **mTLS**" (OpenAPI, callback `listaPix`). Na Efí, o servidor do cliente precisa confiar na cadeia de certificados da Efí (TLS ≥ 1.2). Como reforços opcionais, a Efí sugere filtrar o IP de origem e acrescentar um `?hmac=<segredo>` próprio na URL cadastrada. **Não há assinatura do corpo.**
- **SLA:** fica a cargo de cada PSP, mas deve ser "um aviso on-line da ocorrência do pagamento".
- **Retentativas (Efí):** espera HTTP **2XX**, com timeout de **60 s**. Em caso de falha, faz **até 9 novas tentativas** com backoff (imediato; 5, 5, 5 min; 10, 20, 40, 80, 160 min). Há ainda reenvio manual via `POST /v2/gn/webhook/reenviar`.

### Mercado Pago

- Corpo enxuto, só com referência: `{ "id", "live_mode", "type": "payment", "date_created", "user_id", "api_version", "action": "payment.created", "data": { "id" } }`. O receptor deve depois **buscar o recurso** em `GET /v1/payments/{id}`.
- Assinatura: header `x-signature: ts=<timestamp>,v1=<hmac>`. O HMAC-SHA256 (hex), com a chave secreta do painel, é calculado sobre o manifesto `id:[data.id];request-id:[x-request-id];ts:[ts];`. Campos ausentes são omitidos do manifesto, e um `data.id` alfanumérico vai em minúsculas.
- Resposta esperada: **200 ou 201 em até 22 s**. Caso contrário, há retentativas **a cada 15 min** até haver resposta, com o prazo prorrogado após a terceira tentativa.
- Fonte: [MP: Webhooks](https://www.mercadopago.com.br/developers/pt/docs/your-integrations/notifications/webhooks).

### Asaas

- Não assina o corpo. Envia o `authToken` escolhido no cadastro (32 a 255 caracteres) no header **`asaas-access-token`**, e o receptor compara com o valor salvo.
- Só **HTTP 200** é considerado sucesso. As retentativas seguem intervalos crescentes (30 s, 1, 3,5, 5, 15 e 25 min, depois horas). Após **15 falhas consecutivas a fila é pausada/interrompida**, e eventos parados por mais de **14 dias** são descartados.
- Em modo `SEQUENTIALLY`, um evento penalizado bloqueia os seguintes.
- Fontes: [Asaas: Webhooks FAQ](https://docs.asaas.com/docs/webhooks-faq), [Fila pausada](https://docs.asaas.com/docs/webhooks-queue-paused), [Penalização de filas](https://docs.asaas.com/docs/penalização-de-filas).

---

## 4. Idempotência

- **Criação de cobrança:**
  - BACEN: `PUT /cob/{txid}` é idempotente por natureza, porque o `txid` é escolhido pelo recebedor e é único por CNPJ. Repetir o `PUT` de uma cobrança `ATIVA` cria uma revisão em vez de uma cobrança nova. Alterar uma que não está `ATIVA` é rejeitado.
  - Mercado Pago: exige o header **`X-Idempotency-Key`** (ex.: UUID v4) em `POST /v1/payments` e `/v1/orders`, para "evitar pagamentos duplicados".
  - A devolução BACEN (`PUT /pix/{e2eid}/devolucao/{id}`) segue o mesmo padrão de id escolhido pelo cliente.
- **Webhook:** todos os provedores reentregam, e o BACEN pode agrupar. A entrega é **pelo menos uma vez**, e cabe ao receptor deduplicar (`endToEndId` no BACEN/Efí, `id` do evento no MP/Asaas) e responder 2xx rapidamente.
- **Um pagamento por cobrança:** uma `cob` `CONCLUIDA` "não pode acolher outro pagamento", e o QR dinâmico do MP "deverá ser utilizado somente uma vez".

---

## 5. Implicações para o nosso `FakePixGateway`

Recomendações para a simulação ficar fiel sem exagerar no escopo:

1. **Modelar a Cobrança no formato `cob` do BACEN**, que é o padrão neutro de mercado: `txid` (`[a-zA-Z0-9]{26,35}`, gerado pela plataforma a partir do Pedido), `calendario.criacao`, `calendario.expiracao` (segundos), `valor.original` (string `"123.45"`), `status`, `revisao`, `location`, `pixCopiaECola`.
2. **Criação idempotente:** usar `PUT /cob/{txid}` com `txid` derivado do Pedido. Um retry da plataforma não gera uma segunda Cobrança.
3. **Status:** `ATIVA`, `CONCLUIDA`, `REMOVIDA_PELO_USUARIO_RECEBEDOR` e `REMOVIDA_PELO_PSP`, sem status "EXPIRADA" no gateway. A expiração é derivada (`agora > criacao + expiracao`). O fake deve **recusar pagamento simulado de Cobrança expirada ou não `ATIVA`**, e a URL do payload pode responder `410`. A expiração da Cobrança deve ser alinhada com a expiração da **Reserva** (ver decisão sobre a Reserva), por exemplo `expiracao` igual ao TTL da Reserva.
4. **BR Code real:** gerar a string EMV de verdade (QR dinâmico: `01=12`, `26.25=<location>`, `62.05=***`, CRC16-CCITT), que é barato e permite que o QR exibido seja tecnicamente válido. Como a URL não aponta para um PSP real, nenhum app bancário vai conseguir pagá-lo, o que é bom para um portfólio. O "pagamento" acontece por um endpoint/botão do simulador.
5. **Webhook no formato BACEN:** `POST {webhookUrl}/pix` com `{"pix":[{endToEndId, txid, chave, valor, horario}]}`. `endToEndId` sintético no formato `E` + ISPB (8 dígitos) + data/hora + sufixo, 32 caracteres no total.
6. **Autenticação do webhook:** mTLS é pesado demais para o projeto. A alternativa realista e simples é **HMAC-SHA256 no estilo Mercado Pago** (`x-signature: ts=...,v1=...` sobre um manifesto com id + ts) e um segredo compartilhado, com rejeição de `ts` antigo (anti-replay). Documentar que gateways BACEN/Efí usam mTLS no lugar disso.
7. **Retentativas e duplicatas propositais:** o fake deve reentregar com backoff enquanto não receber 2xx (ex.: imediato, 5 s, 30 s, 2 min... em escala reduzida) e ter um modo que **entrega o mesmo evento duas vezes** e **fora de ordem**. Assim o receptor da plataforma é obrigado a ser idempotente (dedupe por `endToEndId`, transição `ATIVA→CONCLUIDA` condicional).
8. **Receptor da plataforma:** validar a assinatura, persistir o evento, responder 2xx rápido e processar de forma assíncrona. Opcionalmente, reconsultar `GET /cob/{txid}` antes de emitir Ingressos ("fetch after notify", como recomendam MP e Asaas).
9. **Pagamento após expiração ou duplicado:** como no mundo real o Pix já liquidou, o caminho correto é registrar o pagamento e disparar uma devolução/estorno, em vez de ignorá-lo. Vale ter um cenário simulável para exercitar isso, mesmo que a devolução seja só registrada.

---

## Fontes

- BACEN, API Pix: [`openapi.yaml` v2.10.0](https://github.com/bacen/pix-api/blob/master/openapi.yaml) (schemas `TxId`, `CobExpiracao`, `CobStatus`, `Pix`, `WebhookPixBody`; paths `/cob`, `/cob/{txid}`, `/webhook/{chave}`). Visualização em [bacen.github.io/pix-api](https://bacen.github.io/pix-api/).
- BCB, [Manual de Padrões para Iniciação do Pix v2.10.0](https://www.bcb.gov.br/content/estabilidadefinanceira/pix/Regulamento_Pix/II_ManualdePadroesparaIniciacaodoPix.pdf), §2.5–2.7 (BR Code, QR estático/dinâmico, payload JSON/JWS), §3.1 (Pix Copia e Cola), Anexo II (mTLS / OAuth na API Pix).
- BCB, [Manual do BR Code (v2, maio/2020)](https://www.bcb.gov.br/content/config/Documents/BR_Code_MANUAL_Version_2_May_2020.pdf) (estrutura EMV, campo 62.05, CRC16).
- Efí, [Webhooks da API Pix](https://dev.efipay.com.br/docs/api-pix/webhooks).
- Mercado Pago, [Integrar Pix (Payments)](https://www.mercadopago.com.br/developers/pt/docs/checkout-api-payments/integration-configuration/integrate-pix), [Integrar Pix (Orders)](https://www.mercadopago.com.br/developers/pt/docs/checkout-api/integration-configuration/integrate-pix), [Webhooks](https://www.mercadopago.com.br/developers/pt/docs/your-integrations/notifications/webhooks).
- Asaas, [Pix](https://docs.asaas.com/docs/pix), [QR Code dinâmico](https://docs.asaas.com/reference/obter-qr-code-para-pagamentos-via-pix), [Sobre webhooks](https://docs.asaas.com/docs/about-webhooks), [FAQ de webhooks](https://docs.asaas.com/docs/webhooks-faq), [Fila pausada](https://docs.asaas.com/docs/webhooks-queue-paused).

### Lacunas

- Os detalhes de retentativa do Asaas vieram parcialmente de um resumo de busca e da página de FAQ/fila. A página de "penalização de filas" diverge sobre "qualquer 2xx" vs. "só 200". Para um provedor real, responder exatamente `200` é o mais seguro.
- Não verifiquei o formato exato do `endToEndId` no Manual de Padrões. O formato sugerido no item 5.5 segue os exemplos da OpenAPI (`E` + 8 dígitos ISPB + `yyyyMMddHHmm` + 11 caracteres).
