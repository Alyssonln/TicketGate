# Autenticação por cookie do Identity, não por JWT

A SPA React autentica com o cookie do ASP.NET Core Identity: HttpOnly, `Secure` e `SameSite=Strict`, com antiforgery nas mutações. Não usamos JWT com access e refresh token, embora seja o padrão mais comum em SPAs. Com cookie, nenhum token fica acessível ao JavaScript, então um XSS não consegue roubar a sessão. Também não existe fluxo de refresh para implementar, e o hub SignalR se autentica sozinho pelo mesmo cookie. Ver [Como funciona a autenticação e autorização de Comprador e Administrador?](https://github.com/Alyssonln/TicketGate/issues/12).

## Consequences

- SPA e API precisam ser servidas na **mesma origem**: proxy do Vite no dev, reverse proxy ou arquivos estáticos na demo. Isso restringe as opções de hospedagem.
- Clientes que não são navegador, como apps mobile ou integrações de terceiros, precisariam de outro esquema de autenticação. Eles estão fora do escopo.
