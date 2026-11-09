# SPEC.md

> Fonte: contexto anexado ao projeto (`resumo-contexto.txt` e imagens de referência 01 a 05).
> Não houve entrevista; o que o contexto não define está registrado em **Decisões em aberto**.

## Problema
As Notas Técnicas (NTs) dos documentos fiscais eletrônicos (NF-e/NFC-e, CT-e, MDF-e, NFS-e Nacional etc.) são publicadas em portais diferentes, em PDF, sem API oficial para listá-las. Quem desenvolve software fiscal precisa descobrir manualmente cada NT nova ou versão nova, ler o PDF inteiro para entender o impacto e anotar as datas de homologação, produção e obrigatoriedade. O RadarNTS monitora esses portais, gera uma análise por IA de cada versão e monta um cronograma único de marcos, reduzindo o risco de perder prazos.

## Usuários
- Desenvolvedores e analistas de software fiscal (software houses / ERPs) que precisam implementar as NTs.
- Uso inicial interno, mas o projeto é público no GitHub como portfólio: código 100% genérico, sem código, dados ou nomes de empresa. As NTs são documentos públicos.

## Funcionalidades
### Essenciais
- **Visão geral (Radar):** KPIs (notas monitoradas, análises concluídas, categorias cobertas) e cards das publicações recentes com categoria, impacto e status da análise.
- **Notas Técnicas:** listagem com busca e filtros.
- **Detalhe da NT:**
  - datas de homologação e produção e link para o PDF original;
  - abas: resumo executivo (em poucas palavras, objetivo, impacto, pontos principais, prazos), análise para desenvolvedores e documentação;
  - acompanhamento pessoal com 4 estados (não iniciada, em implementação, implementada, sem necessidade) e anotações privadas.
- **Cronograma:** timeline de marcos com contagem regressiva, KPIs (próximos 30 dias, datas futuras, já ocorridos) e filtros por categoria e tipo de marco (homologação, produção, obrigatoriedade).
- **Perfil:** personalização das categorias acompanhadas.
- **Coletor (Worker):** raspagem dos portais oficiais com um scraper isolado por fonte, detecção de NT/versão nova, download do PDF, hash e extração de texto.
- **Análise por IA:** gera JSON com resumo, impacto, pontos principais, marcos e análise técnica; cada marco guarda o trecho do PDF de onde a data saiu.
- **Correção manual de marcos** extraídos pela IA.
- **Cadastro manual de NT e marcos** (Fase 1, antes do coletor existir).

### Fora do escopo
- API HTTP separada (só será criada se surgir app mobile ou integração com ERP, reaproveitando a Application).
- Visual e nome da referência (DT NT Analytics): ela serve apenas como inspiração de funcionalidades.
- Qualquer código, dado ou nome de empresa.
- Site estático (descartado em favor da aplicação web com servidor — Opção A).

## Módulos
```
Módulo 1: NtRadar.Domain         - entidades (Category, TechnicalNote, NoteVersion, Analysis, Milestone,
                                   UserCategory, Tracking, Annotation;
                                   o usuário fica no ASP.NET Core Identity e o domínio guarda só UserId), enums e regras de domínio
                                   (ex.: marcos da versão nova substituem os da anterior)
Módulo 2: NtRadar.Application    - casos de uso, DTOs, contratos (repositórios, INoteAnalyzer, scrapers)
Módulo 3: NtRadar.Infrastructure - EF Core + Npgsql, migrations, repositórios, scrapers por fonte,
                                   download/hash/extração de PDF, provedor de IA
Módulo 4: NtRadar.Web            - Blazor Server (Radar, Notas Técnicas, Detalhe, Cronograma, Perfil),
                                   chama a Application diretamente
Módulo 5: NtRadar.Worker         - BackgroundService de coleta + análise; pode rodar embutido na Web
```

Fluxo de dados: portais oficiais (HTML com links para PDFs) → raspagem detecta NT/versão nova → download do PDF, hash, extração de texto → IA gera JSON → PostgreSQL → Blazor. A Web só exibe o que está no banco.

Modelo de dados inicial:
```
categoria
nota_tecnica      (numero, titulo, categoria_id)
versao_nota       (nota_tecnica_id, versao, publicada_em, url_pdf, hash_pdf, status_analise)
analise           (versao_nota_id, modelo_ia, conteudo JSONB, impacto, gerada_em)
marco             (versao_nota_id, data, tipo [homologacao|producao|obrigatoriedade], descricao, trecho_origem)
usuario / usuario_categoria
acompanhamento    (usuario_id, nota_tecnica_id, status)
anotacao          (acompanhamento_id, texto, criada_em)
```

## Stack
```
Frontend: Blazor Server (.NET 10)
Backend:  .NET 10, Clean Architecture (Domain / Application / Infrastructure / Web / Worker),
          Worker como BackgroundService
Database: PostgreSQL via EF Core + Npgsql (conteúdo da análise em JSONB)
IA:       Google Gemini (camada gratuita), abstraído por INoteAnalyzer
PDF:      PdfPig (extração de texto) · HTML: AngleSharp
Auth:     ASP.NET Core Identity (login e senha)
Testes:   xUnit
```

## Constraints técnicas
```
- Código em inglês, comentários em português, Guid como Id (mesmo padrão do projeto da API de estoque).
- Chaves fora do repositório: user-secrets em dev, variáveis de ambiente no Docker.
- Não há API oficial para listar NTs: coleta por raspagem de HTML, um scraper por fonte,
  para que uma mudança de HTML em um portal quebre só aquela categoria.
- Portais podem ter proteções contra coleta automática (a levantar por portal).
- "Nota" e "versão" são entidades distintas; marcos de uma versão nova substituem os da anterior.
- Confiabilidade da IA: guardar o trecho de origem de cada data e permitir correção manual.
- Dependência externa: Google Gemini (camada gratuita) e os portais oficiais.
- Worker a cada 6 horas para não sobrecarregar os portais; roda dentro da Web até a Fase 6.
```

## Critérios de aceitação
```
- [ ] A solution compila em .NET 10 com Domain / Application / Infrastructure / Web / Worker.
- [ ] Uma NT e seus marcos podem ser cadastrados manualmente e aparecem no Cronograma.
- [ ] O scraper de NF-e/NFC-e detecta uma NT ou versão nova e grava o hash do PDF; a mesma versão não é registrada duas vezes.
- [ ] Uma versão nova substitui os marcos da anterior no Cronograma (sem datas duplicadas ou obsoletas).
- [ ] A análise por IA é gravada em JSONB e cada marco gerado guarda o trecho do PDF de origem.
- [ ] Um marco gerado pela IA pode ser corrigido manualmente.
- [ ] Radar, Detalhe (com as 3 abas) e Cronograma (com KPIs e filtros) exibem dados do PostgreSQL.
- [ ] O usuário marca o status de acompanhamento (4 estados) e registra anotações privadas.
- [ ] O usuário escolhe as categorias acompanhadas no Perfil.
- [ ] A quebra de um scraper não interrompe a coleta das demais fontes.
- [ ] Nenhuma chave de API está versionada no repositório.
```

## Decisões (entrevista de 22/10/2026)
- [x] D-01 Provedor de IA inicial: Google Gemini (camada gratuita), via `INoteAnalyzer`.
- [x] D-02 URL da página de documentos de cada portal, estrutura da listagem (número, versão, data, link do PDF) e proteções contra coleta.
  - NF-e/NFC-e (levantado em 21/10/2026): `https://www.nfe.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=04BIflQt1aY=`; HTML com um `<p>` por NT (`span.tituloConteudo` + link `exibirArquivo.aspx?conteudo=...`); exige cookies (redirect AspxAutoDetectCookieSupport); NT Conjunta numerada como `NTC AAAA.NNN`. 
  - CT-e: `https://www.cte.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=Y0nErnoZpsg=`; mesma família ASP.NET (cookies), seções por ano, mistura CT-e, BP-e e MDF-e.
  - MDF-e (levantado em 08/11/2026): o portal oficial `https://dfe-portal.svrs.rs.gov.br/Mdfe/Documentos` lista as NTs (HTML estático), mas sem data de publicação e com download por JavaScript (`download_arquivo_estatico(...)` com POST), então não serve. A fonte usada é a própria página do CT-e acima, que traz as NTs do MDF-e (ex.: "Nota Técnica MDF-e 2026.001 v.1.00 - Publicada em 01/06/2026"); o scraper `mdfe-portal` usa a leitura por ano compartilhada (Scrapers/Common) com classificação própria do MDF-e. Antes de 2024 não há NT do MDF-e na página (só 4 itens: 2026.001, 2025.001 v1.03, 2024.001 v1.02, 2024.002 v1.01).
  - NFS-e Nacional (levantado em 08/11/2026, implementado em 08/11/2026): `https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica` é um site Plone com a API REST anônima negada, mas a visão padrão `folder_summary_view` devolve HTML estático com um `<article class="tileItem">` por item (título com link, "Última modificação dd/mm/aaaa HHhMM", descrição) e paginação de 20 itens (link `a.proximo`, `?b_start:int=20`). O scraper `nfse-portal` (categoria NFSE, `Scrapers:Nfse:MinimumYear` = 2024, pastas em `Scrapers:Nfse:Folders`) lê três pastas: `.../biblioteca/documentacao-tecnica/rtc/folder_summary_view` (27 itens em 2 páginas), `.../biblioteca/documentacao-tecnica/producao-restrita/folder_summary_view` (9) e `https://www.gov.br/nfse/pt-br/nfs-e-via/documentacao-tecnica/notas-tecnicas/folder_summary_view` (3). Mantém só NTs SE/CGNFS-e (título ou nome do arquivo com "nota técnica"/"NT nnn"); anexos (xlsx, XSD/zip), guias e páginas/subpastas são excluídos. Número `CGNFSE NNN`; versão do título ou do nome ("v-1.01", "v1-02" => `1.02`), senão nula; data: título por extenso ("de 7 de fevereiro de 2026"), depois yyyymmdd do nome do arquivo, depois "Última modificação". PDF: o item é do tipo File e o download é `<url-do-item>/@@download/file` (verificado: `application/pdf`; HEAD recebe 403 do portal, GET funciona). Duplicatas de (número, versão) ficam com o `.pdf`; NT nova versão é outra publicação. Limites: a data é aproximada quando só há "Última modificação" (pode mudar se o arquivo for reenviado); NT que aparece só como página (sem arquivo) é descartada e conta como `Skipped` (a limpeza do banco pula a categoria); a mesma NT em pastas diferentes com versões escritas de formas diferentes pode virar duas publicações (ex.: 009 v1.01 e 009 v1.0). Em 08/11 há 14 NTs únicas (001 a 010, com versões) para 39 itens lidos.
- [x] D-03 Biblioteca de extração de texto de PDF: PdfPig (Apache-2.0), texto por página.
- [x] D-04 Biblioteca de parsing de HTML para os scrapers: AngleSharp.
- [x] D-05 Framework de testes e cobertura mínima: xUnit; 80% de cobertura em Domain e Application (cobertura escolhida pelo padrão recomendado, a confirmar).
- [x] D-06 Autenticação de usuários: ASP.NET Core Identity com login e senha; login com Google e GitHub fica como implementação futura.
- [x] D-07 Frequência de execução do Worker: a cada 6 horas (configurável), baixando só o PDF do que mudou e com varredura completa diária.
- [x] D-08 Quando separar o Worker da Web: na Fase 6, junto com o Docker Compose (container próprio).
- [x] D-09 Categorias/fontes: NF-e/NFC-e, CT-e, MDF-e e NFS-e Nacional; o cadastro de categorias permite incluir outras depois.
