# Clean Architecture em camadas, sem biblioteca de mediator

O backend segue Clean Architecture clássica: os projetos `Domain`, `Application`, `Infrastructure` e `Api` são separados por camada técnica e, dentro de cada camada, organizados por feature. O domínio é rico e não depende de nada externo. O `Application` acessa dados por repositórios por agregado mais `IUnitOfWork`, e os controllers chamam handlers de caso de uso próprios, sem MediatR. Essa forma foi escolhida no lugar de um monólito modular com vertical slices, que também foi considerado.

## Considered Options

- **Monólito modular com vertical slices** (um módulo por área do domínio): rejeitado em favor das camadas clássicas.
- **Vertical slices em um único projeto**: rejeitado.
- **MediatR**: rejeitado porque passou a ter licença comercial. Interfaces próprias (`ICommandHandler<TCommand, TResult>`) resolvem o mesmo problema sem dependência.

## Consequences

- As operações atômicas de concorrência (reservar estoque, fazer Check-in) ficam atrás de métodos nomeados nos repositórios (ex.: `TryReserveStockAsync`), e não em `DbContext` exposto ao `Application`.
- Não há repositório genérico: cada agregado expõe só as operações de que precisa.
