# Contribuindo com o JobRadar

Obrigado pelo interesse! 

## Ambiente

- .NET 10 SDK (versão fixada em `global.json`), Docker e Node 22 (só para checar o frontend).
- Suba tudo com `cp .env.example .env && docker compose up --build`, ou o banco com `docker compose up -d postgres` + `dotnet run --project src/JobRadar.API`.

## Fluxo

1. Crie uma branch a partir de `main` (`feat/...`, `fix/...`, `docs/...`).
2. Antes de uma mudança comportamental, defina critérios de aceitação e casos negativos. Mudanças que cruzam camadas/dados/fluxos devem ter especificação e plano curtos antes do código.
3. Use TDD: escreva o teste, execute e confirme a falha esperada; implemente o mínimo; confirme o sucesso; só então refatore. Erro de build não substitui uma falha comportamental observada.
4. Faça mudanças pequenas e focadas, seguindo a Clean Architecture: regras em `Domain`, use cases em `Application`, detalhes externos em `Infrastructure`, controllers finos na `API`.
5. Rode `dotnet build -c Release`, `dotnet test` e `node --check` para os scripts alterados em `docs/`. Para migrations, auth e APIs, cubra a integração correspondente.
6. Abra o PR descrevendo problema, critérios atendidos e verificações executadas. Diferencie explicitamente verificações não executadas. A CI (build, testes, cobertura e Docker) precisa passar sem etapas que mascarem falhas.

O fluxo detalhado, incluindo relatório honesto e segurança de dados pessoais, está em [`docs/development/WORKFLOW.md`](docs/development/WORKFLOW.md).

## Convenções

- Controllers usam MediatR — não injete repositórios neles (exceção histórica: `AuthController` no callback do Google).
- Exceções de negócio: `InvalidOperationException` (409), `UnauthorizedAccessException` (401), `KeyNotFoundException` (404) — o handler global converte para ProblemDetails.
- Valide toda entrada com FluentValidation no pipeline; nunca exponha entidades de domínio — devolva DTOs.
- Não commite segredos: use `.env` (ignorado) ou User Secrets.
