# Docker Compose

Sobe a aplicação completa em containers (T-604, D-08): **web** (Blazor Server, porta 8080), **worker** (coleta +
análise, container próprio) e **postgres** (PostgreSQL 18 com volume).

## Como rodar

```bash
cp .env.example .env        # PowerShell: Copy-Item .env.example .env
# edite o .env: troque a senha (POSTGRES_PASSWORD e a mesma senha em ConnectionStrings__Default)
# e informe NoteAnalyzer__ApiKey se quiser a análise por IA
docker compose up -d --build
```

A porta é publicada só no loopback (`127.0.0.1:8080`). Acesse `http://localhost:8080` (verificação: `http://localhost:8080/health` responde 200).

O que acontece na subida:

1. `postgres` fica saudável (`pg_isready`).
2. `web` aplica as migrations pendentes (`Database__MigrateOnStartup=true`, só no Compose) e passa a responder `/health`.
3. `worker` só sobe depois que a `web` está saudável, então o banco já está migrado. A Web não executa a coleta
   (`Worker__RunInWeb=false`); quem coleta é o container `worker`.

Para parar: `docker compose down` (mantém os volumes). `docker compose down -v` apaga também o banco e as chaves.

## Configuração (.env)

| Variável | Para que serve |
|---|---|
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | banco criado no container `postgres` |
| `ConnectionStrings__Default` | connection string usada por web e worker (host `postgres`) |
| `Collector__Interval`, `Collector__FullSweepInterval`, `Collector__InitialDelay` | periodicidade da coleta (D-07) |
| `NoteAnalyzer__Provider`, `NoteAnalyzer__ApiKey`, `Analyzer__Enabled` | análise por IA (sem chave a análise não roda) |
| `Cookies__SecureAlways` | `true` só atrás de proxy HTTPS (cookies sempre `Secure`) |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` atrás de proxy reverso (ver [HTTPS e proxy](#https-e-proxy-reverso)) |

Observações:

- O `.env` nunca é versionado; evite `$` nos valores (o Compose o interpreta).
- `Cookies__SecureAlways=true` com acesso direto por `http://localhost:8080` quebra o login (o navegador não devolve
  cookie `Secure` em http). Use `true` apenas com um proxy reverso terminando o HTTPS na frente da Web.
- `DataProtection__KeysPath` não vai no `.env`: é definido no serviço `web` (e na imagem) e o `worker` o limpa de
  propósito (não monta o volume das chaves).
- As chaves do Data Protection ficam no volume `dpkeys` (`/keys` na Web). Sem o volume, recriar o container invalida
  os cookies de login e tokens do Identity.
- Os dados do PostgreSQL ficam no volume `pgdata` (`/var/lib/postgresql`, layout do postgres:18).

## HTTPS e proxy reverso

O Compose publica a Web só em `127.0.0.1:8080`. Para expor na rede/Internet, coloque um proxy reverso que termine o
HTTPS (Caddy, Nginx, Traefik...) na frente e encaminhe para `127.0.0.1:8080` (ou mude o mapeamento de porta
conscientemente). Com o proxy:

1. `Cookies__SecureAlways=true` no `.env` (cookies de login e antiforgery sempre `Secure`).
2. `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` no `.env`: variável embutida do ASP.NET Core que habilita
   `X-Forwarded-For` e `X-Forwarded-Proto` com a lista de redes/proxies conhecidos **limpa** (aceita o cabeçalho de
   qualquer origem). Implicação de segurança: a Web só pode ser alcançável pelo proxy (por isso o bind em loopback);
   se ficar acessível direto, qualquer cliente falsifica IP e esquema. Sem isso a Web não sabe que o acesso original
   foi HTTPS.

## Logs

```bash
docker compose logs -f              # todos os serviços
docker compose logs -f worker       # só a coleta/análise
docker compose logs --tail 100 web
docker compose ps                   # estado e saúde dos serviços
```

## Manutenção (limpeza de NTs não vigentes)

O comando de [MANUTENCAO.md](MANUTENCAO.md) roda no container da Web, em um container descartável (`run --rm`) que
usa o mesmo `.env`, encerra sem subir o servidor e não publica porta. O banco precisa estar no ar.

```bash
# simular (não apaga nada)
docker compose run --rm --no-deps web --maintenance:cleanup-non-current-notes --dry-run

# apagar de verdade (faça backup antes; veja as travas e opções em MANUTENCAO.md)
docker compose run --rm --no-deps web --maintenance:cleanup-non-current-notes
```

Rode sempre o `--dry-run` primeiro. Atenção: `docker compose run ... web --maintenance...` também aplica as migrations
(o serviço `web` tem `Database__MigrateOnStartup=true`); para evitar, acrescente `-e Database__MigrateOnStartup=false`.
Só o serviço `web` migra; o `worker` nunca migra. As opções `--max-deletions N` e `--force` funcionam do mesmo jeito.

## Imagens

- `docker/Dockerfile.web` e `docker/Dockerfile.worker`: multi-stage (`sdk:10.0` para compilar, `aspnet:10.0` para rodar)
  e usuário não-root. O Worker usa a base `aspnet` (não `runtime`) porque a Infrastructure referencia
  `Microsoft.AspNetCore.App` (Identity).
- A Web tem `HEALTHCHECK` em `/health`. O contexto de build é a raiz do repositório (`.dockerignore` na raiz).
- Rebuild após mudar o código: `docker compose up -d --build`.
