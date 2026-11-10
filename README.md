# RadarNTS

> Monitora as Notas Técnicas (NTs) publicadas nos portais fiscais, gera uma análise por IA de cada versão e monta um cronograma único de homologação, produção e obrigatoriedade, para que quem desenvolve software fiscal não perca prazos.

<!-- Trocar <OWNER>/<REPO> quando houver remoto no GitHub -->
![CI](https://github.com/<OWNER>/<REPO>/actions/workflows/ci.yml/badge.svg)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-18-336791)

Projeto de portfólio, 100% genérico: sem código, dados ou nomes de empresa. As NTs são documentos públicos.

## Sumário
[O problema](#o-problema) · [O que faz](#o-que-faz) · [Telas](#telas) · [Arquitetura](#arquitetura) · [Decisões de projeto](#decisões-de-projeto) · [Stack](#stack) · [Como rodar](#como-rodar) · [Configuração](#configuração) · [Testes](#testes-e-cobertura) · [Limitações](#limitações-conhecidas) · [Roadmap](#roadmap) · [Licença](#licença)

## O problema
As NTs dos documentos fiscais eletrônicos (NF-e/NFC-e, CT-e, MDF-e, NFS-e Nacional...) são publicadas em portais diferentes, em PDF, **sem API oficial** para listá-las. Quem implementa software fiscal precisa descobrir à mão cada NT ou versão nova, ler o PDF inteiro para entender o impacto e anotar as datas de homologação, produção e obrigatoriedade. É fácil perder um prazo.

## O que faz
- **Radar:** visão geral com KPIs (notas monitoradas, análises concluídas, prazos nos próximos 30 dias), publicações recentes e faixa de próximos marcos.
- **Notas:** listagem com busca e filtros (estado na URL, paginação).
- **Detalhe:** datas de homologação e produção, link do PDF original, seletor de versão e três abas (resumo executivo, análise para desenvolvedores e documentação). A **análise por IA** vem com o **trecho de origem** do PDF para cada data; um marco errado pode ser corrigido manualmente.
- **Cronograma:** linha do tempo por mês com contagem regressiva, KPIs clicáveis e filtros por categoria e tipo de marco; o padrão segue as categorias do perfil.
- **Acompanhamento pessoal:** quatro estados por NT (não iniciada, em implementação, implementada, sem necessidade) e anotações privadas; o Perfil escolhe as categorias acompanhadas e o tema.
- **Coleta automática:** um Worker raspa os portais a cada 6 horas, detecta NT/versão nova ou PDF corrigido (hash SHA-256), extrai o texto e dispara a análise.

Fontes coletadas hoje: **NF-e/NFC-e**, **CT-e** e **MDF-e** (ver [limitações](#limitações-conhecidas)).

## Telas
Capturas geradas por [`tools/Screenshots`](tools/Screenshots/README.md) (Playwright) sobre dados fictícios do seed de desenvolvimento; todas as combinações de página, largura e tema estão em [`docs/screenshots`](docs/screenshots).

**Radar (desktop, escuro e claro)**

| Escuro | Claro |
|---|---|
| ![Radar escuro](docs/screenshots/radar-1440-dark.png) | ![Radar claro](docs/screenshots/radar-1440-light.png) |

**Detalhe da NT e Cronograma (desktop)**

| Detalhe | Cronograma |
|---|---|
| ![Detalhe](docs/screenshots/detalhe-1440-light.png) | ![Cronograma](docs/screenshots/cronograma-1440-light.png) |

**Celular (390 px)**

| Radar | Detalhe | Cronograma |
|---|---|---|
| <img src="docs/screenshots/radar-390-light.png" width="260" alt="Radar no celular"> | <img src="docs/screenshots/detalhe-390-light.png" width="260" alt="Detalhe no celular"> | <img src="docs/screenshots/cronograma-390-light.png" width="260" alt="Cronograma no celular"> |

## Arquitetura
Fluxo de dados: a Web só exibe o que está no banco; quem coleta e analisa é o Worker.

```mermaid
flowchart LR
    subgraph Portais["Portais oficiais"]
        P1["Portal NF-e / NFC-e"]
        P2["Portal CT-e / MDF-e"]
    end

    subgraph Worker["Worker (a cada 6 h)"]
        S1["Scraper NF-e"]
        S2["Scraper CT-e"]
        S3["Scraper MDF-e"]
        DL["Download do PDF + hash SHA-256"]
        TX["PdfPig: texto por pagina"]
        AI["INoteAnalyzer (Gemini)"]
        VF["Verificacao: so marcos com trecho achado no PDF"]
    end

    DB[("PostgreSQL<br/>analise em JSONB")]
    APP["Application<br/>casos de uso"]
    WEB["Blazor Server"]
    USER(["Usuario"])

    P1 --> S1
    P2 --> S2
    P2 --> S3
    S1 --> DL
    S2 --> DL
    S3 --> DL
    DL --> TX --> AI --> VF --> DB
    DB <--> APP
    APP <--> WEB
    WEB <--> USER
```

Camadas (Clean Architecture; as dependências apontam para dentro):

```mermaid
flowchart TB
    Web["NtRadar.Web<br/>Blazor Server"] --> App
    WH["NtRadar.Worker.Host<br/>executavel do Worker"] --> Wk["NtRadar.Worker<br/>BackgroundService"]
    Wk --> App
    Infra["NtRadar.Infrastructure<br/>EF Core, scrapers, PDF, Gemini"] --> App["NtRadar.Application<br/>casos de uso e contratos"]
    App --> Dom["NtRadar.Domain<br/>entidades e regras"]
    Web --> Infra
    Web --> Wk
    WH --> Infra
```

| Projeto | Responsabilidade |
|---|---|
| `NtRadar.Domain` | entidades (Category, TechnicalNote, NoteVersion, Analysis, Milestone, Tracking, Annotation...), enums e regras; não referencia ninguém |
| `NtRadar.Application` | casos de uso, DTOs e contratos (repositórios, `INoteAnalyzer`, `INoteSourceScraper`) |
| `NtRadar.Infrastructure` | EF Core + Npgsql, migrations, repositórios, scrapers por fonte, PDF, provedor Gemini, Identity |
| `NtRadar.Web` | Blazor Server (Radar, Notas, Detalhe, Cronograma, Perfil); chama a Application direto, sem API HTTP |
| `NtRadar.Worker` / `NtRadar.Worker.Host` | coleta e análise em `BackgroundService`; o Host é o executável do container próprio |

## Decisões de projeto
- **Nota x versão e a regra do cronograma:** são entidades distintas. Os marcos de uma versão nova **substituem** os da anterior (`MilestoneTimeline`), então o Cronograma nunca mostra datas duplicadas ou obsoletas. Mesmo número e versão com hash diferente é uma revisão do PDF (reanálise), não uma versão nova.
- **Marcos verificados:** a IA devolve cada data com o `sourceExcerpt`. Só vira marco o que tem o trecho encontrado no texto do PDF (tolerando hífen de quebra de linha e acentos); o resto fica em **"não verificados"** e a versão marca `RequiresMilestoneReview`. Marco errado pode ser corrigido ou promovido à mão.
- **Endurecimento contra prompt injection:** o texto do PDF entra no prompt como dado não confiável, entre delimitadores; variantes de delimitador são neutralizadas (NFKC + regex) e título, número e versão são saneados. A saída é JSON validado antes de ir para o JSONB.
- **Concorrência otimista:** `xmin` do PostgreSQL como token em `Analysis`, `NoteVersion` e `Milestone`; `DbUpdateConcurrencyException` vira `ConflictException`. Violação de unicidade (23505) também é traduzida.
- **Isolamento por fonte:** um scraper por fonte, sem dependência entre eles (CT-e e MDF-e leem a mesma página de NTs do portal CT-e, cada um com sua própria classificação de tipo); HTML quebrado em um portal derruba só aquela fonte. Timeouts por fonte e por PDF.
- **Análises resilientes:** até 3 tentativas, recuperação de análises presas em `InProgress`, limite de versões por execução (respeita a cota gratuita).
- **Data Protection:** chaves persistidas em volume (`DataProtection:KeysPath`), para que recriar o container não invalide cookies de login; `Cookies:SecureAlways` atrás de proxy HTTPS.
- **Limpeza de manutenção com travas:** comando que remove NTs não vigentes do banco, com `--dry-run`, limite por categoria, recusa de listagem vazia ou parcial e proteção de NTs com dados de usuários. Detalhes em [docs/MANUTENCAO.md](docs/MANUTENCAO.md).
- **IA abstraída:** a Application só conhece `INoteAnalyzer`; trocar de provedor não toca nos casos de uso.

## Stack
| Camada | Tecnologia |
|---|---|
| Frontend | Blazor Server (.NET 10), design system próprio (tema claro/escuro, responsivo 390/768/1440) |
| Backend | .NET 10, Clean Architecture |
| Worker | `BackgroundService` (embutido na Web em dev, container próprio no Docker) |
| Banco | PostgreSQL 18 via EF Core + Npgsql (análise em JSONB) |
| IA | Google Gemini (camada gratuita, modelo padrão `gemini-3.5-flash`) via `INoteAnalyzer` |
| PDF / HTML | PdfPig · AngleSharp |
| Autenticação | ASP.NET Core Identity (login e senha) |
| Testes | xUnit, bUnit (componentes), Playwright (capturas) |
| Infra | Docker Compose, GitHub Actions |

## Como rodar

### Local
Pré-requisitos: .NET 10 SDK e um PostgreSQL acessível.

```bash
dotnet restore NtRadar.slnx
dotnet build NtRadar.slnx

# segredos em dev (nunca no appsettings)
dotnet user-secrets --project src/NtRadar.Web set "ConnectionStrings:Default" "<connection string>"
dotnet user-secrets --project src/NtRadar.Web set "NoteAnalyzer:ApiKey" "<chave Gemini>"   # opcional: sem chave a análise não roda

# banco: aplicar as migrations (a factory de design lê só a variável de ambiente)
dotnet tool restore
# PowerShell: $env:ConnectionStrings__Default = "<connection string>"
export ConnectionStrings__Default="<connection string>"
dotnet ef database update --project src/NtRadar.Infrastructure

# subir a aplicação (Web + Worker embutido)
dotnet run --project src/NtRadar.Web
# verificação: GET http://localhost:5080/health -> 200
```

Em `Development` o seed cria dados fictícios genéricos (desligue com `DevelopmentSeed:Enabled=false`). Crie uma conta pela tela de cadastro.

### Docker Compose
```bash
cp .env.example .env     # troque a senha e, se quiser a análise, informe NoteAnalyzer__ApiKey
docker compose up -d --build
# http://localhost:8080  (health: /health)
```
Sobem `postgres`, `web` (aplica as migrations) e `worker` (coleta + análise). Detalhes, logs e manutenção em [docs/DOCKER.md](docs/DOCKER.md).

## Configuração
Chaves em `appsettings`, user-secrets ou variáveis de ambiente (`:` vira `__`).

| Chave | Padrão | Para que serve |
|---|---|---|
| `ConnectionStrings:Default` | - | banco; sem ela a coleta fica desligada |
| `Collector:Enabled` | liga se há connection string | liga a coleta |
| `Collector:Interval` | `06:00:00` | intervalo entre coletas |
| `Collector:FullSweepInterval` | `1.00:00:00` | varredura completa (baixa todos os PDFs) |
| `Collector:InitialDelay` | `00:02:00` | espera antes da primeira coleta |
| `Collector:SourceTimeout` / `Collector:PdfTimeout` | ver código | tempo máximo por listagem / por PDF |
| `Analyzer:Enabled` | liga se há chave | liga a análise por IA |
| `Analyzer:MaxVersionsPerRun` | `5` | versões analisadas por execução |
| `Analyzer:Interval` | `01:00:00` (appsettings) | a análise também roda sozinha nesse intervalo, entre as coletas; vazio = só depois de cada coleta |
| `Analyzer:StuckAfter` / `Analyzer:MaxAttempts` | `00:30:00` / ver código | recuperação de análises presas e tentativas |
| `NoteAnalyzer:Provider` | `Gemini` | provedor de IA |
| `NoteAnalyzer:ApiKey` | vazio | chave da API (nunca versionar) |
| `NoteAnalyzer:Model` | `gemini-3.5-flash` | modelo |
| `Authentication:Google:ClientId` / `ClientSecret` | vazio | liga o botão "Google" no Entrar (callback `/signin-google`; nunca versionar) |
| `Authentication:GitHub:ClientId` / `ClientSecret` | vazio | liga o botão "GitHub" no Entrar (callback `/signin-github`; nunca versionar) |
| `NoteAnalyzer:Timeout` / `MaxInputCharacters` / `Temperature` | 120 s / 120000 / 0,2 | limites e parâmetros da chamada |
| `Scrapers:Nfe:MinimumYear` | `2024` | ano mínimo de publicação das versões do NF-e/NFC-e |
| `Scrapers:Cte:MinimumYear` | `2024` | ano mínimo das seções do CT-e |
| `Scrapers:Mdfe:MinimumYear` | `2024` | ano mínimo das NTs do MDF-e |
| `Scrapers:Nfse:MinimumYear` / `Scrapers:Nfse:Folders` | `2024` / 3 pastas do gov.br | ano mínimo das NTs da NFS-e Nacional / URLs `folder_summary_view` lidas |
| `Worker:RunInWeb` | `true` | `false` no Docker: a coleta roda só no container `worker` |
| `Database:MigrateOnStartup` | `false` | aplica migrations ao subir (usado só no Compose) |
| `DataProtection:KeysPath` | perfil do usuário | diretório das chaves do Data Protection (volume) |
| `Cookies:SecureAlways` | `false` | `true` só atrás de proxy HTTPS |
| `DevelopmentSeed:Enabled` | ligado em Development | seed de dados fictícios |

## Testes e cobertura
```bash
dotnet test NtRadar.slnx
```
Última execução (todos passando):

| Projeto | Testes |
|---|---|
| `NtRadar.Domain.Tests` | 174 |
| `NtRadar.Application.Tests` | 380 |
| `NtRadar.Infrastructure.Tests` | 458 |
| `NtRadar.Worker.Tests` | 41 |
| `NtRadar.Worker.Host.Tests` | 6 |
| `NtRadar.Web.Tests` (bUnit + `/health`) | 609 |
| **Total** | **1668** |

Os testes usam fakes e fixtures de HTML: não exigem banco, rede nem segredos.

**Cobertura de linhas:** Domain 91%, Application 98% (mínimo exigido: 80%). Como medir em [docs/TESTES.md](docs/TESTES.md).

**CI (GitHub Actions):** `.github/workflows/ci.yml` roda restore, build Release com `-warnaserror`, testes com cobertura e falha se Domain ou Application ficar abaixo de 80%; publica `.trx` e Cobertura como artefatos. Dependabot semanal. O workflow só roda de verdade quando houver remoto no GitHub.

## Limitações conhecidas
- **NFS-e Nacional com datas aproximadas em alguns casos:** a coleta lê a `folder_summary_view` do Plone (gov.br). A data vem do título da NT; quando o título não traz data, usa-se a "última modificação" do arquivo. Versões escritas de formas diferentes podem virar duas publicações.
- **MDF-e** usa a página do CT-e como fonte (o portal próprio não traz datas e baixa por JavaScript); antes de 2024 não há NTs na página.
- **Busca** ignora maiúsculas, mas não acentos, e cobre só número e título (não o texto do resumo).
- **Imagens Docker ainda não validadas:** os Dockerfiles e o Compose foram escritos, mas o build e a subida dos containers não foram exercitados.
- **Remoto no GitHub não configurado:** o badge de CI é um placeholder.
- A limpeza de NTs não vigentes ainda não foi exercitada com remoção real no PostgreSQL (só simulação).
- A IA pode errar: por isso cada data guarda o trecho de origem e pode ser corrigida; trate a análise como apoio, não como fonte oficial.
- As fontes `Plus Jakarta Sans` e `JetBrains Mono` não vêm no repositório ([docs/FONTS.md](docs/FONTS.md)); sem elas vale a fonte do sistema.

## Roadmap
- **F-001:** login com Google e GitHub (OAuth).
- Busca sem distinção de acentos (`unaccent`) e no texto do resumo; ordenação por próximos prazos.
- Validar as imagens Docker e publicar o repositório com CI ativo.

## Documentação
[SPEC.md](SPEC.md) (requisitos e decisões) · [PLAN.md](PLAN.md) (fases e tasks) · [CLAUDE.md](CLAUDE.md) (contexto e padrões) · [docs/DOCKER.md](docs/DOCKER.md) · [docs/TESTES.md](docs/TESTES.md) · [docs/MANUTENCAO.md](docs/MANUTENCAO.md) · [docs/FRONTEND-PLAN.md](docs/FRONTEND-PLAN.md) · [docs/FONTS.md](docs/FONTS.md)

## Licença
Licença do projeto: **a definir**. Os materiais de terceiros (ícones Lucide/Feather, fontes) e suas licenças estão em [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
