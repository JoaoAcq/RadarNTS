# Testes e cobertura

Regra (D-05): cobertura mínima de 80% de linhas em `NtRadar.Domain` e `NtRadar.Application`.

## Rodar os testes
```bash
dotnet test NtRadar.slnx
```

## Medir a cobertura
O `coverage.runsettings` (raiz) mede só Domain e Application e exclui testes e Migrations.
```bash
dotnet test tests/NtRadar.Domain.Tests      --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory ./coverage/Domain
dotnet test tests/NtRadar.Application.Tests --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory ./coverage/Application
```
O relatório sai em `coverage/<projeto>/<guid>/coverage.cobertura.xml` (formato Cobertura; `line-rate` e `branch-rate` na raiz). A pasta `coverage/` não deve ser versionada.

## Testes de componentes (bUnit)
Não dependa de tempo: use `WaitForAssertion`/`WaitForState` para esperar o estado de render específico e `TaskCompletionSource` com `RunContinuationsAsynchronously` para controlar tarefas pendentes.

## Integração contínua (GitHub Actions)
Workflow: `.github/workflows/ci.yml` (push/PR em `main` e `workflow_dispatch`). Executa restore, build Release com `-warnaserror`, `dotnet test` com `coverage.runsettings` e falha se a cobertura de linhas de Domain ou Application ficar abaixo de 80%. Os `.trx` e os `coverage.cobertura.xml` são publicados como artefatos (`test-results`, `coverage`). Os testes usam fakes: não exigem banco, rede nem segredos. Dependabot semanal (NuGet e GitHub Actions) em `.github/dependabot.yml`.

Badge (placeholder, trocar `<OWNER>/<REPO>` quando houver remoto; o README é a T-605):
```markdown
![CI](https://github.com/<OWNER>/<REPO>/actions/workflows/ci.yml/badge.svg)
```
