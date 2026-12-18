# TicketGate

Plataforma de venda de ingressos para eventos: um Administrador publica Eventos e Compradores compram Ingressos pagando via Pix. (Documentação em português; no código, use o termo em inglês entre parênteses.)

## Pessoas

**Administrador** (`Admin`):
Pessoa da própria plataforma que cadastra e gerencia Eventos e seus Tipos de Ingresso.
_Avoid_: Organizador, produtor, dono do evento

**Comprador** (`Buyer`):
Pessoa com conta na plataforma que faz Pedidos e possui Ingressos.
_Avoid_: Cliente, usuário, consumidor

**Visitante** (`DemoVisitor`):
Comprador criado na hora para quem experimenta a demonstração, já com histórico fictício, e apagado no reinício diário.
_Avoid_: Convidado, guest, usuário de teste

## Catálogo

**Evento** (`Event`):
Acontecimento com um único local, data e horário, para o qual se vendem Ingressos.
_Avoid_: Show, sessão, apresentação

**Tipo de Ingresso** (`TicketType`):
Categoria de acesso a um Evento (ex.: Pista, VIP, Meia) com preço e estoque próprios; não há assento marcado.
_Avoid_: Lote, setor, categoria, assento

## Compra

**Pedido** (`Order`):
Intenção de compra de um Comprador para uma ou mais quantidades de Tipos de Ingresso de um mesmo Evento, paga por uma única Cobrança.
_Avoid_: Compra, carrinho, transação

**Item do Pedido** (`OrderItem`):
Quantidade de um Tipo de Ingresso dentro de um Pedido, com o preço unitário vigente no momento do Pedido.
_Avoid_: Linha, produto

**Código do Pedido** (`OrderCode`):
Identificador curto e legível de um Pedido mostrado ao Comprador (ex.: `TG-7K3Q9X`).
_Avoid_: Número do pedido, protocolo

**Reserva** (`Reservation`):
Retenção temporária de estoque que um Pedido aguardando pagamento mantém, e que expira se o pagamento não chegar a tempo.
_Avoid_: Bloqueio, hold, lock

**Cobrança** (`Charge`):
Solicitação de pagamento Pix emitida pelo Gateway para um Pedido, apresentada ao Comprador como QR code.
_Avoid_: Pagamento, fatura, boleto

**Gateway Pix Simulado** (`FakePixGateway`):
Serviço que imita um provedor de pagamento Pix real: emite Cobranças e notifica a plataforma quando são pagas.
_Avoid_: Mock, PSP, banco

**Banco Simulado** (`FakeBank`):
Página do Gateway Pix Simulado que faz o papel do app do banco do Comprador, onde uma Cobrança é paga na demonstração.
_Avoid_: Simulador, checkout, app do banco

**Modo caos** (`Chaos`):
Opções do Banco Simulado, só com `DemoMode`, que forçam falhas reais de integração ao pagar — webhook duplicado, fora de ordem, atrasado, Pix após a expiração da Cobrança — para mostrar a plataforma continuando correta.
_Avoid_: Modo de falhas, modo de teste

**Devolução** (`Refund`):
Retorno, pelo Gateway, de um valor pago via Pix ao Comprador que o pagou: o de um Ingresso cancelado, ou o Pix inteiro que chegou depois de o Pedido ter expirado ou sido cancelado.
_Avoid_: Estorno, reembolso, chargeback

## Acesso

**Ingresso** (`Ticket`):
Direito de entrada de uma pessoa em um Evento, emitido após o pagamento do Pedido, com QR code próprio e uso único.
_Avoid_: Bilhete, voucher, entrada

**Titular** (`Holder`):
Pessoa identificada opcionalmente (nome e CPF) como quem usará um Ingresso; pode diferir do Comprador.
_Avoid_: Portador, participante, dono

**Solicitação de Cancelamento** (`CancellationRequest`):
Manifestação do Comprador de que quer cancelar um Ingresso, que só tem efeito quando aprovado por um Administrador.
_Avoid_: Pedido de cancelamento, estorno

**Check-in** (`CheckIn`):
Validação de um Ingresso na entrada do Evento, que o marca como usado.
_Avoid_: Validação, leitura, baixa
