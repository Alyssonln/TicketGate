# Pesquisa: QR do Ingresso infalsificável e validável uma única vez

> Ticket: [#4](https://github.com/Alyssonln/TicketGate/issues/4) — wayfinder:research.
> Objetivo: levantar abordagens e trade-offs para o conteúdo do QR do **Ingresso** (`Ticket`) e para o **Check-in** (`CheckIn`). **Não** contém decisão final — ela fica para o ticket de grilling que este bloqueia (#13).

Termos seguem o [GLOSSARY.md](../../GLOSSARY.md). Cada afirmação técnica traz a fonte entre colchetes; a lista completa está no fim.

---

## 1. O problema em uma frase

Depois do pagamento, cada Ingresso recebe um QR. Na entrada, um leitor lê o QR e o Check-in precisa:

1. **Rejeitar falsificações** (QR inventado ou alterado);
2. **Rejeitar enumeração** (adivinhar QRs válidos de outras pessoas);
3. **Aceitar o Ingresso exatamente uma vez**, mesmo que duas portarias leiam o mesmo QR ao mesmo tempo;
4. Lidar com o fato de que **um QR é só uma imagem** — pode ser printado, fotografado e repassado.

Os itens 1–3 são resolvidos com criptografia + banco de dados. O item 4 **não tem solução puramente criptográfica**: só dá para reduzir a janela de abuso (ver §5).

---

## 2. Abordagens para o conteúdo do QR

### 2.1 Identificador opaco aleatório, consultado no servidor

O QR contém apenas um valor aleatório (ex.: 128 bits) que não significa nada sozinho; o servidor guarda o mapeamento `código → Ingresso`.

- **Infalsificabilidade vem da entropia**, não de assinatura: com 128 bits gerados por CSPRNG, adivinhar um código válido é inviável. A OWASP recomenda que identificadores de sessão (o mesmo tipo de "segredo portador") tenham pelo menos 64 bits de entropia e sejam gerados por CSPRNG [OWASP-Session].
- Em .NET: `RandomNumberGenerator.GetBytes(int)` (estático, .NET 6+) "cria um array de bytes com valores aleatórios criptograficamente fortes" [MS-RNG]. Evitar `System.Random` e não depender de `Guid.NewGuid()` como fonte de segredo (a documentação do `Guid` fala em baixa chance de colisão, não em imprevisibilidade criptográfica).
- **Nunca usar o ID sequencial/PK** do Ingresso no QR — isso permite enumeração trivial.
- Revogação, cancelamento/reembolso, troca de titular: tudo é **imediato**, basta mudar o registro no banco (o código é só um ponteiro).
- Não vaza dados: o QR não carrega nome, evento, preço etc. (a OWASP sugere justamente "manter dados sensíveis no servidor atrás de uma referência opaca" quando o payload seria legível [OWASP-JWT]).
- Recomenda-se armazenar **o hash** do código (ex.: SHA-256), não o código em claro, para que um vazamento do banco não gere QRs válidos — análogo a como se guarda tokens de reset de senha.
- **Limitação:** exige o servidor (ou uma cópia da lista) no momento do Check-in. Validação offline só com lista pré-carregada no leitor.

### 2.2 Token assinado com HMAC (formato próprio e compacto)

O QR contém `id || HMAC(chave, id [|| eventoId || versão])`. O servidor (ou o leitor, se tiver a chave) recalcula o HMAC e compara.

- HMAC fornece autenticação de mensagem com uma chave secreta compartilhada [RFC2104].
- A RFC 2104 permite **truncar** o MAC, recomendando manter pelo menos metade do tamanho do hash e no mínimo 80 bits [RFC2104 §5]. Para HMAC-SHA256, truncar para 128 bits respeita ambos os limites e reduz o QR.
- Comparação deve ser em tempo constante: `CryptographicOperations.FixedTimeEquals` compara "em tempo que depende do tamanho, mas não dos valores" das sequências [MS-FixedTime].
- Ganho real em relação ao 2.1: o servidor/leitor consegue **descartar QRs forjados sem ir ao banco** (filtro barato) e, com a chave, até **offline**. Mas *uso único* continua exigindo estado (§4) — a assinatura não sabe se o Ingresso já entrou.
- Risco: HMAC é simétrico — **quem valida também consegue emitir**. Colocar a chave em cada leitor/app de portaria significa que o vazamento de um aparelho permite forjar Ingressos de qualquer Evento. Mitigar com chave por Evento (derivada) e rotação.

### 2.3 JWT (RFC 7519) — JWS com HS256 ou ES256/EdDSA

- O JWT define claims padronizadas úteis aqui: `jti` ("identificador único do JWT", que "pode ser usado para evitar replay") e `exp` (após esse instante o token "MUST NOT be accepted") [RFC7519 §4.1.4, §4.1.7].
- **Payload assinado não é sigiloso**: é só base64url; qualquer um que leia o QR lê os claims. Para sigilo, usar JWE [RFC7519; OWASP-JWT].
- Armadilhas documentadas pela OWASP [OWASP-JWT]:
  - aceitar `alg: none`;
  - confusão de algoritmo (chave pública usada como segredo HMAC) → sempre fixar uma *allowlist* de algoritmos;
  - segredo HMAC fraco → ≥ 256 bits gerados por CSPRNG para HS256;
  - **revogação** exige estado extra (denylist por `jti`, expiração curta) — e a denylist não deve ser chaveada pelo token bruto/hash, por maleabilidade de codificação.
- Com assinatura **assimétrica** (ES256/EdDSA), o leitor só precisa da **chave pública**: pode validar offline sem conseguir emitir. Esse é o principal argumento a favor de token assinado em relação ao 2.2.
- Custo: o JWT é verboso (header JSON + payload JSON + assinatura em base64url) → QR bem mais denso (§3).
- Ecossistema .NET maduro (`Microsoft.IdentityModel.JsonWebTokens`), o que ajuda num portfólio — mas é ferramenta desenhada para autorização HTTP, não para códigos de barras.

### 2.4 PASETO

- Alternativa ao JWT sem negociação de algoritmo: o cabeçalho fixo (`v4.public.` / `v4.local.`) é verificado e a chave é amarrada a uma versão/propósito [PASETO-v4], eliminando as classes `alg: none`/confusão de algoritmo.
- `v4.public` = Ed25519 (assinatura de 64 bytes); `v4.local` = criptografia autenticada XChaCha20 + BLAKE2b (32 bytes de nonce + 32 bytes de tag) [PASETO-v4].
- Tamanho semelhante ao JWT (base64url + prefixo), e o suporte em .NET é de bibliotecas de terceiros (menos padrão que JWT). Mesmo limite: não resolve uso único sozinho.

### 2.5 Formato binário próprio com assinatura assimétrica

Variante "mínima" do 2.3: `versão(1B) || id(16B) || assinaturaEd25519(64B)` ≈ 81 bytes. Mantém validação offline só com chave pública e cabe num QR bem menor que um JWT. Custo: formato caseiro (precisa de versionamento e testes próprios) e Ed25519 no .NET depende da versão do runtime/biblioteca — verificar antes de escolher.

---

## 3. Tamanho do payload × densidade do QR

QR codes crescem de 21×21 módulos (versão 1) em +4 módulos por lado a cada versão [QRCode.com]. Mais dados ou mais correção de erro ⇒ versão maior ⇒ módulos menores ⇒ leitura pior em tela com brilho baixo, câmeras ruins ou print amassado. Os níveis de correção recuperam ~7% (L), ~15% (M), ~25% (Q) e ~30% (H) [QR-ECC].

Capacidade por versão (caracteres) [Thonky]:

| Versão (módulos) | Alfanum. M | Byte M | Alfanum. Q | Byte Q |
|---|---|---|---|---|
| 2 (25×25) | 38 | 26 | 29 | 20 |
| 3 (29×29) | 61 | 42 | 47 | 32 |
| 4 (33×33) | 90 | 62 | 67 | 46 |
| 5 (37×37) | 122 | 84 | 87 | 60 |
| 6 (41×41) | 154 | 106 | 108 | 74 |
| 8 (49×49) | 221 | 152 | 157 | 108 |

Observação: o modo **alfanumérico** aceita só `0-9 A-Z espaço $ % * + - . / :` e é ~1,45× mais denso que o modo byte. Base32 maiúsculo (RFC 4648, `A-Z2-7`) cabe nele; base64url **não** (tem minúsculas, `_`).

Estimativas (cálculo próprio a partir da tabela acima, nível M):

| Abordagem | Payload | Tamanho aprox. | Versão mínima (M) |
|---|---|---|---|
| 2.1 Opaco 128 bits, base32 | 16 B | 26 chars alfanum. | **2** (25×25) |
| 2.1 Opaco 128 bits, base64url | 16 B | 22 chars byte | **2** |
| 2.2 id 128 b + HMAC-SHA256/128, base32 | 32 B | 52 chars alfanum. | **3** (29×29) |
| 2.5 id + Ed25519, binário | ~81 B | 81 bytes | **5** (37×37) |
| 2.3 JWT ES256/HS256 mínimo (`jti`, `exp`, evento) | — | ~170–250 chars byte | **≥ 9** (fora da tabela; v8-M comporta só 152 bytes) |
| 2.4 PASETO v4.public equivalente | — | ~170–200 chars byte | **≥ 9** |

Conclusão de densidade: opaco e HMAC truncado geram QRs pequenos e robustos (dá para usar nível Q/H); JWT/PASETO forçam QRs grandes. Se o QR tiver prefixo de URL (ex.: `https://ticketgate.../c/XXXX`), somar o tamanho do prefixo.

---

## 4. Uso único atômico (Check-in duplo simultâneo)

O risco clássico é *check-then-act*: duas portarias leem o mesmo QR, ambas fazem `SELECT` ("não usado"), ambas fazem `UPDATE` e ambas liberam a entrada.

A forma robusta é **um único UPDATE condicional** e checar as linhas afetadas:

```sql
UPDATE tickets
SET checked_in_at = now(), checked_in_by = @gate
WHERE code_hash = @hash AND event_id = @event AND checked_in_at IS NULL AND status = 'Valid';
-- 1 linha afetada => entrada liberada; 0 => já usado / inválido (consultar para mensagem)
```

- No PostgreSQL em *Read Committed*, se duas transações atualizam a mesma linha, a segunda **espera** a primeira; após o commit, a condição `WHERE` é **reavaliada na nova versão da linha** — portanto o segundo `UPDATE` vê `checked_in_at` preenchido e afeta 0 linhas [PG-Iso]. (SQL Server tem comportamento equivalente via bloqueio de atualização na linha.)
- No EF Core, `ExecuteUpdateAsync` emite exatamente esse `UPDATE ... WHERE` sem carregar a entidade e **retorna o número de linhas afetadas**, que a documentação sugere usar para controle de concorrência manual [EF-ExecUpdate]. Alternativa: carregar + `SaveChanges` com *concurrency token* (rowversion/xmin) e tratar `DbUpdateConcurrencyException`.
- Alternativa equivalente: tabela `check_ins` com **índice único** em `ticket_id` — o segundo `INSERT` falha por violação de unicidade. Tem a vantagem de manter histórico/auditoria de tentativas em outra tabela.
- Idempotência: se a mesma portaria reenviar a leitura (retry de rede), responder "já usado por *esta* portaria às HH:MM" evita falso alarme.

Isso é independente do formato do QR: **nenhuma** das abordagens do §2 dispensa esse passo no servidor.

---

## 5. Ameaças

| Ameaça | Opaco (2.1) | HMAC (2.2) | JWT/PASETO assimétrico (2.3–2.5) | Observação |
|---|---|---|---|---|
| **Forjar** QR | Inviável (128 bits) | Inviável sem a chave; chave nos leitores = risco | Inviável; leitor só tem chave pública | Fixar algoritmos (OWASP) |
| **Enumeração** | Inviável se aleatório; trivial se ID sequencial | Inviável | Inviável | Rate-limit no endpoint de Check-in ajuda |
| **Print/foto compartilhado** | Primeiro a chegar entra | Idem | Idem | Só mitigável por QR dinâmico (§6) ou vínculo com identidade |
| **Replay** (mesmo QR de novo) | Bloqueado pelo §4 | Bloqueado pelo §4 | Assinatura continua válida → precisa do §4 (`jti`) | `exp` só limita janela |
| **Check-in duplo simultâneo** | §4 resolve | §4 resolve | §4 resolve; offline **não** resolve | |
| **Vazamento de dados no QR** | Nenhum | Nenhum | Claims legíveis (base64) | OWASP-JWT |
| **Vazamento do banco** | Guardar hash do código | Chave fora do banco | Chave privada fora do banco | |
| **Revogação** (reembolso, troca) | Imediata | Imediata se validação online | Precisa de denylist/lista atualizada no leitor | |

Sobre **print/screenshot**: o QR estático é um *bearer token* — quem o apresenta primeiro entra. Com §4 garantido, o dano se limita a "o Ingresso entra uma vez"; a vítima típica é quem compra de cambista um print já usado. Nenhuma assinatura muda isso.

---

## 6. QR rotativo/dinâmico (o caso Ticketmaster SafeTix)

- O SafeTix da Ticketmaster exibe um código que se renova periodicamente e é divulgado como forma de impedir screenshots [TM-SafeTix].
- Engenharia reversa publicada por um pesquisador independente [Conduition] mostra que o código (PDF417) contém: um *bearer token* fixo em base64, **dois TOTPs de 6 dígitos** (um derivado de uma chave do evento, outro de uma chave do cliente) e um timestamp Unix; TOTP SHA-1 com passo de **15 s**. Só os TOTPs e o timestamp mudam.
- TOTP (RFC 6238): `T = floor((agora − T0) / X)`, passo padrão de 30 s; o validador deve aceitar no máximo um passo de atraso, e janelas maiores aumentam o tempo útil de um código interceptado [RFC6238 §5.2].
- **Limites demonstrados** [Conduition]: como as chaves TOTP são entregues ao cliente, quem extrai token + chaves gera códigos válidos em qualquer aparelho — o "anti-screenshot" vira "anti-screenshot *casual*". Além disso, a rotação exige **app/página ativa** e relógio razoavelmente sincronizado; e não elimina dependência de conectividade na portaria.
- Para o TicketGate (web React, sem app nativo): dá para gerar o código rotativo na página do Ingresso (segredo por Ingresso entregue ao navegador autenticado). Ganha-se: print estático expira em segundos. Perde-se: Ingresso impresso/offline no celular deixa de funcionar, complexidade (relógio, janela de tolerância, segredo exposto no front), e o leitor precisa validar o TOTP (online, ou com o segredo — que então também está no leitor).

---

## 7. Validação online × offline

| | Online (leitor chama a API) | Offline (leitor valida localmente) |
|---|---|---|
| Uso único | Garantido pelo banco (§4), entre todas as portarias | Só por portaria; entre portarias exige sincronização posterior → janela para duplo uso |
| Revogação | Imediata | Depende da última sincronização da lista |
| Formato de QR exigido | Qualquer (opaco basta) | Assinado (pub key) **ou** lista pré-baixada de hashes de códigos |
| Falha de rede | Portaria para | Segue funcionando |
| Complexidade | Baixa | Alta (sync, conflitos, chave no aparelho) |

Observação prática: para um portfólio, a portaria provavelmente será uma página web do próprio TicketGate lendo a câmera — o que já pressupõe rede. Um meio-termo comum é "online com fallback": o leitor baixa antes do Evento a lista de hashes de códigos (abordagem 2.1) e, se cair a rede, valida localmente e reconcilia depois, aceitando o risco de duplo uso nessa janela.

---

## 8. Trade-offs (sem decisão)

| Critério | Opaco aleatório (2.1) | HMAC compacto (2.2) | JWT / PASETO (2.3/2.4) | Binário + Ed25519 (2.5) | + Rotação TOTP (6) |
|---|---|---|---|---|---|
| Infalsificável | Sim (entropia) | Sim (chave) | Sim (assinatura) | Sim | Sim |
| Uso único | Requer §4 | Requer §4 | Requer §4 | Requer §4 | Requer §4 |
| Densidade do QR | Mínima (v2) | Baixa (v3) | Alta (≥ v9) | Média (v5) | Varia com base |
| Offline | Só com lista | Sim, mas leitor pode forjar | Sim, chave pública | Sim, chave pública | Difícil |
| Revogação | Imediata | Imediata (online) | Denylist | Denylist | Imediata (online) |
| Dados expostos no QR | Nenhum | Nenhum | Claims legíveis (JWS) | id apenas | id + timestamp |
| Mitiga print | Não | Não | Não | Não | Parcialmente |
| Complexidade | Muito baixa | Baixa | Média (bibliotecas, armadilhas) | Média (formato próprio) | Alta |
| Valor de portfólio | Mostra domínio de concorrência | + cripto aplicada | Tecnologia "conhecida" | Mostra design próprio | Diferencial visível |

Pontos que o ticket de decisão (#13) precisa responder:

1. A portaria será sempre online? Se sim, o opaco aleatório + §4 cobre falsificação, enumeração, replay e duplo Check-in com a menor complexidade.
2. Vale a pena validação offline? Só então assinatura assimétrica (2.3–2.5) ganha relevância; HMAC com chave no leitor é a opção mais frágil.
3. Mitigar print compartilhado é requisito? Se sim, QR rotativo — sabendo que ele quebra Ingresso impresso e não é à prova de quem extrai o segredo.
4. Formato do valor: base32 alfanumérico (QR menor) ou URL clicável (melhor UX, QR maior)?
5. Onde fica o "uso único": `UPDATE` condicional no Ingresso ou tabela `check_ins` com índice único (mais histórico)?

---

## Fontes

- [RFC7519] IETF, *JSON Web Token (JWT)*, RFC 7519 — §4.1.4 `exp`, §4.1.7 `jti`, privacidade. https://www.rfc-editor.org/rfc/rfc7519
- [RFC2104] IETF, *HMAC: Keyed-Hashing for Message Authentication*, RFC 2104 — §5 truncamento. https://www.rfc-editor.org/rfc/rfc2104
- [RFC6238] IETF, *TOTP: Time-Based One-Time Password Algorithm*, RFC 6238 — §4, §5.2. https://www.rfc-editor.org/rfc/rfc6238
- [OWASP-JWT] OWASP Cheat Sheet Series, *JSON Web Token Cheat Sheet*. https://cheatsheetseries.owasp.org/cheatsheets/JSON_Web_Token_Cheat_Sheet.html
- [OWASP-Session] OWASP Cheat Sheet Series, *Session Management Cheat Sheet* (entropia de identificadores). https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html
- [PASETO-v4] PASETO spec, *Version 4*. https://github.com/paseto-standard/paseto-spec/blob/master/docs/01-Protocol-Versions/Version4.md
- [MS-RNG] Microsoft Learn, `RandomNumberGenerator.GetBytes`. https://learn.microsoft.com/dotnet/api/system.security.cryptography.randomnumbergenerator.getbytes
- [MS-FixedTime] Microsoft Learn, `CryptographicOperations.FixedTimeEquals`. https://learn.microsoft.com/dotnet/api/system.security.cryptography.cryptographicoperations.fixedtimeequals
- [EF-ExecUpdate] Microsoft Learn, *ExecuteUpdate and ExecuteDelete — EF Core* (seção "Concurrency control and rows affected"). https://learn.microsoft.com/ef/core/saving/execute-insert-update-delete
- [PG-Iso] PostgreSQL Documentation, *Transaction Isolation* (Read Committed). https://www.postgresql.org/docs/current/transaction-iso.html
- [QRCode.com] DENSO WAVE, *Information capacity and versions of QR Code*. https://www.qrcode.com/en/about/version.html
- [Thonky] Thonky.com, *QR Code Tutorial — Character Capacities* (tabela derivada da ISO/IEC 18004; fonte secundária usada só para os números de capacidade). https://www.thonky.com/qr-code-tutorial/character-capacities
- [QR-ECC] DENSO WAVE, *Error correction feature*. https://www.qrcode.com/en/about/error_correction.html
- [TM-SafeTix] Ticketmaster Business, *SafeTix*. https://business.ticketmaster.com/safetix/
- [Conduition] conduition, *Reverse Engineering TicketMaster's Rotating Barcodes (SafeTix)* (2024). https://conduition.io/coding/ticketmaster/
